# DropConvert client in Space

Keywords: dropconvert, airgpt-prompt, 8765, peek, loopback

main_idea: `DropConvertClient` is loopback-only. Peek shows DropConvert and AirGPT prompt when a file is open and the PDF workbench is off. A down server returns a status line. Port 8765 may be AirGPT; the client tells them apart with GET /api/health.

Do not import dropconvert.py. Token stays in `%LOCALAPPDATA%\DropConvert\api-token.txt` and is sent as `X-DropConvert-Token`. The prompt lands in `ChatPanel.AddNote`, not in the cloud send path.
