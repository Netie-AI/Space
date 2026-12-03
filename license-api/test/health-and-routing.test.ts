import { describe, expect, it } from "vitest";
import { bodyOf, call, outbound, takeUnexpected } from "./setup";

describe("harness", () => {
  it("fetch stub rejects any host other than Stripe and Resend", async () => {
    await expect(fetch("https://example.org/anything")).rejects.toThrow(
      "unexpected outbound request"
    );
    expect(takeUnexpected()).toEqual(["GET https://example.org/anything"]);
  });
});

describe("health and routing", () => {
  it("GET /health is 200 with app name", async () => {
    const res = await call("/health");
    expect(res.status).toBe(200);
    expect(res.headers.get("Content-Type")).toBe("application/json");
    expect(await bodyOf(res)).toEqual({ ok: true, app: "Netie Space" });
  });

  it("unknown path is 404 not_found", async () => {
    const res = await call("/v1/nope");
    expect(res.status).toBe(404);
    expect(await bodyOf(res)).toEqual({ error: "not_found" });
  });

  it("known path with the wrong method is 404 not_found", async () => {
    const res = await call("/health", { method: "POST", body: "" });
    expect(res.status).toBe(404);
    expect((await bodyOf(res)).error).toBe("not_found");
  });

  it("OPTIONS is 204 with CORS headers", async () => {
    const res = await call("/v1/register", {
      method: "OPTIONS",
      headers: { Origin: "https://app.example.com" },
    });
    expect(res.status).toBe(204);
    expect(res.headers.get("Access-Control-Allow-Origin")).toBe("https://app.example.com");
    expect(res.headers.get("Access-Control-Allow-Methods")).toBe("GET,POST,OPTIONS");
    expect(res.headers.get("Access-Control-Allow-Headers")).toBe("Content-Type, Authorization");
    expect(res.headers.get("Access-Control-Max-Age")).toBe("86400");
  });

  it("OPTIONS with a CORS allow-list echoes only an allowed origin", async () => {
    const res = await call(
      "/health",
      { method: "OPTIONS", headers: { Origin: "https://evil.example.net" } },
      { CORS_ORIGINS: "https://app.example.com" }
    );
    expect(res.status).toBe(204);
    expect(res.headers.get("Access-Control-Allow-Origin")).toBe("https://app.example.com");
  });

  it("GET /v1/stripe/status reports configured flags as JSON", async () => {
    const res = await call("/v1/stripe/status");
    expect(res.status).toBe(200);
    expect(res.headers.get("Content-Type")).toBe("application/json");
    expect(await bodyOf(res)).toEqual({
      stripe_configured: true,
      webhook_configured: true,
      price_id_set: true,
    });
  });

  it("GET /v1/stripe/status with no Stripe secrets reports false", async () => {
    const res = await call("/v1/stripe/status", {}, {
      STRIPE_SECRET_KEY: "",
      STRIPE_WEBHOOK_SECRET: "",
    });
    expect(await bodyOf(res)).toEqual({
      stripe_configured: false,
      webhook_configured: false,
      price_id_set: true,
    });
  });

  it.each([
    ["/v1/checkout/cancel", "Checkout cancelled"],
    ["/v1/billing/return", "Billing updated"],
    ["/v1/checkout/success", "Return to Netie Space."],
  ])("GET %s is 200 text/html", async (path, text) => {
    const res = await call(path);
    expect(res.status).toBe(200);
    expect(res.headers.get("Content-Type")).toBe("text/html; charset=utf-8");
    expect(await res.text()).toContain(text);
    expect(outbound).toEqual([]);
  });
});
