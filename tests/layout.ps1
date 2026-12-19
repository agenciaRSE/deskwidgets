# Tests the placement math directly, with no desktop windows or saved settings.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path (Split-Path $PSScriptRoot) 'DeskWidgets.dll')))
$plan = $assembly.GetType('WidgetLayout').GetMethod('Plan')
$count = 0
$bits = @(1, 0, 2, 4, 8, 16)
foreach ($screen in @(
    @(0, 0, 3840, 2280, 2.5), @(-1920, 40, 1920, 1040, 1.25),
    @(1920, -180, 1080, 1872, 1.5), @(48, 0, 1318, 768, 1),
    @(0, 0, 1280, 672, 1.5), @(0, 48, 2560, 1392, 2)
)) {
    $area = [Drawing.Rectangle]::new($screen[0], $screen[1], $screen[2], $screen[3])
    $scale = [single]$screen[4]
    foreach ($memHeight in 236, 426, 802) {
        $heights = @(336, 550, $memHeight, 372, 330, 322)
        # System is always present. Try every combination of hidden siblings.
        foreach ($mask in 0..31) {
            $sizes = [Drawing.Size[]]@(for ($i=0; $i -lt 6; $i++) {
                if ($i -eq 1 -or ($mask -band $bits[$i])) {
                    [Drawing.Size]::new(300, $heights[$i])
                }
            })
            $parameters = [object[]]@($area, $sizes, $scale, 0)
            $rects = $plan.Invoke($null, $parameters)
            if ($rects.Length -ne $sizes.Length -or $parameters[3] -le 0 -or $parameters[3] -gt 100) { throw 'Invalid plan' }
            for ($i=0; $i -lt $rects.Length; $i++) {
                if (!$area.Contains($rects[$i]) -or $rects[$i].IsEmpty) { throw "Out of bounds on $area" }
                for ($j=0; $j -lt $i; $j++) {
                    if ($rects[$i].IntersectsWith($rects[$j])) { throw "Overlap on $area" }
                }
            }
            if ($area.Width -eq 3840 -and $mask -eq 31 -and $memHeight -eq 426) {
                if ($parameters[3] -ne 100 -or $rects[0].X -ne $rects[1].X -or $rects[2].X -ne $rects[3].X -or
                    $rects[4].X -ne $rects[5].X -or $rects[0].Y -ne $rects[2].Y -or $rects[0].Y -ne $rects[4].Y) {
                    throw 'Expected three aligned native-size columns on a 4K display'
                }
            }
            $count++
        }
    }
}
Write-Host "OK - $count layouts, visibility combinations, variable heights, DPI, taskbar and negative monitor coordinates"
