# CHANGELOG

Append-only. Never edited, only added to. Newest first.

## 2026-08-28

- Installed .NET 8 SDK locally and published a running `dist\NetieSpace` build on this laptop.
- Fixed `scripts/install-dotnet.ps1` (`-InstallType` is not a real `dotnet-install.ps1` flag).
- Confirmed: do not rewrite the WPF app in Rust (PARKING_LOT P7). Dropped process-spawn
  `netie-embed` on the summary path (spawn was the lag; the 256-d hash is <1ms in C#).
- Lighter Markdig pipeline for chat bubbles. `FindProjectRoot` walks to the sln so a local
  publish loads repo `.env` instead of reporting AI: none.
- Groq defaults: `llama-3.1-8b-instant` / `llama-3.3-70b-versatile` retired 2026-08-16 ->
  `openai/gpt-oss-20b` (Groq's named replacement). Stops summary 404 + fallback stall.
