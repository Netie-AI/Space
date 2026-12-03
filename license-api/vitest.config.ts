// Test-only config. Runs the Worker in local workerd (Miniflare). Nothing here
// talks to Cloudflare, Stripe or Resend: D1 is local, every secret is a fixed
// fake string, and test/setup.ts stubs globalThis.fetch.
import { readFileSync } from "node:fs";
import { cloudflareTest } from "@cloudflare/vitest-pool-workers";
import { defineConfig } from "vitest/config";

const schemaSql = readFileSync(new URL("./schema.sql", import.meta.url), "utf8");

export default defineConfig({
  plugins: [
    cloudflareTest({
      wrangler: { configPath: "./wrangler.toml" },
      remoteBindings: false,
      miniflare: {
        bindings: {
          // Fake secrets. Never real values.
          JWT_SECRET: "jwt_test_fake",
          DEVICE_PEPPER: "pepper_test_fake",
          RESEND_API_KEY: "re_test_fake",
          RESEND_FROM_EMAIL: "noreply@example.com",
          OWNER_NOTIFY_EMAIL: "owner@example.com",
          STRIPE_SECRET_KEY: "sk_test_fake",
          STRIPE_WEBHOOK_SECRET: "whsec_test_fake",
          // Existing test-mode price from wrangler.toml [vars].
          STRIPE_PRICE_ID: "price_1U8ckCFV5wcFod2faXiUCsaV",
          // Schema text, applied by test/setup.ts before each test file.
          TEST_SCHEMA_SQL: schemaSql,
        },
      },
    }),
  ],
  test: {
    include: ["test/**/*.test.ts"],
    setupFiles: ["./test/setup.ts"],
  },
});
