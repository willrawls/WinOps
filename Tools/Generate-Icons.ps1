# Generate the sunny-window vector/raster icon assets at the sizes required by tray, dialogs and Explorer.
param([string]$ProjectRoot = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing.Common
$assets = Join-Path $ProjectRoot 'src\WinOps\Assets'
New-Item -ItemType Directory -Path $assets -Force | Out-Null

function Rounded-Rectangle([float]$X, [float]$Y, [float]$Width, [float]$Height, [float]$Radius) {
    $path = [Drawing.Drawing2D.GraphicsPath]::new()
    [float]$diameter = $Radius * 2
    $path.AddArc($X, $Y, $diameter, $diameter, 180, 90)
    $path.AddArc(($X + $Width - $diameter), $Y, $diameter, $diameter, 270, 90)
    $path.AddArc(($X + $Width - $diameter), ($Y + $Height - $diameter), $diameter, $diameter, 0, 90)
    $path.AddArc($X, ($Y + $Height - $diameter), $diameter, $diameter, 90, 90)
    $path.CloseFigure()
    return $path
}

function Draw-Icon([int]$Size, [string]$State) {
    $bitmap = [Drawing.Bitmap]::new($Size, $Size, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $blue = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(30, 116, 214))
    $glass = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(216, 245, 255))
    $gold = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(255, 219, 77))
    $outline = [Drawing.Pen]::new([Drawing.Color]::FromArgb(229, 160, 29), [single]0.9)
    $smile = [Drawing.Pen]::new([Drawing.Color]::FromArgb(111, 73, 27), [single]1.0)
    $rays = [Drawing.Pen]::new([Drawing.Color]::FromArgb(255, 191, 48), [single]1.4)
    $window = Rounded-Rectangle 2 7 27 23 3
    try {
        $graphics.Clear([Drawing.Color]::Transparent)
        $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.ScaleTransform([single]($Size / 32.0), [single]($Size / 32.0))
        $graphics.FillPath($blue, $window)
        $graphics.FillEllipse([Drawing.Brushes]::White, 5, 9, 2, 2)
        $graphics.FillEllipse([Drawing.Brushes]::White, 9, 9, 2, 2)
        $graphics.FillRectangle($glass, 5, 15, 9, 11)
        $graphics.FillRectangle($glass, 17, 15, 9, 11)
        $graphics.DrawLine($rays, [single]13, [single]8, [single]15, [single]8)
        $graphics.DrawLine($rays, [single]23, [single]16, [single]23, [single]18)
        $graphics.DrawLine($rays, [single]30, [single]8, [single]32, [single]8)
        $graphics.DrawLine($rays, [single]16, [single]1, [single]17.5, [single]2.5)
        $graphics.FillEllipse($gold, 16, 1, 14, 14)
        $graphics.DrawEllipse($outline, 16, 1, 14, 14)
        $graphics.FillEllipse([Drawing.Brushes]::SaddleBrown, [single]19.5, [single]5, [single]1.5, [single]1.8)
        $graphics.FillEllipse([Drawing.Brushes]::SaddleBrown, [single]25, [single]5, [single]1.5, [single]1.8)
        $graphics.DrawArc($smile, [Drawing.RectangleF]::new(20, 7, 6, 4), [single]10, [single]160)
        if ($State -ne 'Enabled') {
            $badge = if ($State -eq 'Stopped') { [Drawing.Brushes]::MidnightBlue } else { [Drawing.Brushes]::Crimson }
            $graphics.FillEllipse([Drawing.Brushes]::White, 17, 17, 15, 15)
            $graphics.FillEllipse($badge, 18, 18, 13, 13)
            if ($State -eq 'Stopped') {
                $graphics.FillRectangle([Drawing.Brushes]::White, 21, 21, 2, 7)
                $graphics.FillRectangle([Drawing.Brushes]::White, 26, 21, 2, 7)
            } else {
                $graphics.FillRectangle([Drawing.Brushes]::White, 24, 20, 2, 6)
                $graphics.FillEllipse([Drawing.Brushes]::White, 24, 27, 2, 2)
            }
        }
    } finally {
        $graphics.Dispose(); $blue.Dispose(); $glass.Dispose(); $gold.Dispose()
        $outline.Dispose(); $smile.Dispose(); $rays.Dispose(); $window.Dispose()
    }
    return $bitmap
}

foreach ($state in @('Enabled', 'Stopped', 'Warning')) {
    $frames = @()
    foreach ($size in @(16, 20, 24, 32, 40, 48, 64, 128, 256)) {
        $bitmap = Draw-Icon $size $state
        $memory = [IO.MemoryStream]::new()
        try {
            $bitmap.Save($memory, [Drawing.Imaging.ImageFormat]::Png)
            $frames += [pscustomobject]@{ Size = $size; Bytes = $memory.ToArray() }
            if ($size -eq 256 -and $state -eq 'Enabled') { $bitmap.Save((Join-Path $assets 'WinOps.png'), [Drawing.Imaging.ImageFormat]::Png) }
        } finally { $memory.Dispose(); $bitmap.Dispose() }
    }
    $name = if ($state -eq 'Enabled') { 'WinOps.ico' } else { "WinOps$state.ico" }
    $stream = [IO.File]::Create((Join-Path $assets $name))
    $writer = [IO.BinaryWriter]::new($stream)
    try {
        $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$frames.Count)
        [uint32]$offset = 6 + 16 * $frames.Count
        foreach ($frame in $frames) {
            [byte]$dimension = if ($frame.Size -eq 256) { 0 } else { $frame.Size }
            $writer.Write($dimension); $writer.Write($dimension); $writer.Write([byte]0); $writer.Write([byte]0)
            $writer.Write([uint16]1); $writer.Write([uint16]32); $writer.Write([uint32]$frame.Bytes.Length); $writer.Write($offset)
            $offset += $frame.Bytes.Length
        }
        foreach ($frame in $frames) { $writer.Write([byte[]]$frame.Bytes) }
    } finally { $writer.Dispose() }
}
Write-Host 'Generated sunny window icons (16–256 px).'
