# Run after build.ps1. Exercise the real pixel surface without showing any forms.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path (Split-Path $PSScriptRoot) 'DeskWidgets.dll')))
$base = $assembly.GetType('Widget')
$flags = [Reflection.BindingFlags]'Instance,NonPublic'
$paint = $base.GetMethod('OnPaint', $flags)
$scaleField = $base.GetField('S', $flags)
$windowPaint = $base.GetField('windowPaint', $flags)
$surfaceField = $base.GetField('surface', $flags)
$native = $assembly.GetType('Native')
$ram = $native.GetMethod('DisplayMemory').Invoke($null, @())
if (!$ram.ullTotalPhys -or $ram.ullAvailPhys -gt $ram.ullTotalPhys) { throw 'Invalid Windows memory sample' }
if ($native.GetMethod('InstalledRam').Invoke($null,@([uint64]0))) { throw 'Missing Windows total treated as a valid sample' }

function Invoke-WidgetPaint($widget, $image, $rect) {
    $g = [Drawing.Graphics]::FromImage($image)
    $e = [Windows.Forms.PaintEventArgs]::new($g, $rect)
    try { $paint.Invoke($widget, @($e.psobject.BaseObject)) }
    finally { $e.Dispose(); $g.Dispose() }
}

foreach ($name in 'NetWidget', 'CpuWidget', 'PcWidget', 'MemWidget', 'ClaudeWidget', 'CodexWidget', 'AntigravityWidget', 'KimiWidget') {
    $widget = $assembly.CreateInstance($name)
    try {
        $s = $scaleField.GetValue($widget)
        $b = [Drawing.Bitmap]::new($widget.ClientSize.Width, $widget.ClientSize.Height, [Drawing.Imaging.PixelFormat]::Format32bppPArgb)
        try {
            Invoke-WidgetPaint $widget $b $widget.ClientRectangle
            if ($b.GetPixel(0,0).A -or $b.GetPixel($b.Width-1,$b.Height-1).A) { throw "$name bevels must be transparent" }
            $top = $b.GetPixel([int](8*$s), [int](32*$s))
            $bottom = $b.GetPixel([int](8*$s), [int]($b.Height-32*$s))
            if ($top.A -ge 255 -or $top.A -lt 180 -or $bottom.A -ge 255 -or $bottom.A -lt 180 -or $top.ToArgb() -eq $bottom.ToArgb()) {
                throw "$name lost background alpha or gradient"
            }
            $windowPaint.SetValue($widget, $true)
            Invoke-WidgetPaint $widget $b $widget.ClientRectangle
            $surface = $surfaceField.GetValue($widget)
            if (!$surface -or !$base.GetField('layered', $flags).GetValue($widget)) { throw "$name layer unavailable" }
            if ($name -eq 'CodexWidget') {
                $clip = $widget.GetType().GetProperty('BotClip',$flags).GetValue($widget,$null)
                $before = $surface.Pixels.GetPixel($clip.Left+1,$clip.Top+1)
                $zones = $base.GetField('zones',$flags).GetValue($widget)
                foreach ($frame in 5, 10, 0) {
                    $widget.GetType().GetField('frame',$flags).SetValue($widget,$frame)
                    Invoke-WidgetPaint $widget $b $clip
                    if ($surface.Pixels.GetPixel($clip.Left+1,$clip.Top+1).ToArgb() -ne $before.ToArgb()) { throw 'Opacity accumulated behind robot' }
                    if ($zones.Count -ne 1) { throw 'Partial repaint lost the pin' }
                    if (![object]::ReferenceEquals($surface, $surfaceField.GetValue($widget))) { throw 'Recreated surface on partial paint' }
                }
            }
            $widget.ClientSize = [Drawing.Size]::new($b.Width, ($b.Height+8))
            Invoke-WidgetPaint $widget $b $widget.ClientRectangle
            if ($surface.Pixels -or $surfaceField.GetValue($widget).Pixels.Size -ne $widget.ClientSize) { throw "$name surface not replaced on resize" }
        } finally { $b.Dispose() }
    } finally { $widget.Dispose() }
}
Write-Host 'OK - transparent bevels, gradient, layered presentation, partial repaints and resizing on all eight widgets'
