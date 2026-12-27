# Epic 359 ticket 6: every claimed type, plus corrupt, large and non-ASCII names,
# shows content or details. Dot-sourced by check-app-shell.ps1 (Invoke-App, Check, $Exe, $Out, $root).
$matrix = Join-Path $Out "peek-matrix"
New-Item -ItemType Directory -Force -Path $matrix | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding $false

function Write-MatrixFile([string]$Name, [byte[]]$Bytes) {
    $path = Join-Path $matrix $Name
    $dir = Split-Path $path -Parent
    if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    [System.IO.File]::WriteAllBytes($path, $Bytes)
    return $path
}

$png = Join-Path $root "tests\fixtures\preview\Portrait_product.png"
$ts = Join-Path $root "tests\fixtures\preview\app.ts"
$pdf = Join-Path $root "tests\fixtures\preview\Q3_Report.pdf"
$md = Join-Path $root "tests\fixtures\preview\README.md"

$cases = @()

# Non-ASCII names of known types.
$cases += Write-MatrixFile "你好.ts" ([System.IO.File]::ReadAllBytes($ts))
$cases += Write-MatrixFile "café notes.ts" ([System.IO.File]::ReadAllBytes($ts))
$cases += Write-MatrixFile "файлы\app.ts" ([System.IO.File]::ReadAllBytes($ts))
$cases += Write-MatrixFile "很大.png" ([System.IO.File]::ReadAllBytes($png))
$cases += Write-MatrixFile "报告.pdf" ([System.IO.File]::ReadAllBytes($pdf))
$cases += Write-MatrixFile "说明.md" ([System.IO.File]::ReadAllBytes($md))

# Unknown text, corrupt archive, large text, empty, binary.
$cases += Write-MatrixFile "Makefile" $utf8.GetBytes("all:`n`techo héllo 你好`n")
$cases += Write-MatrixFile "坏了.zip" $utf8.GetBytes("this is not a zip at all")
$cases += Write-MatrixFile "empty.skill" ([byte[]]@())
$hugePath = Join-Path $matrix "huge.log"
[System.IO.File]::WriteAllText($hugePath, (New-Object string 'z', 1500000), $utf8)
$cases += $hugePath
$cases += Write-MatrixFile "blob.weird" ([byte[]](0, 1, 2, 0, 255))

# New picture and sound types (tiny valid-enough headers; peek must still pick a kind).
$cases += Write-MatrixFile "still.jfif" ([System.IO.File]::ReadAllBytes($png))
$cases += Write-MatrixFile "clip.avif" $utf8.GetBytes("ftypavif")
$cases += Write-MatrixFile "loop.apng" ([System.IO.File]::ReadAllBytes($png))
$cases += Write-MatrixFile "tone.opus" $utf8.GetBytes("OpusHead")
$cases += Write-MatrixFile "tone.wma" $utf8.GetBytes("wma")
$cases += Write-MatrixFile "tone.aiff" $utf8.GetBytes("FORM")

# Real audio via ffmpeg when present: decode path on the runner.
$ffmpeg = Get-Command ffmpeg -ErrorAction SilentlyContinue
if ($ffmpeg) {
    $wav = Join-Path $matrix "sine.wav"
    & ffmpeg -hide_banner -loglevel error -y -f lavfi -i "sine=frequency=440:duration=0.3" -c:a pcm_s16le $wav
    if (Test-Path $wav) { $cases += $wav }
}

$r = Invoke-App (@("--peek-kind") + $cases) 60
$blank = @()
foreach ($line in ($r.Out -split "`r?`n")) {
    if ($line -match '\tBLANK$') { $blank += $line }
}
Check "peek-kind matrix exit" ($r.Code -eq 0) "exit=$($r.Code) err=$($r.Err) out=$($r.Out)"
Check "peek-kind matrix no blank pane" ($blank.Count -eq 0) ($blank -join "; ")
Check "peek-kind matrix row count" (($r.Out -split "`r?`n" | Where-Object { $_ -match '\tshown$' }).Count -ge $cases.Count) "shown lines in: $($r.Out)"
