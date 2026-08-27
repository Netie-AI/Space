# STATUS

**Hard cap: 60 lines.** Older narrative moves to CHANGELOG.md; it does not accumulate here.

## Now

1. **Open PR #2** (`feat/document-chat-and-cortex-sync`): document chat, OCR/image
   editing, Cortex + OpenVault sync - 61 files committed; security follow-up landed
   (DPAPI-sealed keys, cloud OCR opt-in, credential-scan removed). Not merged.
2. **CI can fail.** `.github/workflows/ci.yml` runs `dotnet test` on windows-latest
   after setup-dotnet 8.0.x. Four EnvLoader assertions (mask + sealed path).
   Not a product-green stamp. Local `scripts/ci-test.ps1` names SKIP when
   `--list-sdks` is empty (host-without-SDK is not an SDK). GitHub does not skip.
3. **Naming collision** - "Netie Space" (this desktop doc workspace) vs Cortex "DMS
   Spaces" (ACL sandboxes) still confuses cross-repo docs; not resolved here.

## Next

- Merge or close PR #2 after this CI actually runs on the PR.
- Route primary AI path through OpenVault gate (called out in PR #3 review, not in tree).
- Draft PR #1 (demo video renderer) still open since 2026-07-28.

## Later

- Product identity in Netie constitution (document workspace vs warehouse Spaces).
- `docs/LOOP_STATE.md` / `PARKING_LOT.md` loop gates stale since 2026-07-14.
