// Shared harness: schema apply, table reset, outbound fetch stub, Stripe
// signing helper. All data is synthetic (example.com, made-up ids).
import { env as cfEnv } from "cloudflare:test";
import { afterEach, beforeAll, beforeEach, expect, vi } from "vitest";
import worker from "../src/index";
import type { Env } from "../src/types";

/** Worker Env plus the test-only schema binding set in vitest.config.ts. */
export const env = cfEnv as unknown as Env & { TEST_SCHEMA_SQL: string };

export const BASE = "http://license.test";
const TABLES = ["devices", "download_tokens", "sessions", "licenses", "users"];

function schemaStatements(sql: string): string[] {
  return sql
    .split("\n")
    .map((line) => line.replace(/--.*$/, ""))
    .join("\n")
    .split(";")
    .map((s) => s.trim())
    .filter(Boolean);
}

// ---- outbound fetch stub ---------------------------------------------------

export type Canned = { status: number; body: unknown };
export type OutboundCall = { method: string; url: string; body: string };

/** Canned Stripe replies. Tests change these; beforeEach resets them. */
export const stripe: {
  checkout: Canned;
  portal: Canned;
  retrieve: Canned;
} = {} as never;

export const outbound: OutboundCall[] = [];
const unexpected: string[] = [];

function resetStripe(): void {
  stripe.checkout = {
    status: 200,
    body: { id: "cs_test_fake_0001", url: "https://checkout.stripe.com/c/pay/cs_test_fake_0001" },
  };
  stripe.portal = {
    status: 200,
    body: { url: "https://billing.stripe.com/p/session/test_fake_0001" },
  };
  stripe.retrieve = { status: 404, body: { error: { message: "No such session" } } };
}

function reply(c: Canned): Response {
  return new Response(JSON.stringify(c.body), {
    status: c.status,
    headers: { "Content-Type": "application/json" },
  });
}

async function fakeFetch(input: RequestInfo | URL, init?: RequestInit): Promise<Response> {
  const req = new Request(input as RequestInfo, init);
  const url = new URL(req.url);
  const body = req.method === "GET" ? "" : new TextDecoder().decode(await req.arrayBuffer());
  outbound.push({ method: req.method, url: req.url, body });

  if (url.host === "api.resend.com" && url.pathname === "/emails") {
    return reply({ status: 200, body: { id: "email_test_fake" } });
  }
  if (url.host === "api.stripe.com") {
    if (req.method === "POST" && url.pathname === "/v1/checkout/sessions") return reply(stripe.checkout);
    if (req.method === "POST" && url.pathname === "/v1/billing_portal/sessions") return reply(stripe.portal);
    if (req.method === "GET" && url.pathname.startsWith("/v1/checkout/sessions/")) return reply(stripe.retrieve);
  }
  unexpected.push(`${req.method} ${req.url}`);
  throw new Error(`unexpected outbound request: ${req.method} ${req.url}`);
}

/** Harness self-test only: return and clear recorded unexpected requests. */
export function takeUnexpected(): string[] {
  return unexpected.splice(0, unexpected.length);
}

// ---- lifecycle ---------------------------------------------------------------

beforeAll(async () => {
  const stmts = schemaStatements(env.TEST_SCHEMA_SQL);
  await env.DB.batch(stmts.map((s) => env.DB.prepare(s)));
});

beforeEach(async () => {
  await env.DB.batch(TABLES.map((t) => env.DB.prepare(`DELETE FROM ${t}`)));
  outbound.length = 0;
  unexpected.length = 0;
  resetStripe();
  vi.stubGlobal("fetch", vi.fn(fakeFetch));
});

afterEach(() => {
  vi.unstubAllGlobals();
  expect(unexpected, "unexpected outbound request").toEqual([]);
});

// ---- request helpers -------------------------------------------------------

export function testEnv(overrides: Partial<Env> = {}): Env {
  return { ...env, ...overrides };
}

export async function call(
  path: string,
  init: RequestInit & { json?: unknown; token?: string } = {},
  overrides: Partial<Env> = {}
): Promise<Response> {
  const headers = new Headers(init.headers);
  let body = init.body;
  if (init.json !== undefined) {
    headers.set("Content-Type", "application/json");
    body = JSON.stringify(init.json);
  }
  if (init.token) headers.set("Authorization", `Bearer ${init.token}`);
  const req = new Request(`${BASE}${path}`, {
    method: init.method ?? (body === undefined ? "GET" : "POST"),
    headers,
    body,
  });
  return worker.fetch(req, testEnv(overrides));
}

export async function bodyOf(res: Response): Promise<Record<string, unknown>> {
  return (await res.json()) as Record<string, unknown>;
}

export const DEVICE = "device_hash_test_0000000001";
export const DEVICE_2 = "device_hash_test_0000000002";

export type Registered = {
  token: string;
  email: string;
  license_key: string;
  license_id: string;
  userId: string;
};

export async function register(
  email = "buyer@example.com",
  password = "correct-horse-1",
  overrides: Partial<Env> = {}
): Promise<Registered> {
  const res = await call("/v1/register", { json: { email, password } }, overrides);
  expect(res.status).toBe(200);
  const b = (await res.json()) as Omit<Registered, "userId">;
  const row = await env.DB.prepare("SELECT user_id FROM licenses WHERE id = ?")
    .bind(b.license_id)
    .first<{ user_id: string }>();
  return { ...b, userId: row!.user_id };
}

/** Mark a licence paid the way a fulfilled checkout leaves it. */
export async function markPaid(licenseId: string, userId: string): Promise<void> {
  await env.DB.batch([
    env.DB.prepare(
      "UPDATE licenses SET status = 'active', stripe_checkout_session_id = 'cs_test_paid_0001', stripe_subscription_id = 'sub_test_0001' WHERE id = ?"
    ).bind(licenseId),
    env.DB.prepare("UPDATE users SET stripe_customer_id = 'cus_test_0001' WHERE id = ?").bind(userId),
  ]);
}

export async function licenseRow(
  id: string
): Promise<{ status: string; stripe_checkout_session_id: string | null; stripe_subscription_id: string | null }> {
  return (await env.DB.prepare(
    "SELECT status, stripe_checkout_session_id, stripe_subscription_id FROM licenses WHERE id = ?"
  )
    .bind(id)
    .first())!;
}

// ---- Stripe signing (independent of src/stripe.ts) --------------------------

export const WHSEC = "whsec_test_fake";

export async function hmacHex(secret: string, payload: string): Promise<string> {
  const key = await crypto.subtle.importKey(
    "raw",
    new TextEncoder().encode(secret),
    { name: "HMAC", hash: "SHA-256" },
    false,
    ["sign"]
  );
  const sig = await crypto.subtle.sign("HMAC", key, new TextEncoder().encode(payload));
  return [...new Uint8Array(sig)].map((b) => b.toString(16).padStart(2, "0")).join("");
}

export async function stripeSigHeader(
  raw: string,
  t = Math.floor(Date.now() / 1000),
  secret = WHSEC
): Promise<string> {
  return `t=${t},v1=${await hmacHex(secret, `${t}.${raw}`)}`;
}

export async function sendWebhook(
  raw: string,
  header?: string,
  overrides: Partial<Env> = {}
): Promise<Response> {
  const sig = header ?? (await stripeSigHeader(raw));
  return call(
    "/v1/webhooks/stripe",
    { method: "POST", body: raw, headers: { "Stripe-Signature": sig, "Content-Type": "application/json" } },
    overrides
  );
}
