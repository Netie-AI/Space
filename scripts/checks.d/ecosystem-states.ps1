# Epic 359 ticket 7: DropConvert / AirGPT not-installed vs not-running, plus a loopback round trip.
# Dot-sourced by check-app-shell.ps1.

$eco = Join-Path $Out "ecosystem"
New-Item -ItemType Directory -Force -Path $eco | Out-Null

$st = Invoke-App @("--ecosystem-status") 20
Check "ecosystem-status exit" ($st.Code -eq 0) "exit=$($st.Code) err=$($st.Err) out=$($st.Out)"
Check "ecosystem-status names both apps" (($st.Out -match 'dropconvert\t') -and ($st.Out -match 'airgpt\t')) $st.Out
Check "ecosystem-status no silent down" ($st.Out -notmatch '\t$') $st.Out

$probe = New-Object System.Net.Sockets.TcpListener ([System.Net.IPAddress]::Loopback, 0)
$probe.Start()
$port = ([System.Net.IPEndPoint]$probe.LocalEndpoint).Port
$probe.Stop()
$prefix = "http://127.0.0.1:$port/"

$job = Start-Job -ScriptBlock {
    param($listenPrefix)
    $l = New-Object System.Net.HttpListener
    $l.Prefixes.Add($listenPrefix)
    $l.Start()
    try {
        while ($l.IsListening) {
            $ctx = $l.GetContext()
            $path = $ctx.Request.Url.AbsolutePath
            if ($path -eq "/api/health") {
                $bytes = [Text.Encoding]::UTF8.GetBytes('{"uptime_s":1,"ok":true}')
                $ctx.Response.ContentType = "application/json"
            } elseif ($path -eq "/api/convert") {
                $bytes = [Text.Encoding]::UTF8.GetBytes('{"ok":true,"queued":true}')
                $ctx.Response.StatusCode = 202
                $ctx.Response.ContentType = "application/json"
            } else {
                $bytes = [Text.Encoding]::UTF8.GetBytes("{}")
                $ctx.Response.StatusCode = 404
            }
            $ctx.Response.ContentLength64 = $bytes.Length
            $ctx.Response.OutputStream.Write($bytes, 0, $bytes.Length)
            $ctx.Response.Close()
        }
    } catch { }
    try { $l.Stop(); $l.Close() } catch { }
} -ArgumentList $prefix

Start-Sleep -Milliseconds 400
$alive = (Get-Job -Id $job.Id).State -eq "Running"
Check "dropconvert loopback listener" $alive "port=$port state=$((Get-Job -Id $job.Id).State)"

if ($alive) {
    $prev = $env:NETIE_DROPCONVERT_URL
    $env:NETIE_DROPCONVERT_URL = "http://127.0.0.1:$port"
    $note = Join-Path $eco "round.txt"
    Set-Content -Path $note -Value "hello from Space" -Encoding ASCII
    $conv = Invoke-App @("--dropconvert-convert", $note) 30
    $env:NETIE_DROPCONVERT_URL = $prev
    Check "dropconvert round trip" (
        ($conv.Code -eq 0) -and (
            ($conv.Out -match 'Queued') -or ($conv.Out -match 'Saved ') -or ($conv.Out -match 'Dropped ')
        )
    ) "exit=$($conv.Code) out=$($conv.Out) err=$($conv.Err)"
}

try { Stop-Job $job -ErrorAction SilentlyContinue; Remove-Job $job -Force -ErrorAction SilentlyContinue } catch { }
