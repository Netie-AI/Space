import { describe, expect, it } from "vitest";
import {
  bodyOf,
  env,
  hmacHex,
  licenseRow,
  markPaid,
  outbound,
  register,
  sendWebhook,
  stripeSigHeader,
  WHSEC,
} from "./setup";

const now = () => Math.floor(Date.now() / 1000);

function completedEvent(userId: string, email: string, session = "cs_test_wh_0001"): string {
  return JSON.stringify({
    id: "evt_test_0001",
    type: "checkout.session.completed",
    data: {
      object: {
        id: session,
        customer: "cus_test_wh_0001",
        subscription: "sub_test_wh_0001",
        customer_email: email,
        client_reference_id: userId,
        metadata: { user_id: userId, email },
      },
    },
  });
}

function resendCalls(): number {
  return outbound.filter((c) => c.url === "https://api.resend.com/emails").length;
}

describe("POST /v1/webhooks/stripe signature and parsing", () => {
  const raw = JSON.stringify({ type: "ping", data: { object: {} } });

  it("503 when no webhook secret is set", async () => {
    const res = await sendWebhook(raw, undefined, { STRIPE_WEBHOOK_SECRET: "" });
    expect(res.status).toBe(503);
    expect((await bodyOf(res)).error).toBe("stripe_not_configured");
  });

  it("400 invalid_signature for a bad v1", async () => {
    const res = await sendWebhook(raw, `t=${now()},v1=${"0".repeat(64)}`);
    expect(res.status).toBe(400);
    expect((await bodyOf(res)).error).toBe("invalid_signature");
  });

  it("400 invalid_signature when signed with another secret", async () => {
    const res = await sendWebhook(raw, await stripeSigHeader(raw, now(), "whsec_other_fake"));
    expect(res.status).toBe(400);
    expect((await bodyOf(res)).error).toBe("invalid_signature");
  });

  it("400 invalid_signature with no t", async () => {
    const t = now();
    const res = await sendWebhook(raw, `v1=${await hmacHex(WHSEC, `${t}.${raw}`)}`);
    expect(res.status).toBe(400);
    expect((await bodyOf(res)).error).toBe("invalid_signature");
  });

  it("400 invalid_signature with no v1", async () => {
    const res = await sendWebhook(raw, `t=${now()},v0=abc`);
    expect(res.status).toBe(400);
    expect((await bodyOf(res)).error).toBe("invalid_signature");
  });

  it("400 invalid_signature with a missing header", async () => {
    const res = await sendWebhook(raw, "");
    expect(res.status).toBe(400);
    expect((await bodyOf(res)).error).toBe("invalid_signature");
  });

  it("400 invalid_signature for a correctly signed but stale timestamp (beyond 300 s)", async () => {
    const res = await sendWebhook(raw, await stripeSigHeader(raw, now() - 301));
    expect(res.status).toBe(400);
    expect((await bodyOf(res)).error).toBe("invalid_signature");
  });

  it("400 invalid_json for a valid signature over non-JSON", async () => {
    const res = await sendWebhook("not json {");
    expect(res.status).toBe(400);
    expect((await bodyOf(res)).error).toBe("invalid_json");
  });

  it("200 received for a valid signed event of an ignored type", async () => {
    const res = await sendWebhook(raw);
    expect(res.status).toBe(200);
    expect(await bodyOf(res)).toEqual({ received: true });
  });
});

describe("POST /v1/webhooks/stripe events", () => {
  it("checkout.session.completed marks the licence paid", async () => {
    const r = await register("wh@example.com");
    const res = await sendWebhook(completedEvent(r.userId, "wh@example.com"));
    expect(res.status).toBe(200);
    expect(await licenseRow(r.license_id)).toEqual({
      status: "active",
      stripe_checkout_session_id: "cs_test_wh_0001",
      stripe_subscription_id: "sub_test_wh_0001",
    });
    const u = await env.DB.prepare("SELECT stripe_customer_id FROM users WHERE id = ?")
      .bind(r.userId)
      .first<{ stripe_customer_id: string }>();
    expect(u!.stripe_customer_id).toBe("cus_test_wh_0001");
  });

  it("checkout.session.completed for an unknown email creates the user and an active licence", async () => {
    const res = await sendWebhook(completedEvent("usr_not_here", "fresh@example.com", "cs_test_wh_0009"));
    expect(res.status).toBe(200);
    const row = await env.DB.prepare(
      "SELECT l.status FROM licenses l JOIN users u ON u.id = l.user_id WHERE u.email = ?"
    )
      .bind("fresh@example.com")
      .first<{ status: string }>();
    expect(row!.status).toBe("active");
  });

  it("customer.subscription.deleted marks the licence inactive (status expired)", async () => {
    const r = await register("del@example.com");
    await markPaid(r.license_id, r.userId);
    const raw = JSON.stringify({
      type: "customer.subscription.deleted",
      data: { object: { id: "sub_test_0001", status: "canceled" } },
    });
    const res = await sendWebhook(raw);
    expect(res.status).toBe(200);
    // Current behaviour: the code writes "expired", there is no "inactive" status.
    expect((await licenseRow(r.license_id)).status).toBe("expired");
  });

  it("customer.subscription.updated to active restores the licence", async () => {
    const r = await register("upd@example.com");
    await markPaid(r.license_id, r.userId);
    await env.DB.prepare("UPDATE licenses SET status = 'expired' WHERE id = ?").bind(r.license_id).run();
    const raw = JSON.stringify({
      type: "customer.subscription.updated",
      data: { object: { id: "sub_test_0001", status: "active" } },
    });
    expect((await sendWebhook(raw)).status).toBe(200);
    expect((await licenseRow(r.license_id)).status).toBe("active");
  });

  it("replay: the same signed checkout.session.completed twice (records current behaviour)", async () => {
    const r = await register("replay@example.com");
    const raw = completedEvent(r.userId, "replay@example.com");
    const header = await stripeSigHeader(raw);
    outbound.length = 0;

    const first = await sendWebhook(raw, header);
    expect(first.status).toBe(200);
    const emailsAfterFirst = resendCalls();
    expect(emailsAfterFirst).toBe(2);

    // Current behaviour: no event-id dedupe. The replay is accepted (200) and
    // processed again; fulfillCheckoutSession short-circuits on the existing
    // stripe_checkout_session_id, so no second email and no state change.
    // Event-level dedupe belongs to EPIC-LIC-2.
    const second = await sendWebhook(raw, header);
    expect(second.status).toBe(200);
    expect(await bodyOf(second)).toEqual({ received: true });
    expect(resendCalls()).toBe(emailsAfterFirst);
    expect((await licenseRow(r.license_id)).status).toBe("active");
    const n = await env.DB.prepare("SELECT COUNT(*) AS c FROM licenses").first<{ c: number }>();
    expect(n!.c).toBe(1);
  });

  it("replay after cancellation does not reactivate the licence", async () => {
    const r = await register("replay2@example.com");
    const raw = completedEvent(r.userId, "replay2@example.com", "cs_test_wh_0002");
    const header = await stripeSigHeader(raw);
    expect((await sendWebhook(raw, header)).status).toBe(200);
    const del = JSON.stringify({
      type: "customer.subscription.deleted",
      data: { object: { id: "sub_test_wh_0001", status: "canceled" } },
    });
    expect((await sendWebhook(del)).status).toBe(200);
    expect((await sendWebhook(raw, header)).status).toBe(200);
    expect((await licenseRow(r.license_id)).status).toBe("expired");
  });
});
