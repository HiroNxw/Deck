# Builds Deck.exe from the C# sources in .\src with the compiler that ships with Windows.
# No SDK, no packages. Usage:  powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = 'Stop'
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
Add-Type -AssemblyName System.Drawing

# The exe can't be replaced while it runs. A Deck running from another folder doesn't matter.
$target = Join-Path $dir 'Deck.exe'
if (Get-Process Deck -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $target }) { "Deck is running. Exit it from its tray icon first, then build again."; exit 1 }

# ---------- app icon: dark rounded tile with two stacked cards ----------
function New-RoundPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $d = 2 * $r
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc($x, $y, $d, $d, [float]180, [float]90)
    $path.AddArc([float]($x + $w - $d), $y, $d, $d, [float]270, [float]90)
    $path.AddArc([float]($x + $w - $d), [float]($y + $h - $d), $d, $d, [float]0, [float]90)
    $path.AddArc($x, [float]($y + $h - $d), $d, $d, [float]90, [float]90)
    $path.CloseFigure()
    return , $path
}

function New-AppBitmap([int]$n) {
    $bmp = New-Object System.Drawing.Bitmap $n, $n, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    [float]$s = $n / 256.0
    $tile = New-RoundPath (8 * $s) (8 * $s) (240 * $s) (240 * $s) (56 * $s)
    $rect = New-Object System.Drawing.RectangleF ([float]0), ([float]0), ([float]$n), ([float]$n)
    $c1 = [System.Drawing.ColorTranslator]::FromHtml('#3f3f46')
    $c2 = [System.Drawing.ColorTranslator]::FromHtml('#09090b')
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, $c1, $c2, ([float]90)
    $g.FillPath($brush, $tile)
    $back = New-RoundPath (98 * $s) (58 * $s) (104 * $s) (104 * $s) (24 * $s)
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(110, 255, 255, 255))), $back)
    $front = New-RoundPath (54 * $s) (94 * $s) (104 * $s) (104 * $s) (24 * $s)
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml('#fafafa'))), $front)
    $g.Dispose()
    return $bmp
}

function Get-DibBytes($bmp) {
    $n = $bmp.Width
    $rect = New-Object System.Drawing.Rectangle 0, 0, $n, $n
    $data = $bmp.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $raw = New-Object byte[] ($n * $n * 4)
    [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $raw, 0, $raw.Length)
    $bmp.UnlockBits($data)
    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter $ms
    $bw.Write([int]40); $bw.Write([int]$n); $bw.Write([int]($n * 2)); $bw.Write([int16]1); $bw.Write([int16]32)
    $bw.Write([int]0); $bw.Write([int]($n * $n * 4)); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0)
    for ($y = $n - 1; $y -ge 0; $y--) { $bw.Write($raw, $y * $n * 4, $n * 4) }
    $maskRow = [int]([math]::Ceiling($n / 32.0) * 4)
    $mask = New-Object byte[] ($maskRow * $n)
    $bw.Write($mask, 0, $mask.Length)
    $bw.Flush()
    return , $ms.ToArray()
}

$ico = Join-Path $dir 'Deck.ico'
$images = @()
foreach ($n in 16, 24, 32, 48, 64) { $images += , @($n, (Get-DibBytes (New-AppBitmap $n))) }
$pngStream = New-Object System.IO.MemoryStream
(New-AppBitmap 256).Save($pngStream, [System.Drawing.Imaging.ImageFormat]::Png)
$images += , @(256, $pngStream.ToArray())

$fs = [System.IO.File]::Create($ico)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($img in $images) {
    $size = [int]$img[0]; $bytes = [byte[]]$img[1]
    $b = if ($size -ge 256) { 0 } else { $size }
    $bw.Write([byte]$b); $bw.Write([byte]$b); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$bytes.Length); $bw.Write([uint32]$offset)
    $offset += $bytes.Length
}
foreach ($img in $images) { $bytes = [byte[]]$img[1]; $bw.Write($bytes, 0, $bytes.Length) }
$bw.Close()
"Icon written: $ico"

# ---------- compile ----------
# Everything referenced is part of Windows' own .NET Framework. UI Automation (used to fill in the
# Riot sign-in form) lives in its WPF folder. The fonts are built into the exe, so Deck.exe is the
# whole program: one file that also installs itself.
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
$out = Join-Path $dir 'Deck.exe'
$ErrorActionPreference = 'Continue'
$fonts = Join-Path $dir 'assets\fonts'
& $csc /nologo /target:winexe /optimize+ /codepage:65001 /warn:4 "/win32icon:$ico" "/out:$out" `
    "/resource:$fonts\Geist-Regular.ttf,Deck.Fonts.Geist-Regular.ttf" `
    "/resource:$fonts\Geist-Medium.ttf,Deck.Fonts.Geist-Medium.ttf" `
    "/resource:$fonts\Geist-SemiBold.ttf,Deck.Fonts.Geist-SemiBold.ttf" `
    /r:System.Windows.Forms.DataVisualization.dll /r:System.Management.dll /r:System.Security.dll `
    "/r:$fw\WPF\UIAutomationClient.dll" "/r:$fw\WPF\UIAutomationTypes.dll" "/r:$fw\WPF\WindowsBase.dll" `
    "/recurse:$dir\src\*.cs" 2>&1
$code = $LASTEXITCODE
"csc exit code: $code"
exit $code
