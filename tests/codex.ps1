# Windows PowerShell, after build.ps1. Synthetic events only.
$ErrorActionPreference = 'Stop'
$file = Join-Path (Split-Path $PSScriptRoot) 'DeskWidgets.dll'
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($file))
$reader = $assembly.CreateInstance('CodexUsage')
$root = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N'))
$dir = Join-Path $root 'sessions'
$archive = Join-Path $root 'archived_sessions'
$path = Join-Path $dir 'rollout-test.jsonl'
$other = Join-Path $archive 'rollout-test.jsonl'
function New-Reading($day, $total, $last, $id) {
    $time = [DateTimeOffset]::new([DateTime]::Today.AddDays($day).AddHours(1)).ToUniversalTime().ToString('o')
    $record = @{timestamp=$time;type='event_msg';payload=@{
        type='token_count'
        info=@{total_token_usage=@{total_tokens=$total};last_token_usage=@{total_tokens=$last}}
        rate_limits=@{limit_id=$id;primary=@{used_percent=18;resets_at=1900000000;window_minutes=300}}
    }}
    return ($record | ConvertTo-Json -Compress -Depth 8)
}
[void][IO.Directory]::CreateDirectory($dir)
[void][IO.Directory]::CreateDirectory($archive)
try {
    if ($reader.Scan($root).HasData) { throw 'Empty history' }
    $first = New-Reading -1 900 10 'codex'
    $second = New-Reading 0 920 20 'premium'
    [IO.File]::WriteAllText($path, "$first$([Environment]::NewLine)$first$([Environment]::NewLine)$second")
    $s = $reader.Scan($root)
    if ($s.Month -ne 10 -or $s.Today.total_tokens -ne 0) { throw 'Inherited or incomplete tokens counted' }
    [IO.File]::AppendAllText($path, [Environment]::NewLine)
    foreach ($attempt in 1,2) {
        $s = $reader.Scan($root)
        if ($s.Week -ne 30 -or $s.Today.total_tokens -ne 20 -or $s.Days[12] -ne 10) { throw 'Day split or duplicate' }
        if ($s.Quota.limit_id -ne 'codex' -or $s.Quota.primary.used_percent -ne 18) { throw 'Wrong quota' }
    }
    [IO.File]::Copy($path,$other)
    if ($reader.Scan($root).Month -ne 30) { throw 'Duplicate archive' }
    [IO.File]::Delete($path)
    [IO.File]::AppendAllText($other, (New-Reading 0 5 5 'codex') + [Environment]::NewLine)
    if ($reader.Scan($root).Month -ne 35) { throw 'Counter reset' }
    [IO.File]::WriteAllText($other, (New-Reading 0 3 3 'codex') + [Environment]::NewLine)
    if ($reader.Scan($root).Month -ne 3) { throw 'Truncated file' }
    Write-Host 'OK - Codex events, fork, partial write, duplicate, midnight, quota, archive, reset and truncation'
} finally {
    [IO.File]::Delete($path)
    [IO.File]::Delete($other)
    [IO.Directory]::Delete($dir)
    [IO.Directory]::Delete($archive)
    [IO.Directory]::Delete($root)
}

# Verify the robot hit area and partial paint without opening the user's sessions.
Add-Type -AssemblyName System.Windows.Forms
$w = $assembly.CreateInstance('CodexWidget')
$flags = [Reflection.BindingFlags]'Instance,NonPublic'
$base = $assembly.GetType('Widget')
$type = $w.GetType()
$bitmap = [Drawing.Bitmap]::new($w.Width, $w.Height)
try {

    $expression = $type.GetMethod('Expression',[Reflection.BindingFlags]'Static,NonPublic')
    $summary = $assembly.CreateInstance('CodexUsage+Summary')
    $summary.Quota = $assembly.CreateInstance('CodexUsage+Limits')
    $quota = $summary.Quota
    $quota.primary = $assembly.CreateInstance('CodexUsage+Window')
    $quota.secondary = $assembly.CreateInstance('CodexUsage+Window')
    $now = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    $quota.primary.resets_at = $now + 3600
    $quota.secondary.resets_at = $now + 7200
    $type.GetField('data',$flags).SetValue($w,$summary)
    foreach ($case in @(
        @($null,$null,'Unknown'), @(0,0,'Calm'), @(39.99,1,'Calm'),
        @(0,40,'Focused'), @(74.99,25,'Focused'), @(75,0,'Worried'),
        @(1,89.99,'Worried'), @(90,10,'Alarmed'), @(99.99,0,'Alarmed'),
        @(0,100,'Asleep'), @(100,50,'Asleep')
    )) {
        $quota.primary.used_percent = $case[0]
        $quota.secondary.used_percent = $case[1]
        $actual = $expression.Invoke($null,@($quota,$now)).ToString()
        if ($actual -ne $case[2]) { throw "Expected $($case[2]), got $actual" }
        $w.DrawToBitmap($bitmap,$w.ClientRectangle)
        if ($type.GetField('mood',$flags).GetValue($w).ToString() -ne $actual) { throw 'Incorrect face' }
    }
    $quota.primary.resets_at = $now
    if ($expression.Invoke($null,@($quota,$now)).ToString() -ne 'Focused') { throw 'Expired limit' }
    $quota.secondary.resets_at = $now - 1
    if ($expression.Invoke($null,@($quota,$now)).ToString() -ne 'Unknown') { throw 'Both limits expired' }
    $quota.secondary.used_percent = 15
    $quota.secondary.resets_at = $now + 7200
    Write-Host 'OK - Codex expressions, both limits, thresholds, missing and expired data'

    # Pro Lite may return just a primary weekly window. Verify the actual painted
    # bars with that window in either slot, then the two-window layout.
    $weekly = $quota.secondary
    $weekly.window_minutes = 10080
    $weekly.used_percent = 50
    foreach ($slot in 'primary','secondary','both') {
        $quota.primary = $quota.secondary = $null
        if ($slot -eq 'both') {
            $quota.primary = $assembly.CreateInstance('CodexUsage+Window')
            $quota.primary.window_minutes = 300
            $quota.primary.used_percent = 50
            $quota.primary.resets_at = $now + 3600
            $quota.secondary = $weekly
        } else { $quota.$slot = $weekly }
        $w.DrawToBitmap($bitmap,$w.ClientRectangle)
        $scale = $base.GetField('S',$flags).GetValue($w)
        $one = $bitmap.GetPixel([int](70*$scale),[int](95*$scale))
        $two = $bitmap.GetPixel([int](70*$scale),[int](126*$scale))
        if ($slot -eq 'both') {
            if ($one.B -gt 100 -or $two.B -lt 200) { throw 'Expected two quota rows' }
        } elseif ($one.B -lt 200 -or $two.B -gt 100) { throw "Expected one weekly bar in $slot" }
    }
    Write-Host 'OK - single weekly limit in either slot and dual quota layout'

    $clip = $type.GetProperty('BotClip',$flags).GetValue($w,$null)
    foreach ($frame in 0,-1,5,10) {
        $type.GetField('frame',$flags).SetValue($w,$frame)
        $g = [Drawing.Graphics]::FromImage($bitmap)
        try {
            $area = if ($frame -eq 0) { $w.ClientRectangle } else { $clip }
            $g.SetClip($area)
            $paint = [Windows.Forms.PaintEventArgs]::new($g,$area)
            $base.GetMethod('OnPaint',$flags).Invoke($w,@($paint.psobject.BaseObject))
            $btn = $base.GetField('Btn',$flags).GetValue($w)
            $pin = $base.GetField('Pin',$flags).GetValue($w)
            if (!$btn.Contains([single]235,[single]32) -or $btn.IntersectsWith($pin)) { throw 'Robot hit area' }
            if ($base.GetField('zones',$flags).GetValue($w).Count -ne 1) { throw 'Missing pin after repaint' }
        } finally { $g.Dispose() }
    }
    if ($type.GetField('animation',$flags).GetValue($w).Enabled) { throw 'Hidden animation running' }
    Write-Host 'OK - Codex robot, blink, jump, pin and hidden timer'
} finally {
    $bitmap.Dispose()
    $w.Dispose()
}
