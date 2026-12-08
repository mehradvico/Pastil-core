// Cloudflare Worker for the Pastil Feed topic. Both secrets are Worker bindings.
const feed = { chat_id: -1004461726506, message_thread_id: 1140 };
const styles = new Set(["bold", "italic", "code"]);
const redirectStatuses = new Set([301, 302, 303, 307, 308]);

/**
 * @param {number} status
 * @param {string} description
 */
function error(status, description) {
  return Response.json({ ok: false, description }, { status });
}

/** @param {unknown} url */
function isPanelLink(url) {
  if (typeof url !== "string") return false;
  try {
    const parsed = new URL(url);
    return parsed.origin === "https://panel.pastil.pet" && !parsed.username && !parsed.password;
  } catch {
    return false;
  }
}

export default {
  /**
   * @param {Request} request
   * @param {{ RELAY_SECRET?: string, TELEGRAM_BOT_TOKEN?: string }} env
   */
  async fetch(request, env) {
    if (request.method !== "POST") return error(405, "Method not allowed");
    if (!env.RELAY_SECRET || !env.TELEGRAM_BOT_TOKEN) return error(503, "Relay is not configured");
    if (request.headers.get("Authorization") !== `Bearer ${env.RELAY_SECRET}`) {
      return error(401, "Unauthorized");
    }

    const body = /** @type {{ text?: unknown, entities?: unknown } | null} */ (
      await request.json().catch(() => null)
    );
    const text = body?.text;
    if (typeof text !== "string" || !text.trim() || text.length > 4096) {
      return error(400, "Invalid message text");
    }

    const inputEntities = body?.entities;
    let entities;
    if (inputEntities !== undefined) {
      if (!Array.isArray(inputEntities) || !inputEntities.every(entity =>
        (styles.has(entity?.type) || (entity?.type === "text_link" && isPanelLink(entity.url))) &&
        Number.isInteger(entity.offset) && entity.offset >= 0 &&
        Number.isInteger(entity.length) && entity.length > 0 && entity.offset + entity.length <= text.length)) {
        return error(400, "Invalid text formatting");
      }
      entities = inputEntities.map(({ type, offset, length, url }) =>
        type === "text_link" ? { type, offset, length, url } : { type, offset, length });
    }
    const message = { ...feed, text, entities };

    try {
      const response = await fetch(`https://api.telegram.org/bot${env.TELEGRAM_BOT_TOKEN}/sendMessage`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(message),
        redirect: "manual"
      });
      if (redirectStatuses.has(response.status)) {
        return error(502, "Unexpected redirect from Telegram");
      }
      return new Response(response.body, {
        status: response.status,
        headers: { "Content-Type": "application/json" }
      });
    } catch {
      return error(502, "Telegram is unavailable");
    }
  }
};
