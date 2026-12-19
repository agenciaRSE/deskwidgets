# Tests the placement math directly, with no desktop windows or saved settings.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path (Split-Path $PSScriptRoot) 'DeskWidgets.dll')))
$plan = $assembly.GetType('WidgetLayout').GetMethod('Plan')
$arrange = $assembly.GetType('WidgetLayout').GetMethod('Arrange')
$placements = [Enum]::GetValues($assembly.GetType('Placement'))
$cases = 0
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
            foreach ($placement in $placements) {
                foreach ($multi in $false, $true) {
                    [Drawing.Rectangle[]]$areas = @($area)
                    if ($multi) { $areas += [Drawing.Rectangle]::new($area.Right + 150, -300, 1440, 856) }
                    $argsPlan = [object[]]@($areas,$sizes,$scale,$placement,$null)
                    $slots = $arrange.Invoke($null, $argsPlan)
                    $zooms = $argsPlan[4]
                    if ($slots.Length -ne $sizes.Length -or $zooms.Length -ne $slots.Length) { throw 'Missing positions' }
                    $box = $slots[0]
                    for ($i=0; $i -lt $slots.Length; $i++) {
                        $monitor = if ($multi -and $i -ge [Math]::Ceiling($slots.Length/2)) { 1 } else { 0 }
                        if (!$areas[$monitor].Contains($slots[$i]) -or $slots[$i].IsEmpty) {throw "$placement crosses monitor boundary"}
                        if ($zooms[$i] -lt 1 -or $zooms[$i] -gt 100) { throw 'Bad zoom' }
                        for ($j=0; $j -lt $i; $j++) {
                            if ($slots[$i].IntersectsWith($slots[$j])) { throw "$placement overlap" }
                        }
                        if (!$multi -and $placement.ToString() -eq 'Right' -and $slots[$i] -ne $rects[$i]) {throw 'Original right layout changed'}
                        if (!$multi -and $placement.ToString() -eq 'Left' -and
                            ($slots[$i].Left-$area.Left -ne $area.Right-$rects[$i].Right -or $slots[$i].Top -ne $rects[$i].Top)) {throw 'Left does not mirror right'}
                        $box = [Drawing.Rectangle]::Union($box, $slots[$i])
                    }
                    if (!$multi -and $placement.ToString() -eq 'Center' -and (
                        [Math]::Abs($box.Left+$box.Right-$area.Left-$area.Right) -gt 1 -or
                        [Math]::Abs($box.Top+$box.Bottom-$area.Top-$area.Bottom) -gt 1)) {throw 'Off-center layout'}
                    if (!$multi -and $placement.ToString() -eq 'Spread' -and $slots.Length -ge 2 -and
                        $area.Width -ge 2*$slots[0].Width+32*$scale -and $box.Width -lt $area.Width-20*$scale) {throw 'Spread leaves a free edge'}
                    $cases++
                }
            }

            $count++
        }
    }
}
Write-Host "OK - $count layouts, visibility combinations, variable heights, DPI, taskbar and negative monitor coordinates"
$reachable = $assembly.GetType('WidgetLayout').GetMethod('Reachable')
$desktop = [Drawing.Rectangle]::new(0,0,3440,1392)
foreach ($window in [Drawing.Rectangle]::new(6919,33,300,336),[Drawing.Rectangle]::new(3415,40,300,336),[Drawing.Rectangle]::new(200,-290,300,336)) {
    if ($reachable.Invoke($null,@($desktop,$window))) {throw 'Stranded window counted as reachable'}
}
if (!$reachable.Invoke($null,@($desktop,[Drawing.Rectangle]::new(3124,12,300,336)))) {throw 'Visible window counted as lost'}
Write-Host "OK - $cases single and multi-display placements, mirror, center, spread and off-screen recovery"
