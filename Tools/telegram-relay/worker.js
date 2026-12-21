// Cloudflare Worker for the Pastil Feed topic and its optional private copy.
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

function sendMessage(endpoint, message, signal) {
  return fetch(endpoint, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(message),
    redirect: "manual",
    signal
  });
}

async function sendPrivateCopy(endpoint, groupResponse, message) {
  const groupResult = await groupResponse.json().catch(() => null);
  if (groupResult?.ok !== true) return;

  for (let attempt = 1; attempt <= 2; attempt++) {
    let retrySeconds = 2;
    try {
      const response = await sendMessage(endpoint, message, AbortSignal.timeout(8000));
      const result = await response.json().catch(() => null);
      if (response.ok && result?.ok === true) return;

      if (response.status === 429) {
        const retryAfter = result?.parameters?.retry_after;
        if (Number.isInteger(retryAfter)) retrySeconds = Math.max(1, retryAfter);
      } else if (!response.ok && response.status !== 408 && response.status < 500) {
        console.warn("Telegram rejected the private feed copy", response.status);
        return;
      }
    } catch {
      // A transport failure can be retried within the Worker's background time budget.
    }
    if (attempt === 2 || retrySeconds > 5) break;
    await new Promise(resolve => setTimeout(resolve, retrySeconds * 1000));
  }
  console.warn("Telegram did not confirm delivery of the private feed copy");
}

export default {
  /**
   * @param {Request} request
   * @param {{ RELAY_SECRET?: string, TELEGRAM_BOT_TOKEN?: string, TELEGRAM_PRIVATE_CHAT_ID?: string }} env
   * @param {{ waitUntil(promise: Promise<void>): void }} ctx
   */
  async fetch(request, env, ctx) {
    if (request.method !== "POST") return error(405, "Method not allowed");
    if (!env.RELAY_SECRET || !env.TELEGRAM_BOT_TOKEN) return error(503, "Relay is not configured");
    if (request.headers.get("Authorization") !== `Bearer ${env.RELAY_SECRET}`) {
      return error(401, "Unauthorized");
    }

    const body = /** @type {{ text?: unknown, entities?: unknown, disable_notification?: unknown } | null} */ (
      await request.json().catch(() => null)
    );
    const text = body?.text;
    if (typeof text !== "string" || !text.trim() || text.length > 4096) {
      return error(400, "Invalid message text");
    }

    const disableNotification = body?.disable_notification;
    if (disableNotification !== undefined && typeof disableNotification !== "boolean") {
      return error(400, "Invalid disable_notification");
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
    const message = { text, entities, disable_notification: disableNotification };
    const endpoint = `https://api.telegram.org/bot${env.TELEGRAM_BOT_TOKEN}/sendMessage`;

    try {
      const response = await sendMessage(endpoint, { ...feed, ...message });
      if (redirectStatuses.has(response.status)) {
        return error(502, "Unexpected redirect from Telegram");
      }
      const configuredChat = typeof env.TELEGRAM_PRIVATE_CHAT_ID === "string"
        ? env.TELEGRAM_PRIVATE_CHAT_ID.trim()
        : "";
      if (response.ok && configuredChat) {
        const chatId = Number(configuredChat);
        if (/^[0-9]+$/.test(configuredChat) && Number.isSafeInteger(chatId) && chatId > 0) {
          ctx.waitUntil(sendPrivateCopy(endpoint, response.clone(), { chat_id: chatId, ...message }));
        } else {
          console.warn("TELEGRAM_PRIVATE_CHAT_ID must be a positive numeric chat ID");
        }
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
