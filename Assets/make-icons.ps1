# Draws the Leftovers logo (logo.svg's design) into PNGs and a multi-size Leftovers.ico, with WPF: no browser needed.
# Run from Windows PowerShell:  powershell -ExecutionPolicy Bypass -File Assets\make-icons.ps1
param([string]$OutDir = $PSScriptRoot)

Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase

function Brush([string]$hex) {
    $b = New-Object System.Windows.Media.SolidColorBrush ([System.Windows.Media.ColorConverter]::ConvertFromString($hex))
    $b.Freeze(); return $b
}
$tile = Brush '#1d2226'; $green = Brush '#00b894'; $amber = Brush '#f2a600'; $blue = Brush '#257de0'; $pink = Brush '#ee7fac'

function Save-Png($visual, [int]$size) {
    $bitmap = New-Object System.Windows.Media.Imaging.RenderTargetBitmap $size, $size, 96, 96, ([System.Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = New-Object System.IO.MemoryStream
    $encoder.Save($stream)
    return ,$stream.ToArray()
}

function Rect($x, $y, $w, $h) { New-Object System.Windows.Rect $x, $y, $w, $h }

# The full design, on a 256 x 256 grid scaled to the size.
function New-Logo([int]$size) {
    $visual = New-Object System.Windows.Media.DrawingVisual
    $dc = $visual.RenderOpen()
    $dc.PushTransform((New-Object System.Windows.Media.ScaleTransform ($size / 256.0), ($size / 256.0)))
    $dc.DrawRoundedRectangle($tile, $null, (Rect 8 8 240 240), 56, 56)

    # The folder, with a bite of three circles out of its top right corner.
    $folder = [System.Windows.Media.Geometry]::Parse('M44 66a13 13 0 0 1 13-13h42l17 17h69a13 13 0 0 1 13 13v84a13 13 0 0 1-13 13H57a13 13 0 0 1-13-13Z')
    $bite = New-Object System.Windows.Media.GeometryGroup
    foreach ($c in @(@(196, 74, 22), @(212, 102, 20), @(175, 60, 16))) {
        $bite.Children.Add((New-Object System.Windows.Media.EllipseGeometry (New-Object System.Windows.Point $c[0], $c[1]), $c[2], $c[2]))
    }
    $bitten = New-Object System.Windows.Media.CombinedGeometry ([System.Windows.Media.GeometryCombineMode]::Exclude), $folder, $bite
    $dc.DrawGeometry($green, $null, $bitten)

    # Two crumbs falling from the bite.
    $dc.PushTransform((New-Object System.Windows.Media.RotateTransform 18, 213, 50))
    $dc.DrawRoundedRectangle($green, $null, (Rect 205 42 17 17), 5, 5)
    $dc.Pop()
    $dc.PushOpacity(0.8)
    $dc.PushTransform((New-Object System.Windows.Media.RotateTransform -14, 227, 86))
    $dc.DrawRoundedRectangle($green, $null, (Rect 221 80 12 12), 4, 4)
    $dc.Pop(); $dc.Pop()

    # The summary bar: one segment per group, in the app's colours.
    $dc.DrawRoundedRectangle($green, $null, (Rect 44 196 70 18), 6, 6)
    $dc.DrawRoundedRectangle($amber, $null, (Rect 120 196 34 18), 6, 6)
    $dc.DrawRoundedRectangle($blue, $null, (Rect 160 196 24 18), 6, 6)
    $dc.DrawRoundedRectangle($pink, $null, (Rect 190 196 8 18), 4, 4)

    $dc.Pop(); $dc.Close()
    return Save-Png $visual $size
}

# At 16 px the scaled design blurs, so the smallest size is placed by hand on whole pixels: the folder with a
# two-pixel bite, one crumb, and the bar as a 2-px stripe of four colours.
function New-Logo16 {
    $visual = New-Object System.Windows.Media.DrawingVisual
    $dc = $visual.RenderOpen()
    $dc.DrawRoundedRectangle($tile, $null, (Rect 0 0 16 16), 3.5, 3.5)
    $dc.DrawRectangle($green, $null, (Rect 2 3 4 1))     # tab
    $dc.DrawRectangle($green, $null, (Rect 2 4 8 6))     # folder, left of the bite
    $dc.DrawRectangle($green, $null, (Rect 10 6 2 4))    # folder, below the bite
    $dc.DrawRectangle($green, $null, (Rect 13 3 1 1))    # crumb
    $dc.DrawRectangle($green, $null, (Rect 2 12 5 2))
    $dc.DrawRectangle($amber, $null, (Rect 8 12 2 2))
    $dc.DrawRectangle($blue, $null, (Rect 11 12 1 2))
    $dc.DrawRectangle($pink, $null, (Rect 13 12 1 2))
    $dc.Close()
    return Save-Png $visual 16
}

# Icon sizes Windows uses for the title bar, taskbar, Explorer and Start (incl. high-DPI variants).
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = @{}
foreach ($s in $sizes) { $images[$s] = if ($s -eq 16) { New-Logo16 } else { New-Logo $s } }

[IO.File]::WriteAllBytes((Join-Path $OutDir 'logo-256.png'), $images[256])
[IO.File]::WriteAllBytes((Join-Path $OutDir 'logo-64.png'), $images[64])

# ICO container with PNG-compressed images (Windows Vista and later).
$ico = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $ico
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
foreach ($s in $sizes) {
    $dim = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$images[$s].Length); $w.Write([uint32]$offset)
    $offset += $images[$s].Length
}
foreach ($s in $sizes) { $w.Write($images[$s]) }
$w.Flush()
[IO.File]::WriteAllBytes((Join-Path $OutDir 'Leftovers.ico'), $ico.ToArray())

"Wrote Leftovers.ico ($($sizes -join ', ') px), logo-256.png and logo-64.png to $OutDir"
