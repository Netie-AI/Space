# STATUS

**Hard cap: 60 lines.** Older narrative moves to CHANGELOG.md; it does not accumulate here.

## Now

1. **Running on this laptop** - `dist\NetieSpace\NetieSpace.exe` (self-contained, .NET SDK 8.0.424
   installed under `%LOCALAPPDATA%\Microsoft\dotnet`). Tray up. Space preview works (live:
   Explorer files opened). AI: groq from local `.env`. OpenVault `:5000` offline - local keys.
2. **Rust whole-app rewrite: refused.** PARKING_LOT P7 + PRD out-of-scope (Windows net8 WPF).
   Process-spawn `netie-embed.exe` is slower than in-process C# hash - skipped. FFmpeg and
   whisper.cpp stay native. A Rust cdylib needs a measured win + a DR.
3. **Open ticket** - GitHub #3 SEC-01 (undisclosed egress). Only live issue.

## Next

- User: select a file in Explorer or Desktop, press Space. Esc closes. Chat needs a key (tray).
- Keep smoothness on the UI thread (WPF / WebView2). Do not start a rewrite epic.
- SEC-01, then OpenVault gate when `:5000` is up. Draft PR #1 (demo video) still open.

## Later

- Product identity: this desktop app vs Cortex DMS "Spaces".
- `docs/LOOP_STATE.md` / `PARKING_LOT.md` loop gates stale since 2026-07-14.
