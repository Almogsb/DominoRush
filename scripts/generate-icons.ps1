# Draws the Domino Rush PWA icon set, the favicon and the social card from code.
# No third-party art: the same palette and shapes as the game (docs/UI_STYLE_GUIDE.md).
#   powershell -ExecutionPolicy Bypass -File scripts\generate-icons.ps1
[CmdletBinding()]
param([string]$Root = '')

$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$Root = (Resolve-Path $Root).Path
Add-Type -AssemblyName System.Drawing

$out = Join-Path $Root 'src\DominoRush.Server\wwwroot\icons'
$null = New-Item -ItemType Directory -Force -Path $out

$skyTop = [System.Drawing.ColorTranslator]::FromHtml('#1f86ea')
$skyMid = [System.Drawing.ColorTranslator]::FromHtml('#56b7ff')
$skyLow = [System.Drawing.ColorTranslator]::FromHtml('#c9efff')
$hill = [System.Drawing.ColorTranslator]::FromHtml('#349111')
$hillLight = [System.Drawing.ColorTranslator]::FromHtml('#5cc626')
$wood = [System.Drawing.ColorTranslator]::FromHtml('#a9672e')
$woodLight = [System.Drawing.ColorTranslator]::FromHtml('#c98b4b')
$woodDark = [System.Drawing.ColorTranslator]::FromHtml('#74411a')
$paper = [System.Drawing.ColorTranslator]::FromHtml('#fff6e3')
$paperEdge = [System.Drawing.ColorTranslator]::FromHtml('#e0b47c')
$ink = [System.Drawing.ColorTranslator]::FromHtml('#3b2412')
$gold = [System.Drawing.ColorTranslator]::FromHtml('#ffcc33')
$goldLight = [System.Drawing.ColorTranslator]::FromHtml('#fff3a8')
$sun = [System.Drawing.ColorTranslator]::FromHtml('#fff6c4')

function New-Graphics([System.Drawing.Bitmap]$Bitmap) {
    $g = [System.Drawing.Graphics]::FromImage($Bitmap)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    return $g
}

function New-RoundedPath([single]$X, [single]$Y, [single]$W, [single]$H, [single]$R) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $R * 2
    $path.AddArc($X, $Y, $d, $d, 180, 90)
    $path.AddArc($X + $W - $d, $Y, $d, $d, 270, 90)
    $path.AddArc($X + $W - $d, $Y + $H - $d, $d, $d, 0, 90)
    $path.AddArc($X, $Y + $H - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function Fill-Rounded([System.Drawing.Graphics]$G, [System.Drawing.Brush]$Brush, [single]$X, [single]$Y, [single]$W, [single]$H, [single]$R) {
    $path = New-RoundedPath $X $Y $W $H $R
    $G.FillPath($Brush, $path)
    $path.Dispose()
}

function Draw-Sparkle([System.Drawing.Graphics]$G, [single]$X, [single]$Y, [single]$Size, [System.Drawing.Color]$Color) {
    $points = [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF($X, ($Y - $Size / 2))),
        (New-Object System.Drawing.PointF(($X + $Size / 6), ($Y - $Size / 6))),
        (New-Object System.Drawing.PointF(($X + $Size / 2), $Y)),
        (New-Object System.Drawing.PointF(($X + $Size / 6), ($Y + $Size / 6))),
        (New-Object System.Drawing.PointF($X, ($Y + $Size / 2))),
        (New-Object System.Drawing.PointF(($X - $Size / 6), ($Y + $Size / 6))),
        (New-Object System.Drawing.PointF(($X - $Size / 2), $Y)),
        (New-Object System.Drawing.PointF(($X - $Size / 6), ($Y - $Size / 6)))
    )
    $brush = New-Object System.Drawing.SolidBrush($Color)
    $G.FillPolygon($brush, $points)
    $brush.Dispose()
}

# The shared art: sky, hills, wood boardwalk, a tilted domino and a sparkle.
function Draw-Scene([System.Drawing.Graphics]$G, [int]$Width, [int]$Height, [single]$ContentScale, [bool]$Maskable, [single]$ContentOffsetX = 0) {
    $rect = New-Object System.Drawing.Rectangle(0, 0, $Width, $Height)
    $sky = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, $skyTop, $skyLow, [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
    $skyBlend = New-Object System.Drawing.Drawing2D.ColorBlend(3)
    $skyBlend.Colors = [System.Drawing.Color[]]@($skyTop, $skyMid, $skyLow)
    $skyBlend.Positions = [single[]]@(0.0, 0.45, 1.0)
    $sky.InterpolationColors = $skyBlend
    $G.FillRectangle($sky, $rect)
    $sky.Dispose()

    $circle = New-Object System.Drawing.SolidBrush($sun)
    $G.FillEllipse($circle, ($Width * 0.72), ($Height * 0.06), ($Width * 0.18), ($Width * 0.18))
    $circle.Dispose()

    $dark = New-Object System.Drawing.SolidBrush($hill)
    $light = New-Object System.Drawing.SolidBrush($hillLight)
    $ground = New-Object System.Drawing.SolidBrush($hill)
    $G.FillRectangle($ground, 0, ($Height * 0.70), $Width, ($Height * 0.30))
    $ground.Dispose()
    $G.FillEllipse($dark, ($Width * -0.35), ($Height * 0.72), ($Width * 0.95), ($Height * 0.55))
    $G.FillEllipse($light, ($Width * 0.42), ($Height * 0.76), ($Width * 0.98), ($Height * 0.5))
    $dark.Dispose()
    $light.Dispose()

    # Boardwalk
    $plank = New-Object System.Drawing.SolidBrush($wood)
    Fill-Rounded $G $plank ($Width * -0.05) ($Height * 0.80) ($Width * 1.10) ($Height * 0.14) ($Height * 0.03)
    $plank.Dispose()
    $plankTop = New-Object System.Drawing.SolidBrush($woodLight)
    Fill-Rounded $G $plankTop ($Width * -0.05) ($Height * 0.80) ($Width * 1.10) ($Height * 0.055) ($Height * 0.02)
    $plankTop.Dispose()

    $state = $G.Save()
    $G.TranslateTransform((($Width / 2) + $ContentOffsetX), ($Height * 0.47))
    $G.ScaleTransform($ContentScale, $ContentScale)
    $G.RotateTransform(-9)
    $tileW = $Width * 0.27
    $tileH = $Height * 0.43
    $halfW = $tileW / 2
    $halfH = $tileH / 2

    $shadow = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(70, $woodDark))
    Fill-Rounded $G $shadow (-$halfW + ($Width * 0.012)) (-$halfH + ($Width * 0.02)) $tileW $tileH ($tileW * 0.16)
    $shadow.Dispose()

    $tile = New-Object System.Drawing.SolidBrush($paper)
    Fill-Rounded $G $tile (-$halfW) (-$halfH) $tileW $tileH ($tileW * 0.16)
    $tile.Dispose()
    $edge = New-Object System.Drawing.Pen($paperEdge, ($Width * 0.012))
    $edgePath = New-RoundedPath (-$halfW) (-$halfH) $tileW $tileH ($tileW * 0.16)
    $G.DrawPath($edge, $edgePath)
    $edgePath.Dispose()
    $edge.Dispose()

    $line = New-Object System.Drawing.Pen($woodDark, ($Width * 0.008))
    $G.DrawLine($line, (-$halfW * 0.86), 0, ($halfW * 0.86), 0)
    $line.Dispose()

    $pip = New-Object System.Drawing.SolidBrush($ink)
    $r = [single]($tileW * 0.062)
    foreach ($p in @(@(-0.62, -0.62), @(0.62, -0.62), @(-0.62, -0.24), @(0.62, -0.24), @(-0.36, 0.30), @(0.0, 0.52), @(0.36, 0.74))) {
        $cx = [single]($p[0] * $halfW)
        $cy = [single]($p[1] * $halfH)
        $G.FillEllipse($pip, ($cx - $r), ($cy - $r), ($r * 2), ($r * 2))
    }
    $pip.Dispose()

    Draw-Sparkle $G ([single]($halfW * 1.62)) ([single](-$halfH * 1.12)) ([single]($tileW * 0.34)) $goldLight
    $G.Restore($state)
}

function Save-Scaled([System.Drawing.Bitmap]$Source, [int]$Width, [int]$Height, [string]$Path) {
    $bitmap = New-Object System.Drawing.Bitmap($Width, $Height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = New-Graphics $bitmap
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.DrawImage($Source, 0, 0, $Width, $Height)
    $g.Dispose()
    $bitmap.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
}

# Base art at 1024 px.
$base = New-Object System.Drawing.Bitmap(1024, 1024, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$gb = New-Graphics $base
$gb.Clear($skyTop)
Draw-Scene $gb 1024 1024 1.0 $false
$gb.Dispose()

# Maskable art: the same scene with the content inside the 80 % safe circle.
$mask = New-Object System.Drawing.Bitmap(1024, 1024, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$gm = New-Graphics $mask
$gm.Clear($skyTop)
Draw-Scene $gm 1024 1024 0.78 $true
$gm.Dispose()

Save-Scaled $base 192 192 (Join-Path $out 'icon-192.png')
Save-Scaled $base 512 512 (Join-Path $out 'icon-512.png')
Save-Scaled $mask 512 512 (Join-Path $out 'icon-maskable-512.png')
Save-Scaled $base 180 180 (Join-Path $out 'apple-touch-icon-180.png')

# Favicon: 16, 32 and 48 px PNG frames inside one ICO container.
$frames = @()
foreach ($size in 16, 32, 48) {
    $path = Join-Path $out ("favicon-$size.png")
    Save-Scaled $base $size $size $path
    $frames += [pscustomobject]@{ Size = $size; Bytes = [System.IO.File]::ReadAllBytes($path) }
    Remove-Item -LiteralPath $path
}
$ico = New-Object System.IO.MemoryStream
$writer = New-Object System.IO.BinaryWriter($ico)
$writer.Write([uint16]0)
$writer.Write([uint16]1)
$writer.Write([uint16]$frames.Count)
$offset = 6 + (16 * $frames.Count)
foreach ($frame in $frames) {
    $writer.Write([byte]$(if ($frame.Size -ge 256) { 0 } else { $frame.Size }))
    $writer.Write([byte]$(if ($frame.Size -ge 256) { 0 } else { $frame.Size }))
    $writer.Write([byte]0)
    $writer.Write([byte]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]32)
    $writer.Write([uint32]$frame.Bytes.Length)
    $writer.Write([uint32]$offset)
    $offset += $frame.Bytes.Length
}
foreach ($frame in $frames) { $writer.Write($frame.Bytes) }
$writer.Flush()
[System.IO.File]::WriteAllBytes((Join-Path $out 'favicon.ico'), $ico.ToArray())
$writer.Dispose()
$ico.Dispose()

# Social card: 1200 x 630, the same scene with the wordmark.
$card = New-Object System.Drawing.Bitmap(1200, 630, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$gc = New-Graphics $card
$gc.Clear($skyTop)
Draw-Scene $gc 1200 630 0.62 $false -250

$title = New-Object System.Drawing.Font('Segoe UI Black', 76, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
$tagline = New-Object System.Drawing.Font('Segoe UI', 30, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
$titleRect = New-Object System.Drawing.RectangleF(590, 170, 560, 240)
$taglineRect = New-Object System.Drawing.RectangleF(596, 400, 550, 70)
$format = New-Object System.Drawing.StringFormat
$format.Alignment = [System.Drawing.StringAlignment]::Center
$format.LineAlignment = [System.Drawing.StringAlignment]::Center
$outline = New-Object System.Drawing.SolidBrush($woodDark)
$fill = New-Object System.Drawing.SolidBrush($paper)
foreach ($dx in -6..6) {
    foreach ($dy in -6..6) {
        if ([math]::Abs($dx) -le 2 -and [math]::Abs($dy) -le 2) { continue }
        $r = New-Object System.Drawing.RectangleF(($titleRect.X + $dx), ($titleRect.Y + $dy), $titleRect.Width, $titleRect.Height)
        $gc.DrawString("DOMINO`nRUSH", $title, $outline, $r, $format)
    }
}
$gc.DrawString("DOMINO`nRUSH", $title, $fill, $titleRect, $format)
$tagBrush = New-Object System.Drawing.SolidBrush($goldLight)
$gc.DrawString('STACK. TOPPLE. RUSH.', $tagline, $tagBrush, $taglineRect, $format)
$tagBrush.Dispose()
$outline.Dispose()
$fill.Dispose()
$format.Dispose()
$tagline.Dispose()
$title.Dispose()
$gc.Dispose()
$card.Save((Join-Path $out 'og-image.png'), [System.Drawing.Imaging.ImageFormat]::Png)
$card.Dispose()

$base.Dispose()
$mask.Dispose()

Write-Host "Icons written to $out"
Get-ChildItem -Path $out -File | ForEach-Object { Write-Host ("  {0} {1} bytes" -f $_.Name, $_.Length) }
