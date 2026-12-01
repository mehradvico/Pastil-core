// Cloudflare Worker for the Pastil Feed topic. Both secrets are Worker bindings.
const feed = { chat_id: -1004461726506, message_thread_id: 1140 };
const styles = new Set(["bold", "italic", "code"]);

function error(status, description) {
  return Response.json({ ok: false, description }, { status });
}

export default {
  async fetch(request, env) {
    if (request.method !== "POST") return error(405, "Method not allowed");
    if (!env.RELAY_SECRET || !env.TELEGRAM_BOT_TOKEN) return error(503, "Relay is not configured");
    if (request.headers.get("Authorization") !== `Bearer ${env.RELAY_SECRET}`) {
      return error(401, "Unauthorized");
    }

    const body = await request.json().catch(() => null);
    const text = body?.text;
    if (typeof text !== "string" || !text.trim() || text.length > 4096) {
      return error(400, "Invalid message text");
    }

    const message = { ...feed, text };
    if (body.entities !== undefined) {
      if (!Array.isArray(body.entities) || !body.entities.every(entity =>
        styles.has(entity?.type) && Number.isInteger(entity.offset) && entity.offset >= 0 &&
        Number.isInteger(entity.length) && entity.length > 0 && entity.offset + entity.length <= text.length)) {
        return error(400, "Invalid text formatting");
      }
      message.entities = body.entities.map(({ type, offset, length }) => ({ type, offset, length }));
    }

    try {
      const response = await fetch(`https://api.telegram.org/bot${env.TELEGRAM_BOT_TOKEN}/sendMessage`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(message),
        redirect: "error"
      });
      return new Response(response.body, {
        status: response.status,
        headers: { "Content-Type": "application/json" }
      });
    } catch {
      return error(502, "Telegram is unavailable");
    }
  }
};
