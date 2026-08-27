---
keywords: [space, ci, dotnet, envloader, mask, r-0002]
main_idea: Space now has a GitHub workflow that runs real xUnit tests. Missing SDK skips locally by name. GitHub installs 8.0.x and must not skip. Not a product-green stamp. PR #2 unmerged.
models: [cursor-grok-4.6]
workflow: 2026-08-27_space-ci-honest
reuse: golden_rule
status: verified
cite: distill: E:\Netie\Internal\Workflow\ECOSYSTEM_EXECUTION_PLAN.md#5
repo: Space
date: 2026-08-27
---

# Space honest CI (2026-08-27)

PREFLIGHT: HIT - analog table said Space has no CI. STATUS said No CI.

## Main idea

A `dotnet test` on a WinExe-only solution exits 0 with no tests. That is inventing green. Four EnvLoader assertions (mask + sealed path) can fail. GitHub windows-latest installs the SDK. Local `scripts/ci-test.ps1` prints SKIP if `dotnet` is absent.

## Golden rule

> A compile-and-mask job is not a product-green stamp. PR #2 stays unmerged.

## Verify

```
dotnet test tests/NetieSpace.Tests/NetieSpace.Tests.csproj --nologo
```
