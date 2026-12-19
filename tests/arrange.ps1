# Verify both languages, actual clickable controls and edge placement without showing a window.
param([string]$PreviewDirectory)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
$dir = Split-Path $PSScriptRoot
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $dir 'DeskWidgets.dll')))
$type = $assembly.GetType('ArrangeFlyout')
$mode = $assembly.GetType('Placement')
$layout = $assembly.GetType('WidgetLayout')
$popup = $layout.GetMethod('PopupLocation')
$sizes = [Drawing.Size[]]@(foreach ($height in 336,528,450,372,330,322) { [Drawing.Size]::new(300,$height) })
$accent = $assembly.GetType('WidgetSkin').GetMethod('Accent')
$colors = [Drawing.Color[]]@(foreach ($id in 'net','pc','mem','cpu','codex','claude') { $accent.Invoke($null,@($id)) })
$flags = [Reflection.BindingFlags]'Instance,NonPublic'
$count = 0
foreach ($lang in 'es','en') {
    $assembly.GetType('L').GetField('Es').SetValue($null, ($lang -eq 'es'))
    foreach ($dpi in 1,1.25,1.5,2,2.5) {
        $screens = [Drawing.Rectangle[]]@(
            [Drawing.Rectangle]::new([int](-1536*$dpi),0,[int](1536*$dpi),[int](912*$dpi)),
            [Drawing.Rectangle]::new(0,0,[int](1920*$dpi),[int](1040*$dpi)))
        $box = $screens[1]
        $anchor = [Drawing.Rectangle]::new([int](1650*$dpi), [int](820*$dpi), [int](88*$dpi), [int](22*$dpi))
        foreach ($variant in 'single','two','all','undo') {
            $areas = $screens
            $names = [string[]]@('1','2')
            $index = 1
            if ($variant -eq 'single') { $areas = [Drawing.Rectangle[]]@($screens[1]); $names = [string[]]@('1'); $index = 0 }
            if ($variant -eq 'all') { $index = 2 }
            $selected = $null
            if ($variant -eq 'undo') { $selected = [Enum]::Parse($mode,'Right') }
            $params = [object[]]@($box, $anchor, [single]$dpi, $areas, $names, [int]($areas.Length-1), $index, $selected, $sizes, $colors, ($variant -eq 'undo'))
            $form = $type.GetConstructors()[0].Invoke($params)
            try {
                if (!$box.Contains($form.Bounds) -or $form.Bottom -gt $anchor.Top) { throw 'Flyout not above trigger' }
                if ($form.Controls.ContainsKey('undo') -ne ($variant -eq 'undo')) {throw 'Undo visibility'}
                if ($form.Controls.ContainsKey('screen0') -ne ($variant -ne 'single')) {throw 'Display choice visibility'}
                foreach ($id in 'spacingAuto','spacingLess','spacingMore') {
                    if ($form.Controls[$id] -isnot [Windows.Forms.Button]) {throw "Missing $id"}
                }
                if ($form.RequestedSpacing -ne 0) {throw 'Auto must be the default'}
                $buttons = @()
                foreach ($button in $form.Controls) {
                    if (!$form.ClientRectangle.Contains($button.Bounds) -or !$button.AccessibleName -or !$button.TabStop) { throw "Inaccessible $($button.Name)" }
                    if ($button.Height -lt [int](28*$dpi)) { throw 'Small target' }
                    foreach ($other in $buttons) { if ($button.Bounds.IntersectsWith($other)) {throw 'Overlapping controls'} }
                    $buttons += $button.Bounds
                }
                if ($form.Controls['Left'].Text -ne $(if ($lang -eq 'es') {'Izquierda'} else {'Left'})) { throw 'Missing translation' }
                foreach ($name in 'Left','Right','Center','Spread','close') {
                    if ($form.Controls[$name] -isnot [Windows.Forms.Button]) { throw "Missing $name" }
                }
                $bitmap = [Drawing.Bitmap]::new($form.Width,$form.Height)
                try {
                    $form.DrawToBitmap($bitmap, $form.ClientRectangle)
                    # A hidden form omits child HWNDs from WM_PRINT. Render the
                    # actual buttons too and verify each miniature contains ink.
                    foreach ($button in $form.Controls) {
                        $button.DrawToBitmap($bitmap, $button.Bounds)
                        if ($button.Name -notin 'Left','Right','Center','Spread') { continue }
                        $ink = 0
                        for ($y=$button.Top+[int](5*$dpi); $y -lt $button.Top+[int](57*$dpi); $y+=2) {
                            for ($x=$button.Left+[int](5*$dpi); $x -lt $button.Right-[int](5*$dpi); $x+=2) {
                                $color = $bitmap.GetPixel($x,$y)
                                if ($color.G -gt 142 -and $color.B -gt 120) { $ink++ }
                            }
                        }
                        if ($ink -lt 6) { throw "Missing miniature on $($button.Name)" }
                    }
                    if ($PreviewDirectory) {
                        $filename = "$lang-$variant-$([int]($dpi*100)).png"
                        $bitmap.Save((Join-Path $PreviewDirectory $filename), [Drawing.Imaging.ImageFormat]::Png)
                    }
                } finally { $bitmap.Dispose() }
                $more = $form.Controls['spacingMore']
                $press = $more.GetType().GetMethod('OnClick',$flags)
                $largest = $type.GetField('largest',$flags).GetValue($form)
                $press.Invoke($more,@([EventArgs]::Empty))
                $custom = $form.RequestedSpacing
                if ($custom -ne $largest + 4 -or $form.IsDisposed) {throw 'Plus should preview a custom gap'}
                $press.Invoke($form.Controls['spacingLess'],@([EventArgs]::Empty))
                if ($form.RequestedSpacing -ne $custom - 4) {throw 'Minus did not change gap by 4'}
                $press.Invoke($form.Controls['spacingAuto'],@([EventArgs]::Empty))
                if ($form.RequestedSpacing -ne 0) {throw 'Auto did not reset the gap'}
                if ($areas.Length -gt 1) {
                    $form.Controls['screen0'].GetType().GetMethod('OnClick',$flags).Invoke($form.Controls['screen0'],@([EventArgs]::Empty))
                    if ($type.GetField('selected',$flags).GetValue($form) -ne 0) {throw 'Display selection did not change'}
                }
                $count++
            } finally { $form.Dispose() }
        }
        foreach ($screen in $screens) {
            $popupSize = [Drawing.Size]::new([int](316*$dpi),[int](372*$dpi))
            foreach ($x in $screen.Left,($screen.Right-1)) {
                foreach ($y in $screen.Top,($screen.Bottom-1)) {
                    $trigger = [Drawing.Rectangle]::new($x,$y,1,1)
                    $point = $popup.Invoke($null,@($screen,$trigger,$popupSize,[int](8*$dpi)))
                    if (!$screen.Contains([Drawing.Rectangle]::new($point,$popupSize))) {throw 'Flyout clipped at monitor boundary'}
                }
            }
        }
    }
}
Write-Host "OK - $count flyout renders, localized controls, monitor choices, undo and all screen corners"

# A single panel has nothing to distribute. Try the picker on a narrow portrait
# work area too, with the trigger close to the right and bottom edges.
foreach ($language in 'es','en') {
    $assembly.GetType('L').GetField('Es').SetValue($null, ($language -eq 'es'))
    $portrait = [Drawing.Rectangle]::new(0,0,390,844)
    $areas = [Drawing.Rectangle[]]@([Drawing.Rectangle]::new(-1440,0,1440,900),$portrait)
    $anchor = [Drawing.Rectangle]::new(300,820,88,22)
    $single = [Drawing.Size[]]@($sizes[1])
    $oneColor = [Drawing.Color[]]@($colors[1])
    $selected = [Enum]::Parse($mode,'Spread')
    $parameters = [object[]]@($portrait,$anchor,[single]1,$areas,[string[]]@('1','2'),1,1,$selected,$single,$oneColor,$false)
    $form = $type.GetConstructors()[0].Invoke($parameters)
    try {
        if (!$portrait.Contains($form.Bounds) -or $form.Controls.ContainsKey('screen2') -or $form.Controls.ContainsKey('Spread')) {
            throw 'Invalid single-panel picker'
        }
        if ($form.Controls.ContainsKey('spacingAuto')) {throw 'Single panel should not show spacing controls'}
        if ($form.Controls['Center'].Width -le $form.Controls['Left'].Width) { throw 'Incomplete final row' }
        if ($PreviewDirectory) {
            $image = [Drawing.Bitmap]::new(390,844)
            try {
                $form.DrawToBitmap($image,$form.Bounds)
                foreach ($button in $form.Controls) {
                    $r = $button.Bounds
                    $r.Offset($form.Location)
                    $button.DrawToBitmap($image,$r)
                }
                $image.Save((Join-Path $PreviewDirectory "$language-portrait.png"),[Drawing.Imaging.ImageFormat]::Png)
            } finally { $image.Dispose() }
        }
    } finally { $form.Dispose() }
    $parameters = [object[]]@($portrait,$anchor,[single]1,$areas,[string[]]@('1','2'),1,1,$selected,$sizes,$colors,$true)
    $form = $type.GetConstructors()[0].Invoke($parameters)
    try {
        $form.SetSpacing(64)
        if (!$type.GetField('spacingText',$flags).GetValue($form).Contains([char]0x2192)) {throw 'Constrained spacing needs a visible hint'}
        if (!$portrait.Contains($form.Bounds) -or $form.RequestedSpacing -ne 64 -or
            $form.Controls['spacingMore'].Enabled -or !$form.Controls['spacingLess'].Enabled) {
            throw 'Invalid compact portrait picker or stepper limits'
        }
        foreach ($button in $form.Controls) {
            if (!$form.ClientRectangle.Contains($button.Bounds)) { throw "Clipped control $($button.Name)" }
        }
        if ($PreviewDirectory) {
            $image = [Drawing.Bitmap]::new(390,844)
            try {
                $form.DrawToBitmap($image,$form.Bounds)
                foreach ($button in $form.Controls) {
                    $r = $button.Bounds
                    $r.Offset($form.Location)
                    $button.DrawToBitmap($image,$r)
                }
                $image.Save((Join-Path $PreviewDirectory "$language-portrait-multi.png"),[Drawing.Imaging.ImageFormat]::Png)
            } finally { $image.Dispose() }
        }
    } finally { $form.Dispose() }
}
Write-Host 'OK - one and six widgets with two monitors and 390 x 844 portrait work area in both languages'
