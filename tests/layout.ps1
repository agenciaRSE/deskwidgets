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
                # Pairings may change to make room for a wider gutter. Keep three full-size
                # columns, with the first row aligned and two panels per column.
                $columns = @($rects | Group-Object -Property X)
                if ($parameters[3] -ne 100 -or $columns.Count -ne 3 -or
                    @($columns | Where-Object { $_.Count -ne 2 }).Count -ne 0 -or
                    @($rects | Where-Object { $_.Top -eq $rects[0].Top }).Count -ne 3) {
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
                    if (!$multi -and $placement.ToString() -eq 'Spread' -and $slots.Length -ge 2) {
                        $margin = $rects[0].Top - $area.Top
                        if ($area.Width -ge 2*$slots[0].Width+$margin+16*$scale -and
                            ($box.Left - $area.Left -gt $margin -or $area.Right - $box.Right -gt $margin)) {
                            throw 'Spread leaves an unused edge beyond the automatic margin'
                        }
                    }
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

# Regression for two lopsided stacks on a 3440 x 1440 desktop with a 48 px taskbar.
$spacing = $assembly.GetType('WidgetLayout').GetMethod('ArrangeWithSpacing')
$six = [Drawing.Size[]]@(foreach ($height in 336,528,474,372,330,322) { [Drawing.Size]::new(300,$height) })
function Test-WidgetGap([int]$height, [int]$dpi, [int]$requested, [string]$position) {
    $bounds = [Drawing.Rectangle]::new(-3440*$dpi,40,3440*$dpi,$height*$dpi)
    $arguments = [object[]]@([Drawing.Rectangle[]]@($bounds),$six,[single]$dpi,
        [Enum]::Parse($assembly.GetType('Placement'), $position),$requested,$null,$null)
    $placed = $spacing.Invoke($null, $arguments)
    $gap = $arguments[6][0]
    $groups = @($placed | Group-Object -Property X)
    if ($groups.Count -ne 2 -or $arguments[5] -ne 100) {throw 'Gap added a column or reduced zoom'}
    foreach ($group in $groups) {
        $stack = @($group.Group | Sort-Object -Property Top)
        for ($i=0; $i -lt $stack.Length; $i++) {
            if (!$bounds.Contains($stack[$i])) {throw "Clipped at $height with gap $requested"}
            if ($i -gt 0 -and $stack[$i].Top - $stack[$i-1].Bottom -ne $gap*$dpi) {throw 'Unequal vertical gaps'}
        }
    }
    $edges = @($placed | Sort-Object -Property Left)
    if ($edges[-1].Left - $edges[0].Right -ne $gap*$dpi) {throw 'Unequal horizontal gap'}
    return $gap
}
$auto = Test-WidgetGap 1392 1 0 'Right'
$short = Test-WidgetGap 1260 1 0 'Right'
if ($auto -lt 36 -or $auto -le $short -or $short -lt 8) {throw 'Auto does not adapt to available height'}
foreach ($position in 'Left','Right','Center') {
    foreach ($value in 4,8,17,28,48,64) {
        if ((Test-WidgetGap 1392 2 $value $position) -ne $value) {throw "Wrong fixed spacing $value"}
    }
}
if ((Test-WidgetGap 1260 1 64 'Center') -ge 64) {throw 'Oversized spacing was not bounded'}
if ((Test-WidgetGap 1392 1 999 'Left') -ne $auto) {throw 'Bad setting did not restore Auto'}
$pair = [Drawing.Rectangle[]]@([Drawing.Rectangle]::new(-1900,0,1800,908),$desktop)
$both = [object[]]@($pair,$six,[single]1,[Enum]::Parse($assembly.GetType('Placement'),'Left'),0,$null,$null)
$split = $spacing.Invoke($null, $both)
if ($both[6].Length -ne 2 -or $both[6][0] -eq $both[6][1]) {throw 'Expected per-monitor auto spacing'}
Write-Host "OK - $auto px auto at 1392, $short px at 1260, per-monitor gaps, fixed spacing, bounds and DPI"

# Spread fills the screen. A custom gap also sets the four outside insets.
foreach ($value in 4,21,48,64) {
    $spreadArgs = [object[]]@([Drawing.Rectangle[]]@($desktop),$six,[single]1,
        [Enum]::Parse($assembly.GetType('Placement'),'Spread'),$value,$null,$null)
    $placed = $spacing.Invoke($null, $spreadArgs)
    $extent = $placed[0]
    foreach ($r in $placed) { $extent = [Drawing.Rectangle]::Union($extent,$r) }
    if ($extent -ne [Drawing.Rectangle]::Inflate($desktop,-$value,-$value)) {throw "Spread did not apply $value to each edge"}
}
Write-Host 'OK - custom border spacing in Spread'
