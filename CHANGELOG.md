# CHANGELOG

Append-only. Never edited, only added to. Newest first.

## 2026-08-27 - Honest CI (dotnet test can fail)

STATUS said "No CI". A workflow that runs `dotnet test` on a solution
with zero test projects would exit 0 and invent green.

Added `tests/NetieSpace.Tests` with four EnvLoader assertions
(MaskSecret empty/short/long, sealed `user.secrets` path vs plaintext
`user.env`). GitHub `.github/workflows/ci.yml` installs .NET 8 on
windows-latest and runs those tests. Local `scripts/ci-test.ps1`
prints SKIP when `dotnet` is not on PATH.

This is not a product-green stamp and does not merge PR #2.
