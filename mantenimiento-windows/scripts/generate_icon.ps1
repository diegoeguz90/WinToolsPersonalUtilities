param(
    [string]$OutputPath = "src\CleanWin.App\Resources\AppIcon.ico"
)

Add-Type -AssemblyName System.Drawing

$dir = Split-Path -Parent $OutputPath
if ($dir -and -not (Test-Path $dir)) {
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
}

function New-CleanWinBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $pad = [int]([Math]::Max(1, $size * 0.06))
    $w = $size - (2 * $pad)
    $rect = New-Object System.Drawing.Rectangle($pad, $pad, $w, $w)
    $radius = [int]($size * 0.22)

    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $radius * 2
    $path.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
    $path.AddArc($rect.Right - $d, $rect.Y, $d, $d, 270, 90)
    $path.AddArc($rect.Right - $d, $rect.Bottom - $d, $d, $d, 0, 90)
    $path.AddArc($rect.X, $rect.Bottom - $d, $d, $d, 90, 90)
    $path.CloseFigure()

    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $rect,
        [System.Drawing.Color]::FromArgb(255, 0, 120, 212),
        [System.Drawing.Color]::FromArgb(255, 0, 183, 195),
        [System.Drawing.Drawing2D.LinearGradientMode]::ForwardDiagonal
    )
    $g.FillPath($brush, $path)

    # Subtle inner shield/sparkle motif
    $penWidth = [float]([Math]::Max(1.5, $size * 0.065))
    $whitePen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, $penWidth)
    $whitePen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $whitePen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round

    $cx = $size * 0.5
    $cy = $size * 0.5
    $r = $size * 0.24
    # Draw clean checkmark / broom stroke
    $p1 = New-Object System.Drawing.PointF(($cx - $r * 0.85), ($cy + $r * 0.05))
    $p2 = New-Object System.Drawing.PointF(($cx - $r * 0.15), ($cy + $r * 0.72))
    $p3 = New-Object System.Drawing.PointF(($cx + $r * 0.95), ($cy - $r * 0.65))
    $g.DrawLines($whitePen, [System.Drawing.PointF[]]@($p1, $p2, $p3))

    $whitePen.Dispose()
    $brush.Dispose()
    $path.Dispose()
    $g.Dispose()
    return $bmp
}

$sizes = @(16, 32, 48, 64, 256)
$ms = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($ms)

# ICO header
$bw.Write([uint16]0)
$bw.Write([uint16]1)
$bw.Write([uint16]$sizes.Count)

$imageDataList = @()
foreach ($s in $sizes) {
    $bmp = New-CleanWinBitmap $s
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

$bw.Flush()
[System.IO.File]::WriteAllBytes($OutputPath, $ms.ToArray())
$bw.Dispose()
$ms.Dispose()
Write-Host "Generated $OutputPath"
