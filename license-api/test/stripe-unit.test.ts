import { describe, expect, it } from "vitest";
import { stripeRefId, verifyStripeSignature } from "../src/stripe";
import { hmacHex } from "./setup";

const SECRET = "whsec_test_fake";
const BODY = '{"id":"evt_test_unit","type":"ping"}';
const T = 1_700_000_000;

async function header(t = T, body = BODY, secret = SECRET): Promise<string> {
  return `t=${t},v1=${await hmacHex(secret, `${t}.${body}`)}`;
}

describe("verifyStripeSignature (injected nowSec)", () => {
  it("accepts a valid signature at the same second", async () => {
    expect(await verifyStripeSignature(BODY, await header(), SECRET, T)).toBe(true);
  });

  it("accepts at exactly the 300 s tolerance, both directions", async () => {
    expect(await verifyStripeSignature(BODY, await header(), SECRET, T + 300)).toBe(true);
    expect(await verifyStripeSignature(BODY, await header(), SECRET, T - 300)).toBe(true);
  });

  it("rejects at 301 s, both directions", async () => {
    expect(await verifyStripeSignature(BODY, await header(), SECRET, T + 301)).toBe(false);
    expect(await verifyStripeSignature(BODY, await header(), SECRET, T - 301)).toBe(false);
  });

  it("accepts when any one of several v1 values matches (secret rotation)", async () => {
    const good = (await header()).split(",")[1];
    const h = `t=${T},v1=${"f".repeat(64)},${good}`;
    expect(await verifyStripeSignature(BODY, h, SECRET, T)).toBe(true);
  });

  it("tolerates spaces after commas", async () => {
    const h = (await header()).replace(",", ", ");
    expect(await verifyStripeSignature(BODY, h, SECRET, T)).toBe(true);
  });

  it.each([
    ["empty header", ""],
    ["no t", `v1=${"a".repeat(64)}`],
    ["no v1", `t=${T},v0=${"a".repeat(64)}`],
    ["non-numeric t", `t=abc,v1=${"a".repeat(64)}`],
    ["garbage", "nonsense"],
  ])("rejects %s", async (_name, h) => {
    expect(await verifyStripeSignature(BODY, h, SECRET, T)).toBe(false);
  });

  it("rejects a tampered body", async () => {
    expect(await verifyStripeSignature(BODY + " ", await header(), SECRET, T)).toBe(false);
  });

  it("rejects the wrong secret", async () => {
    expect(await verifyStripeSignature(BODY, await header(T, BODY, "whsec_other_fake"), SECRET, T)).toBe(false);
  });

  it("rejects a v1 of the wrong length", async () => {
    expect(await verifyStripeSignature(BODY, `t=${T},v1=abcd`, SECRET, T)).toBe(false);
  });
});

describe("stripeRefId", () => {
  it("returns a plain string id", () => {
    expect(stripeRefId("cus_test_1", "cus_")).toBe("cus_test_1");
  });
  it("trims whitespace", () => {
    expect(stripeRefId("  sub_test_1 ", "sub_")).toBe("sub_test_1");
  });
  it("unwraps an expanded object", () => {
    expect(stripeRefId({ id: "sub_test_2", object: "subscription" }, "sub_")).toBe("sub_test_2");
  });
  it("rejects the wrong prefix", () => {
    expect(stripeRefId("sub_test_3", "cus_")).toBeNull();
  });
  it("accepts any id when no prefix is given", () => {
    expect(stripeRefId("anything_1")).toBe("anything_1");
  });
  it.each([null, undefined, "", "   ", 42, {}, { id: 7 }, []])("returns null for %j", (v) => {
    expect(stripeRefId(v, "cus_")).toBeNull();
  });
});
