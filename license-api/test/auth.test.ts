import { describe, expect, it } from "vitest";
import { bodyOf, call, env, licenseRow, outbound, register } from "./setup";

describe("POST /v1/register", () => {
  it("400 invalid_input for a short password", async () => {
    const res = await call("/v1/register", { json: { email: "a@example.com", password: "short" } });
    expect(res.status).toBe(400);
    expect((await bodyOf(res)).error).toBe("invalid_input");
  });

  it("400 invalid_input for an email without @", async () => {
    const res = await call("/v1/register", { json: { email: "nobody", password: "long-enough-1" } });
    expect(res.status).toBe(400);
    expect((await bodyOf(res)).error).toBe("invalid_input");
  });

  it("success gives a pending licence when Stripe is configured", async () => {
    const r = await register("New.Buyer@Example.com");
    expect(r.email).toBe("new.buyer@example.com");
    expect(r.token).toBeTruthy();
    expect(r.license_key).toMatch(/^NETIE-/);
    expect((await licenseRow(r.license_id)).status).toBe("pending");
    // Owner notify + buyer welcome go to the Resend stub, nothing else.
    expect(outbound.map((c) => c.url)).toEqual([
      "https://api.resend.com/emails",
      "https://api.resend.com/emails",
    ]);
  });

  it("success gives an active licence when Stripe is not configured (dev mode)", async () => {
    const r = await register("dev@example.com", "correct-horse-1", { STRIPE_SECRET_KEY: "" });
    expect((await licenseRow(r.license_id)).status).toBe("active");
  });

  it("409 email_taken for a second registration, case-insensitive", async () => {
    await register("taken@example.com");
    const res = await call("/v1/register", {
      json: { email: "TAKEN@example.com", password: "another-pass-1" },
    });
    expect(res.status).toBe(409);
    expect((await bodyOf(res)).error).toBe("email_taken");
  });
});

describe("POST /v1/login", () => {
  it("401 invalid_credentials for a wrong password", async () => {
    await register("login@example.com", "right-password-1");
    const res = await call("/v1/login", {
      json: { email: "login@example.com", password: "wrong-password-1" },
    });
    expect(res.status).toBe(401);
    expect((await bodyOf(res)).error).toBe("invalid_credentials");
  });

  it("401 invalid_credentials for an unknown email", async () => {
    const res = await call("/v1/login", {
      json: { email: "ghost@example.com", password: "whatever-123" },
    });
    expect(res.status).toBe(401);
    expect((await bodyOf(res)).error).toBe("invalid_credentials");
  });

  it("success returns a session and the licence", async () => {
    const r = await register("login2@example.com", "right-password-1");
    const res = await call("/v1/login", {
      json: { email: "login2@example.com", password: "right-password-1" },
    });
    expect(res.status).toBe(200);
    const b = await bodyOf(res);
    expect(typeof b.token).toBe("string");
    expect(b.token).not.toBe(r.token);
    expect(b.license_key).toBe(r.license_key);
    expect(b.license_status).toBe("pending");
    const sessions = await env.DB.prepare("SELECT COUNT(*) AS c FROM sessions").first<{ c: number }>();
    expect(sessions!.c).toBe(2);
  });
});

describe("GET /v1/me", () => {
  it("401 unauthorized without a token", async () => {
    const res = await call("/v1/me");
    expect(res.status).toBe(401);
    expect((await bodyOf(res)).error).toBe("unauthorized");
  });

  it("401 unauthorized with a forged token", async () => {
    const res = await call("/v1/me", { token: "usr_x.9999999999.s_x.badsig" });
    expect(res.status).toBe(401);
    expect((await bodyOf(res)).error).toBe("unauthorized");
  });

  it("401 session_expired when the session row has expired", async () => {
    const r = await register("expired@example.com");
    await env.DB.prepare("UPDATE sessions SET expires_at = ? WHERE user_id = ?")
      .bind("2000-01-01T00:00:00.000Z", r.userId)
      .run();
    const res = await call("/v1/me", { token: r.token });
    expect(res.status).toBe(401);
    expect((await bodyOf(res)).error).toBe("session_expired");
  });

  it("200 with account, licence and devices for a live session", async () => {
    const r = await register("me@example.com");
    const res = await call("/v1/me", { token: r.token });
    expect(res.status).toBe(200);
    const b = await bodyOf(res);
    expect(b.email).toBe("me@example.com");
    expect(b.stripe_customer_id).toBeNull();
    expect((b.license as { license_key: string; status: string }).license_key).toBe(r.license_key);
    expect((b.license as { status: string }).status).toBe("pending");
    expect(b.devices).toEqual([]);
  });
});
