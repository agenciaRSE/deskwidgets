# Run after build.ps1 with 64-bit Windows PowerShell. No desktop windows or settings changes.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
$path = Join-Path (Split-Path $PSScriptRoot) 'DeskWidgets.dll'
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($path))
$flags = [Reflection.BindingFlags]'Instance,NonPublic'
$base = $assembly.GetType('Widget')
$paint = $base.GetMethod('OnPaint', $flags)
$cpu = $assembly.CreateInstance('CpuWidget')
$tick = $cpu.GetType().GetMethod('Tick', $flags)
$history = $cpu.GetType().GetField('history', $flags).GetValue($cpu)
try {
    if ($base.GetField('timer', $flags).GetValue($cpu).Enabled) { throw 'Hidden timer is running' }
    foreach ($spanish in $false, $true) {
        $assembly.GetType('L').GetField('Es').SetValue($null, $spanish)
        $tick.Invoke($cpu, @())
        $bitmap = [Drawing.Bitmap]::new($cpu.Width, $cpu.Height)
        $g = [Drawing.Graphics]::FromImage($bitmap)
        try {
            $argsPaint = [Windows.Forms.PaintEventArgs]::new($g, $cpu.ClientRectangle)
            $paint.Invoke($cpu, @($argsPaint.psobject.BaseObject))
            if ($base.GetField('zones', $flags).GetValue($cpu).Count -lt 1) { throw 'Missing pin' }
        } finally {
            $g.Dispose()
            $bitmap.Dispose()
        }
        Start-Sleep -Milliseconds 1100
    }
    $tick.Invoke($cpu, @())
    if (!$history.Count) { throw 'CPU performance counters unavailable' }
    $cores = $cpu.GetType().GetField('loads', $flags).GetValue($cpu)
    if (!$cores.Count -or $cores.Key -contains '_Total') { throw 'Invalid logical processor counters' }
    foreach ($i in 1..61) { $history.Push([single]$i) }
    if ($history.Count -ne 60 -or $history[0] -ne 2 -or $history.Max() -ne 61) { throw 'History rollover' }
    $history.Clear()
    if ($history.Count) { throw 'History reset' }
    Write-Host "OK - English and Spanish, $($cores.Count) logical processors, history and pin"
} finally {
    $cpu.Dispose()
}
