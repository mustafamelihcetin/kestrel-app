# Draws the app icon (a hovering kestrel seen from below, amber wings, on a slate squircle)
# into a multi-size .ico and a 256 px PNG. Each size is drawn at 4x and downsampled.
# Run once; the output is committed.
param([string]$Out = "$PSScriptRoot\..\src\Kestrel\Assets\kestrel.ico")

Add-Type -AssemblyName System.Drawing

function P([double]$x, [double]$y, [double]$s) { New-Object System.Drawing.PointF ([single]($x * $s)), ([single]($y * $s)) }

function Draw-Bird($g, [double]$s, [bool]$tiny) {
    $amber = [System.Drawing.Color]::FromArgb(255, 242, 169, 59)
    $deep = [System.Drawing.Color]::FromArgb(255, 214, 120, 28)
    $rect = New-Object System.Drawing.RectangleF 0, 0, $s, $s
    $wingBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, $amber, $deep, 90

    # Wings: long, pointed, swept slightly forward (falcon silhouette). Coordinates in 0..1.
    foreach ($side in -1, 1) {
        $c = 0.5
        $w = New-Object System.Drawing.Drawing2D.GraphicsPath
        $pts = @(
            (P ($c + $side * 0.04) 0.40 $s),
            (P ($c + $side * 0.22) 0.33 $s),
            (P ($c + $side * 0.36) 0.30 $s),
            (P ($c + $side * 0.44) 0.34 $s),
            (P ($c + $side * 0.33) 0.42 $s),
            (P ($c + $side * 0.20) 0.50 $s),
            (P ($c + $side * 0.05) 0.54 $s))
        $w.AddClosedCurve($pts, 0.25)
        $g.FillPath($wingBrush, $w)
    }
    # Tail: a fan below the body
    $t = New-Object System.Drawing.Drawing2D.GraphicsPath
    $t.AddPolygon(@((P 0.465 0.58 $s), (P 0.535 0.58 $s), (P 0.585 0.78 $s), (P 0.415 0.78 $s)))
    $g.FillPath($wingBrush, $t)
    # Body
    $bodyBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 250, 226, 186))
    $g.FillEllipse($bodyBrush, [single](0.455 * $s), [single](0.33 * $s), [single](0.09 * $s), [single](0.30 * $s))
    $g.FillEllipse($bodyBrush, [single](0.448 * $s), [single](0.245 * $s), [single](0.104 * $s), [single](0.104 * $s))
    if (-not $tiny) {
        # Wing bars (the dark trailing edge of a kestrel)
        $bar = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(150, 90, 45, 10)), ([single]($s * 0.012))
        $bar.StartCap = 'Round'; $bar.EndCap = 'Round'
        $g.DrawLine($bar, (P 0.36 0.32 $s), (P 0.25 0.43 $s)); $g.DrawLine($bar, (P 0.64 0.32 $s), (P 0.75 0.43 $s))
        $g.DrawLine($bar, (P 0.43 0.745 $s), (P 0.57 0.745 $s))
    }
    # The eye: a bright watch dot at the head
    $eye = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 32, 40, 56))
    $d = if ($tiny) { 0.05 } else { 0.034 }
    $g.FillEllipse($eye, [single]((0.5 - $d / 2) * $s), [single](0.275 * $s), [single]($d * $s), [single]($d * $s))
}

function New-Frame([int]$size) {
    $s = $size * 4
    $big = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($big)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)

    $m = [single]($s * 0.01); $w = [single]($s - 2 * $m); $d = [single]($s * 0.45)
    $sq = New-Object System.Drawing.Drawing2D.GraphicsPath
    $sq.AddArc($m, $m, $d, $d, 180, 90); $sq.AddArc($m + $w - $d, $m, $d, $d, 270, 90)
    $sq.AddArc($m + $w - $d, $m + $w - $d, $d, $d, 0, 90); $sq.AddArc($m, $m + $w - $d, $d, $d, 90, 90)
    $sq.CloseFigure()
    $rect = New-Object System.Drawing.RectangleF 0, 0, $s, $s
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, ([System.Drawing.Color]::FromArgb(255, 44, 54, 74)), ([System.Drawing.Color]::FromArgb(255, 16, 20, 30)), 90
    $g.FillPath($bg, $sq)
    $g.TranslateTransform([single]($s / 2), [single]($s / 2)); $g.ScaleTransform(1.12, 1.12); $g.TranslateTransform([single](-$s / 2), [single](-$s / 2))
    # Faint sky ring behind the bird
    $ring = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(40, 242, 169, 59)), ([single]($s * 0.02))
    $g.DrawEllipse($ring, [single]($s * 0.14), [single]($s * 0.14), [single]($s * 0.72), [single]($s * 0.72))

    Draw-Bird $g $s ($size -le 24)
    $g.Dispose()

    $small = New-Object System.Drawing.Bitmap $size, $size
    $g2 = [System.Drawing.Graphics]::FromImage($small)
    $g2.InterpolationMode = 'HighQualityBicubic'
    $g2.DrawImage($big, 0, 0, $size, $size)
    $g2.Dispose(); $big.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $small.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $small.Dispose()
    , $ms.ToArray()
}

$sizes = 16, 24, 32, 48, 64, 128, 256
$frames = $sizes | ForEach-Object { , (New-Frame $_) }
New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null
$fs = [System.IO.File]::Create($Out); $bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]; $b = if ($sz -ge 256) { 0 } else { $sz }
    $bw.Write([byte]$b); $bw.Write([byte]$b); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$frames[$i].Length); $bw.Write([uint32]$offset)
    $offset += $frames[$i].Length
}
foreach ($f in $frames) { $bw.Write($f) }
$bw.Close()
[System.IO.File]::WriteAllBytes((Join-Path (Split-Path $Out) 'kestrel.png'), $frames[-1])
"wrote $Out"
