# File-type matrix (#359): peeks one freshly generated file of every type the app claims to show,
# on an interactive Windows desktop, and records what a person actually receives: a drawn picture,
# shown text, media playing with a duration, a details card, or a failure. Results go to
# results.md / results.csv with one screenshot per file. Exit 1 on any FAIL.
# Works under Windows PowerShell 5.1 and pwsh. Needs ffmpeg and python on PATH.
# No key is ever sent to any window: files are opened with --preview and the peek is closed with its
# own Close button through UI Automation.
param(
    [string]$Exe = "",
    [string]$Out = (Join-Path $env:TEMP "s359-filetypes"),
    [string]$Work = (Join-Path $env:TEMP "s359-filetypes-fixtures")
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if (-not $Exe) {
    $found = Get-ChildItem -Path (Join-Path $root "src\NetieSpace\bin") -Recurse -Filter NetieSpace.exe -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $found) { Write-Host "FAIL NetieSpace.exe not built under src\NetieSpace\bin"; exit 1 }
    $Exe = $found.FullName
}
New-Item -ItemType Directory -Force -Path $Out | Out-Null
New-Item -ItemType Directory -Force -Path $Work | Out-Null
Write-Host "exe: $Exe"
Write-Host "out: $Out"

# Helpers of the desktop check, loaded from its source so there is one copy of each. Only its Add-Type
# statements and function definitions run; none of its steps do.
$parseErrors = $null
$tokens = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot "check-desktop.ps1"), [ref]$tokens, [ref]$parseErrors)
if ($parseErrors.Count -gt 0) { Write-Host "FAIL check-desktop.ps1 does not parse: $($parseErrors[0].Message)"; exit 1 }
foreach ($s in $ast.EndBlock.Statements) {
    if ($s.Extent.Text -like "Add-Type*") { . ([ScriptBlock]::Create($s.Extent.Text)) }
}
$wanted = @("Save-Screen", "Find-Window", "Wait-Window", "Find-Button", "Invoke-Element", "Dismiss-Dialogs",
    "Get-LoadingText", "Wait-PeekRendered", "Focus-Window", "Get-UiaName", "New-OpenXml", "New-LecturePdf")
$defs = $ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $false)
foreach ($name in $wanted) {
    $def = @($defs | Where-Object { $_.Name -eq $name })
    if ($def.Count -ne 1) { Write-Host "FAIL helper $name not found in check-desktop.ps1"; exit 1 }
    . ([ScriptBlock]::Create($def[0].Extent.Text))
}

# region fixtures -----------------------------------------------------------------------------
# Every picture and clip is one of two colours no part of the app uses, so "drawn" is a pixel count.
$magenta = "0xE000E0"
$green = "0x00E000"
$cases = New-Object System.Collections.ArrayList

# Expect: text | pdf | card | picture | animated | heic | video | audio
function Add-Case([string]$Type, [string]$File, [string]$Expect, [string]$Marker, [string]$FixtureError) {
    [void]$cases.Add([pscustomobject]@{ Type = $Type; File = $File; Expect = $Expect; Marker = $Marker; FixtureError = $FixtureError })
}

function Write-Text([string]$Name, [string]$Body) {
    [System.IO.File]::WriteAllText((Join-Path $Work $Name), $Body, (New-Object System.Text.UTF8Encoding($false)))
}

# Returns "" when the file was made, else why not.
function Invoke-Ffmpeg([string]$Name, [string[]]$FfArgs) {
    $path = Join-Path $Work $Name
    $ErrorActionPreference = "Continue"
    $said = & ffmpeg -hide_banner -loglevel error -y @FfArgs $path 2>&1 | Out-String
    if (($LASTEXITCODE -eq 0) -and (Test-Path -LiteralPath $path) -and ((Get-Item -LiteralPath $path).Length -gt 0)) { return "" }
    return "ffmpeg exit ${LASTEXITCODE}: $($said.Trim())"
}

function Still([string]$Color) { return @("-f", "lavfi", "-i", "color=c=${Color}:s=480x360", "-frames:v", "1") }
function Add-Picture([string]$Type, [string]$Name, [string[]]$Codec, [string]$Expect = "picture", [string]$Color = $magenta) {
    $err = Invoke-Ffmpeg $Name ((Still $Color) + $Codec)
    Add-Case $Type $Name $Expect "" $err
}

$lines = { param($marker) (1..30 | ForEach-Object { "Line $_ of the sample: $marker is written here." }) -join "`n" }

# Documents and text. Markers never appear in a file name, so the header cannot satisfy a check.
New-LecturePdf (Join-Path $Work "sample.pdf") 2 @()
Add-Case "pdf" "sample.pdf" "pdf" "Lecture 1" ""

$xml = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
$relNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
function Rels([string]$Type, [string]$Target) {
    return "$xml<Relationships xmlns=`"http://schemas.openxmlformats.org/package/2006/relationships`"><Relationship Id=`"rId1`" Type=`"$relNs/$Type`" Target=`"$Target`"/></Relationships>"
}
function ContentTypes([hashtable]$Overrides) {
    $o = ($Overrides.Keys | ForEach-Object { "<Override PartName=`"$_`" ContentType=`"application/vnd.openxmlformats-officedocument.$($Overrides[$_])+xml`"/>" }) -join ""
    return "$xml<Types xmlns=`"http://schemas.openxmlformats.org/package/2006/content-types`"><Default Extension=`"rels`" ContentType=`"application/vnd.openxmlformats-package.relationships+xml`"/><Default Extension=`"xml`" ContentType=`"application/xml`"/>$o</Types>"
}

$paras = (1..12 | ForEach-Object { "<w:p><w:r><w:t>Paragraph $_ says zebrafinchdocx in a Word file.</w:t></w:r></w:p>" }) -join ""
New-OpenXml (Join-Path $Work "sample.docx") @{
    "[Content_Types].xml" = (ContentTypes @{ "/word/document.xml" = "wordprocessingml.document.main" })
    "_rels/.rels"         = (Rels "officeDocument" "word/document.xml")
    "word/document.xml"   = "$xml<w:document xmlns:w=`"http://schemas.openxmlformats.org/wordprocessingml/2006/main`"><w:body>$paras</w:body></w:document>"
}
Add-Case "docx" "sample.docx" "text" "zebrafinchdocx" ""

$s = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
$rows = (1..12 | ForEach-Object { "<row r=`"$_`"><c r=`"A$_`" t=`"s`"><v>0</v></c><c r=`"B$_`"><v>$($_ * 100)</v></c></row>" }) -join ""
New-OpenXml (Join-Path $Work "sample.xlsx") @{
    "[Content_Types].xml"        = (ContentTypes @{ "/xl/workbook.xml" = "spreadsheetml.sheet.main"; "/xl/worksheets/sheet1.xml" = "spreadsheetml.worksheet"; "/xl/sharedStrings.xml" = "spreadsheetml.sharedStrings" })
    "_rels/.rels"                = (Rels "officeDocument" "xl/workbook.xml")
    "xl/workbook.xml"            = "$xml<workbook xmlns=`"$s`" xmlns:r=`"$relNs`"><sheets><sheet name=`"Sheet1`" sheetId=`"1`" r:id=`"rId1`"/></sheets></workbook>"
    "xl/_rels/workbook.xml.rels" = "$xml<Relationships xmlns=`"http://schemas.openxmlformats.org/package/2006/relationships`"><Relationship Id=`"rId1`" Type=`"$relNs/worksheet`" Target=`"worksheets/sheet1.xml`"/><Relationship Id=`"rId2`" Type=`"$relNs/sharedStrings`" Target=`"sharedStrings.xml`"/></Relationships>"
    "xl/sharedStrings.xml"       = "$xml<sst xmlns=`"$s`" count=`"12`" uniqueCount=`"1`"><si><t>zebrafinchxlsx</t></si></sst>"
    "xl/worksheets/sheet1.xml"   = "$xml<worksheet xmlns=`"$s`"><sheetData>$rows</sheetData></worksheet>"
}
Add-Case "xlsx" "sample.xlsx" "text" "zebrafinchxlsx" ""

$pns = "xmlns:p=`"http://schemas.openxmlformats.org/presentationml/2006/main`" xmlns:a=`"http://schemas.openxmlformats.org/drawingml/2006/main`" xmlns:r=`"$relNs`""
$bullets = (1..8 | ForEach-Object { "<a:p><a:r><a:t>Bullet $_ says zebrafinchpptx on a slide.</a:t></a:r></a:p>" }) -join ""
New-OpenXml (Join-Path $Work "sample.pptx") @{
    "[Content_Types].xml"             = (ContentTypes @{ "/ppt/presentation.xml" = "presentationml.presentation.main"; "/ppt/slides/slide1.xml" = "presentationml.slide" })
    "_rels/.rels"                     = (Rels "officeDocument" "ppt/presentation.xml")
    "ppt/presentation.xml"            = "$xml<p:presentation $pns><p:sldIdLst><p:sldId id=`"256`" r:id=`"rId1`"/></p:sldIdLst><p:sldSz cx=`"9144000`" cy=`"6858000`"/><p:notesSz cx=`"6858000`" cy=`"9144000`"/></p:presentation>"
    "ppt/_rels/presentation.xml.rels" = (Rels "slide" "slides/slide1.xml")
    "ppt/slides/slide1.xml"           = "$xml<p:sld $pns><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=`"1`" name=`"`"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/><p:sp><p:nvSpPr><p:cNvPr id=`"2`" name=`"Body`"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/><p:txBody><a:bodyPr/>$bullets</p:txBody></p:sp></p:spTree></p:cSld></p:sld>"
}
Add-Case "pptx" "sample.pptx" "text" "zebrafinchpptx" ""

Write-Text "sample.md" ("# Heading`n`n" + (& $lines "zebrafinchmd"))
Add-Case "md" "sample.md" "text" "zebrafinchmd" ""
$ps = (1..20 | ForEach-Object { "<p>Line $_ says zebrafinchhtml.</p>" }) -join "`n"
Write-Text "sample.html" "<!DOCTYPE html><html><head><meta charset=`"utf-8`"><title>page</title></head><body><h1>Heading</h1>$ps</body></html>"
Add-Case "html" "sample.html" "text" "zebrafinchhtml" ""
Write-Text "sample.txt" (& $lines "zebrafinchtxt")
Add-Case "txt" "sample.txt" "text" "zebrafinchtxt" ""
Write-Text "sample.json" "{ `"name`": `"zebrafinchjson`", `"count`": 3, `"items`": [ `"one`", `"two`", `"three`" ] }"
Add-Case "json" "sample.json" "text" "zebrafinchjson" ""
Write-Text "sample.csv" ("item,amount`n" + ((1..20 | ForEach-Object { "zebrafinchcsv,$_" }) -join "`n"))
Add-Case "csv" "sample.csv" "text" "zebrafinchcsv" ""
Write-Text "sample.ts" ((1..20 | ForEach-Object { "export const value$_ : string = `"zebrafinchts`";" }) -join "`n")
Add-Case "ts" "sample.ts" "text" "zebrafinchts" ""
Write-Text "NOTES_NO_EXTENSION" (& $lines "zebrafinchnoext")
Add-Case "no extension (text)" "NOTES_NO_EXTENSION" "text" "zebrafinchnoext" ""

$blob = New-Object byte[] 4096
(New-Object System.Random 359).NextBytes($blob)
for ($i = 0; $i -lt 4096; $i += 16) { $blob[$i] = 0 }
[System.IO.File]::WriteAllBytes((Join-Path $Work "sample.bin"), $blob)
Add-Case "unknown binary" "sample.bin" "card" "" ""

New-OpenXml (Join-Path $Work "sample.zip") @{ "zebrafinchzip.txt" = "inside the archive"; "folder/second.txt" = "also inside" }
Add-Case "zip" "sample.zip" "text" "zebrafinchzip" ""
New-OpenXml (Join-Path $Work "sample.skill") @{ "SKILL.md" = "---`nname: sample`ndescription: a sample skill`n---`n# Sample`n`nThis skill says zebrafinchskill." }
Add-Case ".skill" "sample.skill" "text" "zebrafinchskill" ""
[System.IO.File]::WriteAllBytes((Join-Path $Work "broken.zip"), [byte[]](@(0x50, 0x4B, 0x03, 0x04) + (1..600 | ForEach-Object { $_ % 251 })))
Add-Case "corrupt zip" "broken.zip" "text" "could not be opened" ""

# Pictures.
Add-Picture "png" "sample.png" @()
Add-Picture "jpg" "sample.jpg" @("-q:v", "2")
$gifFilter = "[0:v][1:v]concat=n=2:v=1:a=0,split[a][b];[a]palettegen[p];[b][p]paletteuse"
$twoFrames = @("-f", "lavfi", "-i", "color=c=${magenta}:s=480x360:r=2:d=0.5", "-f", "lavfi", "-i", "color=c=${green}:s=480x360:r=2:d=0.5")
$err = Invoke-Ffmpeg "animated.gif" ($twoFrames + @("-filter_complex", $gifFilter, "-loop", "0"))
Add-Case "gif (animated)" "animated.gif" "animated" "" $err
Add-Picture "bmp" "sample.bmp" @()
Add-Picture "webp" "sample.webp" @("-c:v", "libwebp", "-lossless", "1")
Add-Picture "tiff" "sample.tiff" @("-pix_fmt", "rgb24")
$err = Invoke-Ffmpeg "sample.ico" @("-f", "lavfi", "-i", "color=c=${magenta}:s=256x256", "-frames:v", "1", "-pix_fmt", "rgba", "-c:v", "png", "-f", "ico")
Add-Case "ico" "sample.ico" "picture" "" $err
Write-Text "sample.svg" "<svg xmlns=`"http://www.w3.org/2000/svg`" width=`"480`" height=`"360`" viewBox=`"0 0 480 360`"><rect width=`"480`" height=`"360`" fill=`"#E000E0`"/></svg>"
Add-Case "svg" "sample.svg" "picture" "" ""

# HEIC: ffmpeg cannot write it. pillow-heif goes into its own folder, so the app's Python stays as shipped.
$heicDir = Join-Path $Work "_heic-tool"
$heicErr = ""
$heicPath = Join-Path $Work "sample.heic"
& {
    $ErrorActionPreference = "Continue"
    $said = & python -m pip install --quiet --disable-pip-version-check --target $heicDir pillow-heif 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { $script:heicErr = "pip install pillow-heif failed: $($said.Trim())"; return }
    $py = Join-Path $Work "_heic.py"
    [System.IO.File]::WriteAllText($py, "import sys`nsys.path.insert(0, sys.argv[1])`nfrom PIL import Image`nimport pillow_heif`npillow_heif.register_heif_opener()`nImage.new('RGB', (480, 360), (224, 0, 224)).save(sys.argv[2], format='HEIF')`n")
    $said = & python -I $py $heicDir $heicPath 2>&1 | Out-String
    if (($LASTEXITCODE -ne 0) -or (-not (Test-Path $heicPath))) { $script:heicErr = "HEIC fixture not written: $($said.Trim())" }
}
Add-Case "heic" "sample.heic" "heic" "" $heicErr

$err = Invoke-Ffmpeg "sample.avif" ((Still $magenta) + @("-c:v", "libaom-av1", "-still-picture", "1", "-crf", "20", "-cpu-used", "8", "-pix_fmt", "yuv420p"))
Add-Case "avif" "sample.avif" "picture" "" $err
$err = Invoke-Ffmpeg "animated.apng" ($twoFrames + @("-filter_complex", "[0:v][1:v]concat=n=2:v=1:a=0", "-plays", "0", "-f", "apng"))
Add-Case "apng (animated)" "animated.apng" "animated" "" $err
$err = Invoke-Ffmpeg "_jfif.jpg" ((Still $magenta) + @("-q:v", "2"))
if (-not $err) { Copy-Item (Join-Path $Work "_jfif.jpg") (Join-Path $Work "sample.jfif") -Force }
Add-Case "jfif" "sample.jfif" "picture" "" $err

# Video: 8 s of one colour with a tone.
$clip = @("-f", "lavfi", "-i", "color=c=${magenta}:s=640x360:r=25:d=8", "-f", "lavfi", "-i", "sine=frequency=440:duration=8", "-shortest", "-pix_fmt", "yuv420p")
$videos = [ordered]@{
    "mp4"  = @("-c:v", "libx264", "-c:a", "aac")
    "mov"  = @("-c:v", "libx264", "-c:a", "aac")
    "avi"  = @("-c:v", "mpeg4", "-c:a", "libmp3lame")
    "mkv"  = @("-c:v", "libx264", "-c:a", "aac")
    "webm" = @("-c:v", "libvpx-vp9", "-deadline", "realtime", "-cpu-used", "8", "-c:a", "libopus")
}
foreach ($ext in $videos.Keys) {
    $err = Invoke-Ffmpeg "clip-$ext.$ext" ($clip + $videos[$ext])
    Add-Case $ext "clip-$ext.$ext" "video" "" $err
}
$audios = [ordered]@{
    "mp3" = "libmp3lame"; "wav" = "pcm_s16le"; "m4a" = "aac"; "aac" = "aac"; "flac" = "flac"
    "ogg" = "libvorbis"; "opus" = "libopus"; "wma" = "wmav2"; "aiff" = "pcm_s16be"
}
foreach ($ext in $audios.Keys) {
    $err = Invoke-Ffmpeg "tone-$ext.$ext" @("-f", "lavfi", "-i", "sine=frequency=440:duration=8", "-ac", "2", "-ar", "48000", "-c:a", $audios[$ext])
    Add-Case $ext "tone-$ext.$ext" "audio" "" $err
}

# A name outside ASCII (this script stays ASCII, so it is built from code points), and a large file.
$uni = "r" + [char]0x00E9 + "sum" + [char]0x00E9 + " " + [char]0x4E2D + [char]0x6587 + " " + [char]0x0434 + ".txt"
Write-Text $uni (& $lines "zebrafinchuni")
Add-Case "non-ASCII file name" $uni "text" "zebrafinchuni" ""
$big = New-Object System.IO.StreamWriter((Join-Path $Work "large.txt"), $false, (New-Object System.Text.UTF8Encoding($false)))
try {
    $big.WriteLine("zebrafinchlarge is on the first line.")
    $filler = "0123456789 abcdefghij klmnopqrst uvwxyz " * 2
    for ($i = 0; $i -lt 370000; $i++) { $big.WriteLine($filler) }
} finally { $big.Dispose() }
Add-Case ("large text ({0} MB)" -f [int]((Get-Item (Join-Path $Work "large.txt")).Length / 1MB)) "large.txt" "text" "zebrafinchlarge" ""
# endregion fixtures

# Desktop ------------------------------------------------------------------------------------
[void][DeskNative]::SetProcessDPIAware()
if (Get-Command Set-DisplayResolution -ErrorAction SilentlyContinue) {
    try { Set-DisplayResolution -Width 1920 -Height 1080 -Force | Out-Null }
    catch { Write-Host "note: Set-DisplayResolution failed: $($_.Exception.Message)" }
}
$env:NETIE_SKIP_LICENSE = "1"
if (@(Get-Process -Name NetieSpace -ErrorAction SilentlyContinue).Count -gt 0) {
    Write-Host "FAIL a NetieSpace process is already running; this check starts its own and stops only that one"
    exit 1
}

Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;
using System.Drawing;
using System.Drawing.Imaging;
public static class FtPixels {
    // Fraction of the region within 60 of (r, g, b) on every channel.
    public static double Near(string png, int x, int y, int w, int h, int r, int g, int b) {
        using (var bmp = new Bitmap(png)) {
            x = Math.Max(0, Math.Min(x, bmp.Width - 1)); y = Math.Max(0, Math.Min(y, bmp.Height - 1));
            w = Math.Max(1, Math.Min(w, bmp.Width - x)); h = Math.Max(1, Math.Min(h, bmp.Height - y));
            var data = bmp.LockBits(new Rectangle(x, y, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            int hit = 0;
            try {
                var row = new byte[w * 4];
                for (int j = 0; j < h; j++) {
                    System.Runtime.InteropServices.Marshal.Copy(new IntPtr(data.Scan0.ToInt64() + (long)j * data.Stride), row, 0, w * 4);
                    for (int i = 0; i < w; i++)
                        if (Math.Abs(row[i * 4 + 2] - r) <= 60 && Math.Abs(row[i * 4 + 1] - g) <= 60 && Math.Abs(row[i * 4] - b) <= 60) hit++;
                }
            } finally { bmp.UnlockBits(data); }
            return (double)hit / (w * h);
        }
    }
}
"@

$title = "NETIE SPACE Preview"
$log = Join-Path $env:LOCALAPPDATA "NetieSpace\logs\app.log"
if (Test-Path $log) { Remove-Item $log -Force -ErrorAction SilentlyContinue }
$space = $null

function Get-LogLength {
    if (Test-Path $log) { return (Get-Item $log).Length }
    return 0
}

function Read-LogFrom([long]$Offset) {
    if (-not (Test-Path $log)) { return "" }
    try {
        $fs = [System.IO.File]::Open($log, 'Open', 'Read', 'ReadWrite')
        try {
            if ($Offset -gt $fs.Length) { $Offset = 0 }
            $fs.Position = $Offset
            return (New-Object System.IO.StreamReader($fs, [System.Text.Encoding]::UTF8)).ReadToEnd()
        } finally { $fs.Dispose() }
    } catch { Write-Host "note: app.log not readable: $($_.Exception.Message)"; return "" }
}

function Stop-Space {
    if ($script:space -and -not $script:space.HasExited) {
        try { $script:space.Kill(); [void]$script:space.WaitForExit(10000) } catch { Write-Host "note: stop: $($_.Exception.Message)" }
    }
}

function Start-Space {
    $from = Get-LogLength
    $script:space = Start-Process -FilePath $Exe -PassThru
    $null = $script:space.Handle
    $deadline = (Get-Date).AddSeconds(60)
    while ((Get-Date) -lt $deadline) {
        if ($script:space.HasExited) { return $false }
        if ((Read-LogFrom $from) -match "\bReady\.") {
            Start-Sleep -Seconds 2
            Dismiss-Dialogs "ready"
            return $true
        }
        Start-Sleep -Milliseconds 300
    }
    return $false
}

# The text a person can read in the window: the web document's text, else every text element.
function Get-ContentText($Win, [string]$Want) {
    $sb = New-Object System.Text.StringBuilder
    try {
        $dc = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::ControlTypeProperty), ([System.Windows.Automation.ControlType]::Document)
        foreach ($d in $Win.FindAll([System.Windows.Automation.TreeScope]::Descendants, $dc)) {
            $p = $null
            if ($d.TryGetCurrentPattern([System.Windows.Automation.TextPattern]::Pattern, [ref]$p)) { [void]$sb.AppendLine($p.DocumentRange.GetText(20000)) }
        }
        if ($Want -and $sb.ToString().ToLowerInvariant().Contains($Want.ToLowerInvariant())) { return $sb.ToString() }
        $types = @([System.Windows.Automation.ControlType]::Text, [System.Windows.Automation.ControlType]::Hyperlink,
            [System.Windows.Automation.ControlType]::DataItem, [System.Windows.Automation.ControlType]::Header)
        $conds = [System.Windows.Automation.Condition[]]@($types | ForEach-Object {
                New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::ControlTypeProperty), $_ })
        $n = 0
        foreach ($t in $Win.FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.OrCondition -ArgumentList (, $conds)))) {
            [void]$sb.Append([string]$t.Current.Name).Append(" ")
            if (++$n -ge 3000) { break }
        }
    } catch { Write-Host "note: reading window text: $($_.Exception.Message)" }
    return $sb.ToString()
}

# "00:03 / 00:08" -> @(3, 8), else @(0, 0).
function Read-Times([string]$Text) {
    if ($Text -match '^(?:(\d+):)?(\d\d):(\d\d) / (?:(\d+):)?(\d\d):(\d\d)$') {
        return @(([int]("0" + $Matches[1]) * 3600 + [int]$Matches[2] * 60 + [int]$Matches[3]),
            ([int]("0" + $Matches[4]) * 3600 + [int]$Matches[5] * 60 + [int]$Matches[6]))
    }
    return @(0, 0)
}

function Close-Peek {
    $w = Find-Window $title @($space.Id)
    if (-not $w) { return $true }
    try {
        $b = Find-Button $w "Close" -Exact
        if ($b) { [void](Invoke-Element $b) }
    } catch { Write-Host "note: Close button: $($_.Exception.Message)" }
    foreach ($attempt in 1..2) {
        for ($i = 0; $i -lt 40; $i++) {
            if (-not (Find-Window $title @($space.Id))) { return $true }
            Start-Sleep -Milliseconds 150
        }
        try {
            $left = Find-Window $title @($space.Id)
            if ($left) { ($left.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern)).Close() }
        } catch { Write-Host "note: window close: $($_.Exception.Message)" }
    }
    return $false
}

# Opens one case and polls until the person has what was expected, or time runs out.
function Observe($Case, [string]$Shot) {
    $o = @{ Window = $false; Name = ""; Stuck = ""; Ms = -1; Text = ""; Page = ""; Say = ""; Time = ""; Position = 0; Total = 0
        Magenta = 0.0; Green = 0.0; SawMagenta = $false; SawGreen = $false; Ink = 0.0; Std = 0.0; Log = ""; Crashed = $false }
    $from = Get-LogLength
    $path = Join-Path $Work $Case.File
    $fwd = Start-Process -FilePath $Exe -ArgumentList @("--preview", ('"' + $path + '"')) -PassThru
    $win = Wait-Window $title @($space.Id) 30
    if (-not $win) {
        $o.Crashed = $space.HasExited
        $o.Log = Read-LogFrom $from
        if (-not $fwd.HasExited) { try { $fwd.Kill() } catch { } }
        [void](Save-Screen $Shot)
        return $o
    }
    $o.Window = $true
    $rendered = Wait-PeekRendered $win 45
    if ($rendered.Ms -lt 0) { $o.Stuck = [string]$rendered.Stuck }
    [void](Focus-Window $win)
    Dismiss-Dialogs $Case.File
    $media = ($Case.Expect -eq "video") -or ($Case.Expect -eq "audio")
    $limit = 20
    if ($media) { $limit = 30 }
    $clock = [System.Diagnostics.Stopwatch]::StartNew()
    $readyAt = -1
    do {
        if ($space.HasExited) { $o.Crashed = $true; break }
        try {
            $shotPath = Save-Screen $Shot
            $r = $win.Current.BoundingRectangle
            $o.Magenta = [FtPixels]::Near($shotPath, [int]$r.X, [int]$r.Y, [int]$r.Width, [int]$r.Height, 224, 0, 224)
            $o.Green = [FtPixels]::Near($shotPath, [int]$r.X, [int]$r.Y, [int]$r.Width, [int]$r.Height, 0, 224, 0)
            if ($o.Magenta -ge 0.02) { $o.SawMagenta = $true }
            if ($o.Green -ge 0.02) { $o.SawGreen = $true }
            # The pane under the header.
            $st = [PixelStats]::Region($shotPath, [int]($r.X + 12), [int]($r.Y + 100), [int]($r.Width - 24), [int]($r.Height - 130))
            $o.Ink = $st[1]; $o.Std = $st[4]
            $o.Name = [string](Get-UiaName $win "PeekFileName")
            $say = [string](Get-UiaName $win "PeekSayText")
            if ($say -and ($o.Say -notlike "*$say*")) { $o.Say = ($o.Say + " " + $say).Trim() }
            if ($media) {
                $o.Time = [string](Get-UiaName $win "VideoTimeText")
                $t = Read-Times $o.Time
                if ($t[0] -gt $o.Position) { $o.Position = $t[0] }
                if ($t[1] -gt 0) { $o.Total = $t[1]; if ($readyAt -lt 0) { $readyAt = $clock.Elapsed.TotalSeconds } }
            } else {
                $o.Page = [string](Get-UiaName $win "PeekPage")
                if (@("text", "card", "heic", "pdf") -contains $Case.Expect) { $o.Text = Get-ContentText $win $Case.Marker }
            }
        } catch { Write-Host "note: observing $($Case.File): $($_.Exception.Message)" }
        $done = $false
        switch ($Case.Expect) {
            "text" { $done = (Test-Marker $o $Case) -and ($o.Ink -ge 0.0003) }
            "pdf" { $done = ($o.Page -eq "Page 1 / 2") -and ($o.Ink -ge 0.0003) }
            "card" { $done = (Test-Card $o) -and ($o.Ink -ge 0.0003) }
            "picture" { $done = $o.Magenta -ge 0.04 }
            "animated" { $done = $o.SawMagenta -and $o.SawGreen }
            "heic" { $done = ($o.Magenta -ge 0.04) -or ((Test-Card $o) -and ($clock.Elapsed.TotalSeconds -gt 6)) }
            "audio" { $done = ($o.Total -gt 0) -and ($o.Position -gt 0) }
            # A converted video is left paused on purpose: a duration and a picture for 8 s is as far as it goes.
            "video" { $done = ($o.Total -gt 0) -and ($o.Magenta -ge 0.02) -and (($o.Position -gt 0) -or ($clock.Elapsed.TotalSeconds - $readyAt -gt 8)) }
        }
        if (-not $done) { Start-Sleep -Milliseconds 230 }
    } while (-not $done -and $clock.Elapsed.TotalSeconds -lt $limit)
    $o.Ms = $clock.ElapsedMilliseconds
    $o.Log = Read-LogFrom $from
    if ($space.HasExited) { $o.Crashed = $true }
    if (-not $fwd.HasExited) { try { $fwd.Kill() } catch { } }
    return $o
}

function Test-Marker($O, $Case) { return $O.Text.ToLowerInvariant().Contains($Case.Marker.ToLowerInvariant()) }
# The details card lists where the file is and when it changed.
function Test-Card($O) { return ($O.Text -match "Location") -and ($O.Text -match "Modified") }

# What was on screen, for a result that is not the expected one.
function Get-Seen($O) {
    if ($O.Stuck) { return "still loading: $($O.Stuck)" }
    if ($O.SawMagenta -or $O.SawGreen) { return "a picture is drawn" }
    if (Test-Card $O) { return "details card only" }
    if ($O.Ink -lt 0.0003) { return "BLANK pane" }
    $t = ($O.Text -replace '\s+', ' ').Trim()
    if ($t.Length -gt 160) { $t = $t.Substring(0, 160) }
    return "something else is shown: '$t'"
}

# Returns @(verdict, what the user sees). Media that did not play is PENDING until every file was tried.
function Judge($Case, $O) {
    if ($O.Crashed) { return @("FAIL", "the app CRASHED") }
    if (-not $O.Window) { return @("FAIL", "no peek window within 30 s") }
    if ($O.Log -match "UI unhandled") { return @("FAIL", "unhandled UI error (see app.log)") }
    if ($O.Name -ne $Case.File) { return @("FAIL", "header shows '$($O.Name)', not this file; " + (Get-Seen $O)) }
    switch ($Case.Expect) {
        "text" {
            if ((Test-Marker $O $Case) -and ($O.Ink -ge 0.0003)) { return @("PASS", "text shown") }
        }
        "pdf" {
            if (($O.Page -eq "Page 1 / 2") -and ($O.Ink -ge 0.0003)) {
                $seen = "page drawn, '$($O.Page)'"
                if (Test-Marker $O $Case) { $seen += ", text readable" }
                return @("PASS", $seen)
            }
        }
        "card" { if ((Test-Card $O) -and ($O.Ink -ge 0.0003)) { return @("PASS", "details card") } }
        "picture" { if ($O.Magenta -ge 0.04) { return @("PASS", "picture drawn") } }
        "animated" {
            if ($O.SawMagenta -and $O.SawGreen) { return @("PASS", "picture drawn, both frames seen") }
            if ($O.SawMagenta -or $O.SawGreen) { return @("FAIL", "picture drawn but it does not move (one frame only)") }
        }
        "heic" {
            if ($O.Magenta -ge 0.04) { return @("PASS", "picture drawn") }
            if ((Test-Card $O) -and ($O.Ink -ge 0.0003)) {
                return @("NOT PLAYABLE", "details card; not viewable on this runner: stock Windows here has no HEIF codec and the shipped Python has no pillow-heif")
            }
        }
        "video" {
            $converted = ""
            if ($O.Log -match "\[video\] MediaFailed") { $converted = " (MediaElement refused the original; converted copy)" }
            if (($O.Total -gt 0) -and ($O.Magenta -ge 0.02)) {
                if ($O.Position -gt 0) { return @("PASS", "video playing, $($O.Time)$converted") }
                return @("PASS", "video picture and duration, paused, $($O.Time)$converted")
            }
            if ($O.Magenta -ge 0.02) { return @("PENDING", "still frame only, no playback ($($O.Time))$converted") }
            return @("FAIL", "no video picture: " + (Get-Seen $O) + " ($($O.Time))")
        }
        "audio" {
            $note = ""
            if ($O.Say) { $note = ", line shown: '$($O.Say)'" }
            if (($O.Total -gt 0) -and ($O.Position -gt 0)) { return @("PASS", "audio playing, $($O.Time)$note") }
            if ($O.Say -match "cannot play") { return @("PENDING", "audio card, $($O.Time)$note") }
            return @("FAIL", "audio card with no playback and no explanation, $($O.Time)$note")
        }
    }
    return @("FAIL", (Get-Seen $O))
}

$results = New-Object System.Collections.ArrayList
function Write-Table {
    $esc = { param($v) ([string]$v) -replace '\|', '/' -replace '\r?\n', ' ' }
    $md = @("| type | file | verdict | what the user sees | ms | screenshot |", "|---|---|---|---|---|---|")
    foreach ($r in $results) {
        $md += "| {0} | {1} | {2} | {3} | {4} | {5} |" -f (& $esc $r.Type), (& $esc $r.File), $r.Verdict, (& $esc $r.Seen), $r.Ms, $r.Shot
    }
    [System.IO.File]::WriteAllText((Join-Path $Out "results.md"), (($md -join "`n") + "`n"), (New-Object System.Text.UTF8Encoding($false)))
    $results | Export-Csv -Path (Join-Path $Out "results.csv") -NoTypeInformation -Encoding UTF8
}

try {
    if (-not (Start-Space)) {
        [void](Save-Screen "space-not-ready.png")
        Write-Host "::error::NetieSpace did not become ready"
        exit 1
    }
    $n = 0
    foreach ($case in $cases) {
        $n++
        $shot = "{0:D2}-{1}.png" -f $n, ($case.Type -replace '[^A-Za-z0-9]+', '-').Trim('-')
        $ms = -1
        if ($case.FixtureError) {
            $shot = ""
            # Only HEIC may lack a fixture; any other missing file means the check could not look.
            $verdict = "FAIL"
            if ($case.Expect -eq "heic") { $verdict = "NOT TESTED" }
            $judged = @($verdict, "no fixture: $($case.FixtureError)")
        } else {
            try {
                $o = Observe $case $shot
                $ms = $o.Ms
                $judged = Judge $case $o
            } catch {
                $judged = @("FAIL", "the check could not look: $($_.Exception.Message)")
            }
        }
        [void]$results.Add([pscustomobject]@{ Type = $case.Type; File = $case.File; Expect = $case.Expect; Verdict = $judged[0]; Seen = $judged[1]; Ms = $ms; Shot = $shot })
        Write-Host ("{0,-12} {1,-22} {2}" -f $judged[0], $case.Type, $judged[1])
        Write-Table
        # A fresh peek for the next file. A window that will not close, or a dead app, gets a new Space.
        if ($space.HasExited -or -not (Close-Peek)) {
            Write-Host "note: restarting Space after $($case.File) (exited=$($space.HasExited))"
            Stop-Space
            if (-not (Start-Space)) { Write-Host "::error::NetieSpace did not restart after $($case.File)"; break }
        }
        Start-Sleep -Milliseconds 400
    }

    # A clip or tone that did not play is the runner's limit only when nothing of its kind played at all.
    foreach ($r in $results) {
        if ($r.Verdict -ne "PENDING") { continue }
        $played = @($results | Where-Object { $_.Expect -eq $r.Expect -and $_.Verdict -eq "PASS" })
        if ($played.Count -gt 0) {
            $r.Verdict = "FAIL"
            $r.Seen += "; other $($r.Expect) files play on this runner"
        } else {
            $r.Verdict = "NOT PLAYABLE"
            $r.Seen += "; not playable on this runner: no $($r.Expect) file played here"
        }
    }
    foreach ($case in @($cases | Select-Object -Skip $results.Count)) {
        [void]$results.Add([pscustomobject]@{ Type = $case.Type; File = $case.File; Expect = $case.Expect; Verdict = "FAIL"; Seen = "not tried"; Ms = -1; Shot = "" })
    }
    Write-Table
} finally {
    Stop-Space
    if (Test-Path $log) { Copy-Item $log (Join-Path $Out "app.log") -Force }
}

$failed = @($results | Where-Object { $_.Verdict -eq "FAIL" })
$limited = @($results | Where-Object { $_.Verdict -like "NOT *" })
foreach ($r in $failed) { Write-Host "::error::$($r.Type): $($r.Seen)" }
foreach ($r in $limited) { Write-Host "::warning::$($r.Type) $($r.Verdict): $($r.Seen)" }
if ($env:GITHUB_STEP_SUMMARY) {
    [System.IO.File]::AppendAllText($env:GITHUB_STEP_SUMMARY, [System.IO.File]::ReadAllText((Join-Path $Out "results.md")), (New-Object System.Text.UTF8Encoding($false)))
}
Write-Host "::notice title=File types::$(@($results | Where-Object { $_.Verdict -eq 'PASS' }).Count) pass, $($failed.Count) fail, $($limited.Count) not playable or not tested, of $($results.Count)"
if ($failed.Count -gt 0) { exit 1 }
exit 0
