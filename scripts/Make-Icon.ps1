<#
.SYNOPSIS
    Draws the tool's icon, a blue diamond with a white R, into src\XProtectCameraAudit\app.ico.

.DESCRIPTION
    The .ico is checked in; run this only to change how it looks. Each size is drawn
    on its own rather than scaled down, so the small ones stay sharp.
#>
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$target = Join-Path (Split-Path -Parent $PSScriptRoot) "src\XProtectCameraAudit\app.ico"
$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$images = @()

foreach ($size in $sizes)
{
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    # The diamond: a square on its corner, filling the canvas but for a hair of margin.
    $m = [single]($size * 0.02)
    $mid = [single]($size / 2)
    $far = [single]($size - $m)
    $points = [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF $mid, $m),
        (New-Object System.Drawing.PointF $far, $mid),
        (New-Object System.Drawing.PointF $mid, $far),
        (New-Object System.Drawing.PointF $m, $mid))
    $rect = New-Object System.Drawing.RectangleF 0, 0, $size, $size
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect,
        ([System.Drawing.Color]::FromArgb(255, 38, 150, 226)), ([System.Drawing.Color]::FromArgb(255, 14, 96, 178)), 90
    $g.FillPolygon($brush, $points)

    # The R, drawn as an outline path so it can be centred on its own ink, not its line box.
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $family = New-Object System.Drawing.FontFamily "Segoe UI"
    $path.AddString("R", $family, [int][System.Drawing.FontStyle]::Bold, [single]($size * 0.56),
        (New-Object System.Drawing.PointF 0, 0), [System.Drawing.StringFormat]::GenericTypographic)
    $ink = $path.GetBounds()
    $shift = New-Object System.Drawing.Drawing2D.Matrix
    $shift.Translate([single]($mid - $ink.X - $ink.Width / 2 + $size * 0.015), [single]($mid - $ink.Y - $ink.Height / 2))
    $path.Transform($shift)
    $g.FillPath([System.Drawing.Brushes]::White, $path)

    $stream = New-Object System.IO.MemoryStream
    if ($size -ge 256)
    {
        $bmp.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    else
    {
        # The classic form (a bitmap header, the pixels bottom row first, an empty mask):
        # older readers, System.Drawing among them, do not take PNG at the small sizes.
        $bw = New-Object System.IO.BinaryWriter $stream
        $bw.Write([uint32]40); $bw.Write([int32]$size); $bw.Write([int32]($size * 2))
        $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]0)
        $bw.Write([uint32]0); $bw.Write([int32]0); $bw.Write([int32]0); $bw.Write([uint32]0); $bw.Write([uint32]0)
        $area = New-Object System.Drawing.Rectangle 0, 0, $size, $size
        $data = $bmp.LockBits($area, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $row = New-Object byte[] ($size * 4)
        for ($y = $size - 1; $y -ge 0; $y--)
        {
            [System.Runtime.InteropServices.Marshal]::Copy([IntPtr]($data.Scan0.ToInt64() + $y * $data.Stride), $row, 0, $row.Length)
            $bw.Write($row)
        }
        $bmp.UnlockBits($data)
        $maskRow = New-Object byte[] ([int]([math]::Ceiling($size / 32.0)) * 4)
        for ($y = 0; $y -lt $size; $y++) { $bw.Write($maskRow) }
    }
    $images += , $stream.ToArray()
    $g.Dispose(); $bmp.Dispose()
}

# .ico: a 6-byte header, a 16-byte entry per image, then the images (PNG for 256, bitmaps below it).
$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $out
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++)
{
    $dimension = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $w.Write([byte]$dimension); $w.Write([byte]$dimension); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$images[$i].Length); $w.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($image in $images) { $w.Write($image) }
[System.IO.File]::WriteAllBytes($target, $out.ToArray())
"{0}: {1} sizes, {2:N0} bytes" -f $target, $sizes.Count, $out.Length
