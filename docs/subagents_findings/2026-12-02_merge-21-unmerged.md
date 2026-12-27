# 21 unmerged remotes vs origin/main

Keywords: merge, unmerged-branches, leftover-dest, intelligent-galileo, convert_engine, parking-lot

main_idea: 280 remotes are already in origin/main. Merge only `claude/intelligent-galileo-08mk8n`. Skip `chore/consolidate-space` (ancestor) and demo-video. Port leftover dest patterns once from tip `html-mso-stylename-828f` into current `tools/convert_engine.py`; do not merge the 15 stacked dest branches. Billing-gate is optional. P7 / Space#3 / NeedsEngine stay parked.

Composer 2.5 bake-off [merge classify](3a04027b-b055-45f4-b4df-a0735c6a891d) agreed on galileo-only merge but listed each dest branch as CHERRY-PICK.

Composer fast [merge classify](a6ebcc0f-73e5-451b-916a-95a6f759eaa2) is the cleaner verdict: SKIP the 16 stacked dest remotes; CHERRY-PICK `tools/convert_engine.py` from tip `html-mso-stylename-828f` only; optional CHERRY-PICK of `gha-billing-gate-828f` CI split files. Same 2h list and risks (Windows unproven S50, AGPL/pymupdf surface, EP FORM + 31 runners). Use this over per-branch dest cherry-picks.

Claude opus [merge classify](7d52f471-cbde-4d1b-a3c9-720a157eade0): galileo -> main is a **fast-forward** (main has no unique commits). Do not merge dest stack wholesale (August CI/STATUS conflict). New risk: 44 uncommitted files (DropConvert, HotkeyWindow, tests/ui) are lost if we FF before commit. Tag main before merge. Billing-gate: take workflow files only, leave stale STATUS/PARKING_LOT/HUMAN_PARKED. 2h: commit dirty tree, FF main, billing CI, pdf-repair + img-repair, vid-meme.

GPT 5.6 [merge classify](0d8f8eb3-c89f-4072-93a1-bdc1de291847) agrees galileo MERGE / consolidate SKIP / demo SKIP, but reverts dest to per-branch CHERRY-PICK (ignore; use tip port). New claims to verify: ~253 files / 35k insertions vs main; `git diff --check` whitespace failures; billing lock needed so dest PRs do not burn Windows minutes.

CI explore [billing vs demo](70cfabe6-4658-4668-af0c-4cccf345f1da): **SKIP** `gha-billing-gate-828f` wholesale -- current `ci.yml` already runs Windows + engine gate + `check-app-shell.ps1`; the branch split would drop those. Optional copy only of `scripts/gha-billing-check.sh` + `docs/HUMAN_GHA_BILLING.md` if hosted runners are still spend-locked. **SKIP** `netie-space-demo-video-12b3` -- current `scripts/demo_video/` is already ahead (`ce6e3b6`). Whitespace `git diff --check` is real but CI does not gate on it.

Gemini neon [merge classify](638d9ead-b430-4bb3-a6b1-c487b794f330) matches composer-fast: FF galileo, skip 16 dest ancestors, port `convert_engine.py` + `tests/test_convert_engine.py` from stylename tip only. Disagrees on billing: wants path-split adapted to keep S50 steps. Keep CI-explore SKIP of the three-file split. Confirms dest range is `gha-billing-gate-828f..html-mso-stylename-828f` (2-file).

Gemini carbon [merge classify](16a4aa76-71e7-473a-b4ae-2f7f4e4393df) same dest/galileo map. Extra: `convert_engine.py` claimed untouched between main and galileo HEAD (port is clean). Extra risk: `publish.ps1 -IncludeVenv` fails if `.venv` holds pymupdf (engine gate). Still wants billing path-split; do not take it.

Claude fable [merge classify](1feef394-0559-4929-9376-e7d813a8b22d): dest = checkout the two convert files from tip, not merge. **Commit the 44 dirty paths as one unit** -- modified `App.xaml.cs` / `PreviewWindow.xaml.cs` / tests csproj reference untracked `DropConvertClient.cs` and `HotkeyWindow.cs`; a partial commit breaks the build. Demo-video already on main newer. Billing-gate is the dest-stack base; founder must waive 08-27 runner lock before CI split work. `convert_engine.py` still has 77 pymupdf hits (unchanged from main, not new). Deleted `AirGptChatSync.cs` / `PdfMergeService.cs` need a cross-repo grep before merge.

Grok 4.7 [merge classify](20f98827-60bd-475a-9c7a-1417228ddf91): same galileo FF + dest tip port. **SKIP billing-gate** (agrees with CI explore; split replaces Windows `dotnet test`). Dest engine delta vs HEAD claimed +109/-6. Disagrees on dirty tree: **stash off the FF** so DropConvert/PreviewWindow do not ride along. Do not take that: STATUS item 1 is DropConvert peek, so commit the 44 paths as one unit then FF. Skip `pdf-sign-self` this wave (Adobe panel still human). `require_pymupdf()` still 8 call sites on main, not new.

## Bake-off (same prompt)

| Model | Dest stack | Billing | Dirty tree | Unique hit |
|---|---|---|---|---|
| composer 2.5 | per-branch cherry-pick (weak) | cherry-pick | not emphasized | -- |
| composer fast | tip-only (strong) | cherry-pick | not emphasized | skip 16 dest remotes |
| gemini neon | tip-only | path-split keep S50 | stash/commit | dest range `gha-billing-gate..stylename` |
| gemini carbon | tip-only | path-split | triage first | convert files identical on main/HEAD (verified) |
| claude opus | tip-only | workflows only | **commit then FF** | FF, tag main |
| claude fable | two-file checkout | hand-port split | **one unit or build break** | DropConvert/HotkeyWindow coupling (verified) |
| grok 4.7 | tip-only | **SKIP** | stash off merge | dest +109/-6; skip pdf-sign-self |
| gpt 5.6 | per-branch (weak) | lock needed | not emphasized | 253 files / 35k (verified); whitespace (real, not CI-gated) |

Best overall: composer fast + claude fable + grok 4.7. Weakest dest map: composer 2.5 and gpt 5.6 (per-branch). Billing winner: grok 4.7 + CI explore SKIP.
