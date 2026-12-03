import { describe, expect, it } from "vitest";
import { bodyOf, call, licenseRow, markPaid, outbound, register, stripe } from "./setup";

function stripeCalls(path: string) {
  return outbound.filter((c) => c.url.startsWith(`https://api.stripe.com${path}`));
}

describe("POST /v1/checkout", () => {
  it("503 stripe_not_configured with no secret key", async () => {
    const res = await call("/v1/checkout", { json: {} }, { STRIPE_SECRET_KEY: "" });
    expect(res.status).toBe(503);
    expect((await bodyOf(res)).error).toBe("stripe_not_configured");
  });

  it("400 register_first without a session, even with a registered email", async () => {
    await register("known@example.com");
    const res = await call("/v1/checkout", { json: { email: "known@example.com" } });
    expect(res.status).toBe(400);
    expect((await bodyOf(res)).error).toBe("register_first");
    expect(stripeCalls("/v1/checkout")).toEqual([]);
  });

  it("409 already_paid for a paid licence", async () => {
    const r = await register("paid@example.com");
    await markPaid(r.license_id, r.userId);
    const res = await call("/v1/checkout", { token: r.token, json: {} });
    expect(res.status).toBe(409);
    expect((await bodyOf(res)).error).toBe("already_paid");
  });

  it("502 stripe_error when Stripe returns 500", async () => {
    const r = await register("err@example.com");
    stripe.checkout = { status: 500, body: { error: { message: "stripe test outage" } } };
    const res = await call("/v1/checkout", { token: r.token, json: {} });
    expect(res.status).toBe(502);
    const b = await bodyOf(res);
    expect(b.error).toBe("stripe_error");
    expect(String(b.message)).toContain("stripe test outage");
  });

  it("success returns the checkout URL and sends the test price", async () => {
    const r = await register("buy@example.com");
    const res = await call("/v1/checkout", { token: r.token, json: {} });
    expect(res.status).toBe(200);
    expect(await bodyOf(res)).toEqual({
      checkout_url: "https://checkout.stripe.com/c/pay/cs_test_fake_0001",
      session_id: "cs_test_fake_0001",
    });
    const calls = stripeCalls("/v1/checkout/sessions");
    expect(calls).toHaveLength(1);
    const form = new URLSearchParams(calls[0].body);
    expect(form.get("mode")).toBe("subscription");
    expect(form.get("line_items[0][price]")).toBe("price_1U8ckCFV5wcFod2faXiUCsaV");
    expect(form.get("client_reference_id")).toBe(r.userId);
    expect(form.get("customer_email")).toBe("buy@example.com");
    expect(form.get("success_url")).toBe(
      "http://license.test/v1/checkout/success?session_id={CHECKOUT_SESSION_ID}"
    );
  });
});

describe("POST /v1/billing-portal", () => {
  it("404 no_customer before any payment", async () => {
    const r = await register("nocus@example.com");
    const res = await call("/v1/billing-portal", { token: r.token, json: {} });
    expect(res.status).toBe(404);
    expect((await bodyOf(res)).error).toBe("no_customer");
  });

  it("502 stripe_error when the portal call fails", async () => {
    const r = await register("portal@example.com");
    await markPaid(r.license_id, r.userId);
    stripe.portal = { status: 500, body: { error: { message: "portal test outage" } } };
    const res = await call("/v1/billing-portal", { token: r.token, json: {} });
    expect(res.status).toBe(502);
    expect((await bodyOf(res)).error).toBe("stripe_error");
  });

  it("success returns the portal URL", async () => {
    const r = await register("portal2@example.com");
    await markPaid(r.license_id, r.userId);
    const res = await call("/v1/billing-portal", { token: r.token, json: {} });
    expect(res.status).toBe(200);
    expect((await bodyOf(res)).portal_url).toBe("https://billing.stripe.com/p/session/test_fake_0001");
    const form = new URLSearchParams(stripeCalls("/v1/billing_portal/sessions")[0].body);
    expect(form.get("customer")).toBe("cus_test_0001");
  });
});

describe("GET /v1/checkout/success", () => {
  it("unpaid cs_ session shows the not-complete page and leaves the licence pending", async () => {
    const r = await register("succ@example.com");
    const res = await call("/v1/checkout/success?session_id=cs_test_unpaid_0001");
    expect(res.status).toBe(200);
    expect(res.headers.get("Content-Type")).toBe("text/html; charset=utf-8");
    expect(await res.text()).toContain("Payment is not complete yet");
    expect((await licenseRow(r.license_id)).status).toBe("pending");
  });

  it("paid cs_ session fulfils the licence", async () => {
    const r = await register("succ2@example.com");
    stripe.retrieve = {
      status: 200,
      body: {
        id: "cs_test_paid_0002",
        status: "complete",
        payment_status: "paid",
        customer: "cus_test_0002",
        subscription: { id: "sub_test_0002" },
        client_reference_id: r.userId,
        metadata: { user_id: r.userId, email: "succ2@example.com" },
      },
    };
    const res = await call("/v1/checkout/success?session_id=cs_test_paid_0002");
    expect(res.status).toBe(200);
    expect(await res.text()).toContain("Payment received");
    expect(await licenseRow(r.license_id)).toEqual({
      status: "active",
      stripe_checkout_session_id: "cs_test_paid_0002",
      stripe_subscription_id: "sub_test_0002",
    });
  });
});
