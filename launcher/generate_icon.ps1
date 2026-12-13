param(
    [string]$OutputPath = "$PSScriptRoot\WinToolsLauncher\Resources\AppIcon.ico"
)

Add-Type -AssemblyName System.Drawing

$dir = Split-Path -Parent $OutputPath
if ($dir -and -not (Test-Path $dir)) {
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
}

function Add-RoundedRectPath([System.Drawing.Drawing2D.GraphicsPath]$path, [float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $d = $r * 2
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
}

function New-LauncherBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $pad = [float]([Math]::Max(1, $size * 0.06))
    $w = $size - (2 * $pad)
    $radius = [float]($size * 0.22)

    $bgPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    Add-RoundedRectPath $bgPath $pad $pad $w $w $radius

    $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.RectangleF($pad, $pad, $w, $w)),
        [System.Drawing.Color]::FromArgb(255, 30, 41, 59),
        [System.Drawing.Color]::FromArgb(255, 37, 99, 235),
        [System.Drawing.Drawing2D.LinearGradientMode]::ForwardDiagonal
    )
    $g.FillPath($bgBrush, $bgPath)

    # 2x2 Command Center tiles
    $tileMargin = $size * 0.24
    $gap = [float]([Math]::Max(1.5, $size * 0.07))
    $tileSize = ($size - (2 * $tileMargin) - $gap) / 2.0
    $tileRadius = [float]([Math]::Max(1.0, $tileSize * 0.22))

    $colors = @(
        [System.Drawing.Color]::FromArgb(255, 56, 189, 248),  # CleanWin cyan
        [System.Drawing.Color]::FromArgb(255, 167, 139, 250), # SmartNotch violet
        [System.Drawing.Color]::FromArgb(255, 52, 211, 153),  # Wallpaper4x emerald
        [System.Drawing.Color]::FromArgb(255, 248, 250, 252)  # Command hub white
    )

    $x1 = [float]$tileMargin
    $y1 = [float]$tileMargin
    $x2 = [float]($tileMargin + $tileSize + $gap)
    $y2 = [float]($tileMargin + $tileSize + $gap)

    $positions = @(
        [System.Drawing.PointF]::new($x1, $y1),
        [System.Drawing.PointF]::new($x2, $y1),
        [System.Drawing.PointF]::new($x1, $y2),
        [System.Drawing.PointF]::new($x2, $y2)
    )

    for ($i = 0; $i -lt 4; $i++) {
        $tilePath = New-Object System.Drawing.Drawing2D.GraphicsPath
        Add-RoundedRectPath $tilePath $positions[$i].X $positions[$i].Y $tileSize $tileSize $tileRadius
        $tileBrush = New-Object System.Drawing.SolidBrush($colors[$i])
        $g.FillPath($tileBrush, $tilePath)
        $tileBrush.Dispose()
        $tilePath.Dispose()
    }

    $bgBrush.Dispose()
    $bgPath.Dispose()
    $g.Dispose()
    return $bmp
}

$sizes = @(16, 32, 48, 64, 256)
$ms = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($ms)

$bw.Write([uint16]0)
$bw.Write([uint16]1)
$bw.Write([uint16]$sizes.Count)

$imageDataList = @()
foreach ($s in $sizes) {
    $bmp = New-LauncherBitmap $s
    $pngStream = New-Object System.IO.MemoryStream
    $bmp.Save($pngStream, [System.Drawing.Imaging.ImageFormat]::Png)
    $bytes = $pngStream.ToArray()
    $imageDataList += ,$bytes
    $pngStream.Dispose()
    $bmp.Dispose()
}

$offset = 6 + (16 * $sizes.Count)
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $data = $imageDataList[$i]
    $wByte = if ($s -ge 256) { [byte]0 } else { [byte]$s }
    $bw.Write($wByte)
    $bw.Write($wByte)
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]$data.Length)
    $bw.Write([uint32]$offset)
    $offset += $data.Length
}

foreach ($data in $imageDataList) {
    $bw.Write($data)
}

[System.IO.File]::WriteAllBytes($OutputPath, $ms.ToArray())
$bw.Dispose()
$ms.Dispose()
Write-Host "Icono generado en: $OutputPath"
