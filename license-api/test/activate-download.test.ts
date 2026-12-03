import { describe, expect, it } from "vitest";
import {
  bodyOf,
  call,
  DEVICE,
  DEVICE_2,
  env,
  markPaid,
  outbound,
  register,
  type Registered,
} from "./setup";

async function paidUser(email = "paid@example.com"): Promise<Registered> {
  const r = await register(email);
  await markPaid(r.license_id, r.userId);
  return r;
}

async function activate(r: Registered, device = DEVICE): Promise<Response> {
  return call("/v1/activate", { token: r.token, json: { device_hash: device, device_label: "Test PC" } });
}

async function issueDownload(r: Registered, device = DEVICE): Promise<Response> {
  return call("/v1/download", { token: r.token, json: { device_hash: device } });
}

async function insertToken(
  licenseId: string,
  jti: string,
  expiresAt: string,
  usedAt: string | null = null
): Promise<void> {
  await env.DB.prepare(
    `INSERT INTO download_tokens (id, license_id, device_hash, jti, expires_at, used_at, created_at)
     VALUES (?, ?, ?, ?, ?, ?, ?)`
  )
    .bind(`dlt_${jti}`, licenseId, DEVICE, jti, expiresAt, usedAt, new Date().toISOString())
    .run();
}

describe("POST /v1/activate", () => {
  it("401 unauthorized without a token", async () => {
    const res = await call("/v1/activate", { json: { device_hash: DEVICE } });
    expect(res.status).toBe(401);
  });

  it("400 invalid_device for a short device hash", async () => {
    const r = await paidUser();
    const res = await activate(r, "short");
    expect(res.status).toBe(400);
    expect((await bodyOf(res)).error).toBe("invalid_device");
  });

  it("403 payment_required while the licence is pending", async () => {
    const r = await register("pending@example.com");
    const res = await activate(r);
    // Current behaviour: 403, not 402.
    expect(res.status).toBe(403);
    expect((await bodyOf(res)).error).toBe("payment_required");
  });

  it("403 payment_required for an active licence with no checkout session while Stripe is on", async () => {
    const r = await register("devactive@example.com", "correct-horse-1", { STRIPE_SECRET_KEY: "" });
    const res = await activate(r);
    expect(res.status).toBe(403);
    expect((await bodyOf(res)).error).toBe("payment_required");
  });

  it("404 license_not_found for someone else's licence key", async () => {
    const owner = await paidUser("owner1@example.com");
    const other = await paidUser("other1@example.com");
    const res = await call("/v1/activate", {
      token: other.token,
      json: { device_hash: DEVICE, license_key: owner.license_key },
    });
    expect(res.status).toBe(404);
    expect((await bodyOf(res)).error).toBe("license_not_found");
  });

  it("success after a paid licence returns a signed entitlement", async () => {
    const r = await paidUser();
    const res = await activate(r);
    expect(res.status).toBe(200);
    const b = await bodyOf(res);
    expect(b.ok).toBe(true);
    const ent = b.entitlement as Record<string, unknown>;
    expect(ent.license_key).toBe(r.license_key);
    expect(ent.device_hash).toBe(DEVICE);
    expect(ent.email).toBe("paid@example.com");
    expect(String(b.entitlement_token)).toMatch(/^[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+$/);
  });

  it("re-activating the same device is allowed and does not add a device", async () => {
    const r = await paidUser();
    expect((await activate(r)).status).toBe(200);
    expect((await activate(r)).status).toBe(200);
    const c = await env.DB.prepare("SELECT COUNT(*) AS c FROM devices").first<{ c: number }>();
    expect(c!.c).toBe(1);
  });

  it("403 device_limit for a second device", async () => {
    const r = await paidUser();
    expect((await activate(r, DEVICE)).status).toBe(200);
    const res = await activate(r, DEVICE_2);
    expect(res.status).toBe(403);
    expect((await bodyOf(res)).error).toBe("device_limit");
  });
});

describe("POST /v1/download", () => {
  it("404 no_license when the licence is not active", async () => {
    const r = await register("nolic@example.com");
    const res = await issueDownload(r);
    expect(res.status).toBe(404);
    expect((await bodyOf(res)).error).toBe("no_license");
  });

  it("403 activate_first when this device is not bound", async () => {
    const r = await paidUser();
    const res = await issueDownload(r);
    expect(res.status).toBe(403);
    expect((await bodyOf(res)).error).toBe("activate_first");
  });

  it("success issues a one-shot URL on the request host", async () => {
    const r = await paidUser();
    await activate(r);
    const res = await issueDownload(r);
    expect(res.status).toBe(200);
    const b = await bodyOf(res);
    expect(String(b.download_url)).toBe(
      `http://license.test/v1/download/file?jti=${encodeURIComponent(String(b.jti))}`
    );
  });

  it("403 download_already_used once a token has been burned", async () => {
    const r = await paidUser();
    await activate(r);
    const jti = String((await bodyOf(await issueDownload(r))).jti);
    expect((await call(`/v1/download/file?jti=${jti}`)).status).toBe(503);
    const res = await issueDownload(r);
    expect(res.status).toBe(403);
    expect((await bodyOf(res)).error).toBe("download_already_used");
  });
});

describe("GET /v1/download/file", () => {
  it("400 missing_jti", async () => {
    const res = await call("/v1/download/file");
    expect(res.status).toBe(400);
    expect((await bodyOf(res)).error).toBe("missing_jti");
  });

  it("404 invalid_token for an unknown jti", async () => {
    const res = await call("/v1/download/file?jti=dl_unknown_0001");
    expect(res.status).toBe(404);
    expect((await bodyOf(res)).error).toBe("invalid_token");
  });

  it("403 already_used for a burned token", async () => {
    const r = await paidUser();
    await insertToken(r.license_id, "dl_used_0001", "2999-01-01T00:00:00.000Z", "2026-01-01T00:00:00.000Z");
    const res = await call("/v1/download/file?jti=dl_used_0001");
    expect(res.status).toBe(403);
    expect((await bodyOf(res)).error).toBe("already_used");
  });

  it("403 expired for an expired token, and it stays unburned", async () => {
    const r = await paidUser();
    await insertToken(r.license_id, "dl_old_0001", "2000-01-01T00:00:00.000Z");
    const res = await call("/v1/download/file?jti=dl_old_0001");
    expect(res.status).toBe(403);
    expect((await bodyOf(res)).error).toBe("expired");
    const row = await env.DB.prepare("SELECT used_at FROM download_tokens WHERE jti = ?")
      .bind("dl_old_0001")
      .first<{ used_at: string | null }>();
    expect(row!.used_at).toBeNull();
  });

  it("503 installer_not_uploaded without R2, and the token is burned", async () => {
    const r = await paidUser();
    await insertToken(r.license_id, "dl_fresh_0001", "2999-01-01T00:00:00.000Z");
    outbound.length = 0;
    const res =await call("/v1/download/file?jti=dl_fresh_0001");
    expect(res.status).toBe(503);
    expect((await bodyOf(res)).error).toBe("installer_not_uploaded");
    const again = await call("/v1/download/file?jti=dl_fresh_0001");
    expect(again.status).toBe(403);
    expect((await bodyOf(again)).error).toBe("already_used");
    expect(outbound).toEqual([]);
  });
});
