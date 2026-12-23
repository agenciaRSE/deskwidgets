# Windows PowerShell, after build.ps1. Synthetic transcripts and quota JSON only.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
$file = Join-Path (Split-Path $PSScriptRoot) 'DeskWidgets.dll'
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($file))
$flags = [Reflection.BindingFlags]'Instance,NonPublic'
$staticFlags = [Reflection.BindingFlags]'Static,Public'
$staticNonPublic = [Reflection.BindingFlags]'Static,NonPublic'
$base = $assembly.GetType('Widget')

# --- 1. AntigravityUsage: transcript scanning & quota JSON parsing ---
$agyUsageType = $assembly.GetType('AntigravityUsage')
$agyReader = $assembly.CreateInstance('AntigravityUsage')
$agyRoot = Join-Path ([IO.Path]::GetTempPath()) ('agy-' + [Guid]::NewGuid().ToString('N'))
$agyLogs = Join-Path $agyRoot 'brain\conv-1\.system_generated\logs'
$agyPath = Join-Path $agyLogs 'transcript.jsonl'
[void][IO.Directory]::CreateDirectory($agyLogs)
try {
    if ($agyReader.Scan([string[]]@($agyRoot)).HasData) { throw 'Antigravity empty history' }
    $yday = [DateTimeOffset]::new([DateTime]::Today.AddDays(-1).AddHours(2)).ToUniversalTime().ToString('o')
    $today = [DateTimeOffset]::new([DateTime]::Today.AddHours(2)).ToUniversalTime().ToString('o')
    $l1 = "{`"step_index`":2,`"type`":`"PLANNER_RESPONSE`",`"created_at`":`"$yday`",`"model`":`"gemini-4-carbon-high`",`"input_tokens`":1000,`"cache_read_tokens`":500,`"output_tokens`":100}"
    $l2 = "{`"step_index`":3,`"type`":`"GENERIC`",`"created_at`":`"$today`",`"content`":`"ignored`"}"
    $l3 = "{`"step_index`":4,`"type`":`"PLANNER_RESPONSE`",`"created_at`":`"$today`",`"model`":`"gemini-4-neon-medium`",`"input_tokens`":2000,`"cache_read_tokens`":3000,`"output_tokens`":500}"
    [IO.File]::WriteAllText($agyPath, "$l1`n$l1`n$l2`n$l3")
    $s = $agyReader.Scan([string[]]@($agyRoot))
    if ($s.Month -ne 1600 -or $s.Today.total_tokens -ne 0) { throw 'Antigravity dedup or incomplete line failed' }
    [IO.File]::AppendAllText($agyPath, "`n")
    $s = $agyReader.Scan([string[]]@($agyRoot))
    if ($s.Today.total_tokens -ne 5500 -or $s.Today.input_tokens -ne 2000 -or $s.Today.cached_input_tokens -ne 3000 -or $s.Today.output_tokens -ne 500) { throw 'Antigravity today totals mismatch' }
    if ($s.Week -ne 7100 -or $s.Month -ne 7100 -or $s.Days[12] -ne 1600 -or $s.Days[13] -ne 5500) { throw 'Antigravity week/days mismatch' }
    if ($s.TopModel -ne 'Neon') { throw "Expected Neon, got $($s.TopModel)" }

    $quotaJson = '{"status":"SUCCESS","command":{"name":"usage","data":{"groups":[{"name":"Gemini Models","buckets":[{"id":"gemini-weekly","window":"weekly","remaining_fraction":0.85,"reset_time":"2026-12-27T16:08:00Z"},{"id":"gemini-5h","window":"5h","remaining_fraction":0.60,"reset_time":"2026-12-21T02:08:00Z"}]}]}}}'
    $q = $agyUsageType.GetMethod('ParseQuotaJson', $staticFlags).Invoke($null, @($quotaJson))
    if ($null -eq $q -or [Math]::Round($q.primary.used_percent) -ne 40 -or [Math]::Round($q.secondary.used_percent) -ne 15) { throw 'Antigravity quota parse failed' }
    Write-Host 'OK - Antigravity transcript scan, dedup, partial line, top model and quota JSON'
} finally {
    if (Test-Path $agyRoot) { Remove-Item $agyRoot -Recurse -Force }
}

# --- 2. KimiUsage: wire.jsonl scanning & quota JSON parsing (v2 + legacy) ---
$kimiUsageType = $assembly.GetType('KimiUsage')
$kimiReader = $assembly.CreateInstance('KimiUsage')
$kimiRoot = Join-Path ([IO.Path]::GetTempPath()) ('kimi-' + [Guid]::NewGuid().ToString('N'))
$kimiSession = Join-Path $kimiRoot 'sessions\sess-1'
$kimiWire = Join-Path $kimiSession 'wire.jsonl'
[void][IO.Directory]::CreateDirectory($kimiSession)
try {
    if ($kimiReader.Scan([string[]]@($kimiRoot)).HasData) { throw 'Kimi empty history' }
    $yday = [DateTimeOffset]::new([DateTime]::Today.AddDays(-1).AddHours(3)).ToUniversalTime().ToString('o')
    $todayUnix = [DateTimeOffset]::new([DateTime]::Today.AddHours(3)).ToUnixTimeSeconds()
    $k1 = "{`"item_id`":`"i1`",`"created_at`":`"$yday`",`"debug`":{`"model`":`"kimi-k2`",`"usage`":{`"input_other`":400,`"input_cache_read`":600,`"input_cache_creation`":100,`"output`":200}}}"
    $k2 = "{`"timestamp`":$todayUnix.5,`"message`":{`"type`":`"StatusUpdate`",`"payload`":{`"model`":`"kimi-k2.5`",`"token_usage`":{`"input_other`":1000,`"input_cache_read`":2000,`"input_cache_creation`":500,`"output`":300}}}}"
    [IO.File]::WriteAllText($kimiWire, "$k1`n$k1`n$k2`n")
    $s = $kimiReader.Scan([string[]]@($kimiRoot))
    if ($s.Today.total_tokens -ne 3800 -or $s.Today.input_tokens -ne 1000 -or $s.Today.cached_input_tokens -ne 2500 -or $s.Today.output_tokens -ne 300) { throw 'Kimi today totals mismatch' }
    if ($s.Week -ne 5100 -or $s.Month -ne 5100 -or $s.Days[12] -ne 1300 -or $s.Days[13] -ne 3800) { throw 'Kimi week/days mismatch' }
    if ($s.TopModel -ne 'K2.5') { throw "Expected K2.5, got $($s.TopModel)" }

    # Kimi Code 2.x: usage.record counts, the matching step.end does not, and a forked copy is not counted twice.
    $ms = [DateTimeOffset]::new([DateTime]::Today.AddHours(4)).ToUnixTimeMilliseconds()
    $u2 = '"usage":{"inputOther":2996,"output":19506,"inputCacheRead":256,"inputCacheCreation":10}'
    $r1 = "{`"type`":`"usage.record`",`"agentId`":`"main`",`"model`":`"kimi-code/k3.1-pro`",$u2,`"usageScope`":`"turn`",`"time`":$ms}"
    $r2 = "{`"type`":`"context.append_loop_event`",`"event`":{`"type`":`"step.end`",$u2,`"model`":`"k3.1-pro`"},`"time`":$($ms + 3)}"
    $home2 = Join-Path $kimiRoot 'v2'
    $wires = 'a', 'b' | ForEach-Object { Join-Path $home2 "sessions\wd\$_\agents\main\wire.jsonl" }
    foreach ($f in $wires) { [void][IO.Directory]::CreateDirectory((Split-Path $f)); [IO.File]::WriteAllText($f, "$r1`n$r2`n") }
    $reader2 = $assembly.CreateInstance('KimiUsage')
    $s = $reader2.Scan([string[]]@($home2))
    if ($s.Today.input_tokens -ne 2996 -or $s.Today.cached_input_tokens -ne 266 -or $s.Today.output_tokens -ne 19506) { throw "Kimi 2.x totals: $($s.Today.total_tokens)" }
    if ($s.TopModel -ne 'K3.1 Pro') { throw "Expected K3.1 Pro, got $($s.TopModel)" }
    foreach ($f in $wires) {
        [IO.File]::Delete($f)
        $expected = if ($f -eq $wires[0]) { 22768 } else { 0 }
        if ($reader2.Scan([string[]]@($home2)).Today.total_tokens -ne $expected) { throw 'Kimi fork ownership after delete' }
    }

    $monthJson = '{"limits":[],"usages":{"limit_5h":{"used_ratio":0,"reset_time":"2026-12-23T04:58:39Z"},"limit_month_total":{"used_ratio":0.4,"reset_time":"2027-01-21T00:00:00Z"},"limit_month_code":{"used_ratio":0.0166,"reset_time":"2027-01-21T00:00:00Z"}}}'
    $qm = $kimiUsageType.GetMethod('ParseQuotaJson', $staticFlags).Invoke($null, @($monthJson))
    if ($qm.primary.used_percent -ne 0 -or $qm.secondary.window_minutes -ne 43200 -or [Math]::Round($qm.secondary.used_percent) -ne 40) { throw 'Kimi monthly quota parse failed' }

    $v2Json = '{"usages":{"limit_5h":{"used_ratio":0.32,"reset_time":"2026-12-21T06:00:00Z"},"limit_7d":{"used_ratio":0.18,"reset_time":"2026-12-27T00:00:00Z"}}}'
    $qv2 = $kimiUsageType.GetMethod('ParseQuotaJson', $staticFlags).Invoke($null, @($v2Json))
    if ($null -eq $qv2 -or [Math]::Round($qv2.primary.used_percent) -ne 32 -or [Math]::Round($qv2.secondary.used_percent) -ne 18) { throw 'Kimi v2 quota parse failed' }

    $legacyJson = '{"usage":{"limit":"100","used":"25","resetTime":"2026-12-27T00:00:00Z"},"limits":[{"window":{"duration":300,"timeUnit":"TIME_UNIT_MINUTE"},"detail":{"limit":"100","used":"45","resetTime":"2026-12-21T06:00:00Z"}}]}'
    $ql = $kimiUsageType.GetMethod('ParseQuotaJson', $staticFlags).Invoke($null, @($legacyJson))
    if ($null -eq $ql -or [Math]::Round($ql.primary.used_percent) -ne 45 -or [Math]::Round($ql.secondary.used_percent) -ne 25) { throw 'Kimi legacy quota parse failed' }
    Write-Host 'OK - Kimi wire.jsonl (v2 + legacy), dedup, top model and quota JSON (v2 + legacy)'
} finally {
    if (Test-Path $kimiRoot) { Remove-Item $kimiRoot -Recurse -Force }
}

# --- 3. Paint, moods, mascot hit area, partial repaint, EN + ES for both widgets ---
foreach ($spec in @(
    @{ Name = 'AntigravityWidget'; ClipProp = 'OrbClip'; QuotaType = 'AntigravityUsage+Limits'; WinType = 'AntigravityUsage+Window' },
    @{ Name = 'KimiWidget'; ClipProp = 'CatClip'; QuotaType = 'KimiUsage+Limits'; WinType = 'KimiUsage+Window' }
)) {
    $w = $assembly.CreateInstance($spec.Name)
    $type = $w.GetType()
    $bitmap = [Drawing.Bitmap]::new($w.Width, $w.Height)
    try {
        $expr = $type.GetMethod('Expression', $staticNonPublic)
        $limits = $assembly.CreateInstance($spec.QuotaType)
        $limits.primary = $assembly.CreateInstance($spec.WinType)
        $limits.secondary = $assembly.CreateInstance($spec.WinType)
        $now = [DateTime]::UtcNow
        $limits.primary.window_minutes = 300
        $limits.primary.resets_at = $now.AddHours(2)
        $limits.secondary.window_minutes = 10080
        $limits.secondary.resets_at = $now.AddDays(3)
        $type.GetField('quota', $flags).SetValue($w, $limits)

        foreach ($case in @(
            @(0, 0, 'Calm'), @(39.9, 10, 'Calm'), @(40, 0, 'Focused'),
            @(75, 0, 'Worried'), @(10, 90, 'Alarmed'), @(100, 50, 'Asleep')
        )) {
            $limits.primary.used_percent = [double]$case[0]
            $limits.secondary.used_percent = [double]$case[1]
            $actual = $expr.Invoke($null, @($limits, $now)).ToString()
            if ($actual -ne $case[2]) { throw "$($spec.Name) expected $($case[2]), got $actual" }
        }

        foreach ($es in $false, $true) {
            $assembly.GetType('L').GetField('Es').SetValue($null, $es)
            $w.DrawToBitmap($bitmap, $w.ClientRectangle)
            $clip = $type.GetProperty($spec.ClipProp, $flags).GetValue($w, $null)
            foreach ($frame in 0, -1, 5, 10) {
                $type.GetField('frame', $flags).SetValue($w, $frame)
                $g = [Drawing.Graphics]::FromImage($bitmap)
                try {
                    $area = if ($frame -eq 0) { $w.ClientRectangle } else { $clip }
                    $g.SetClip($area)
                    $paint = [Windows.Forms.PaintEventArgs]::new($g, $area)
                    $base.GetMethod('OnPaint', $flags).Invoke($w, @($paint.psobject.BaseObject))
                    $btn = $base.GetField('Btn', $flags).GetValue($w)
                    $pin = $base.GetField('Pin', $flags).GetValue($w)
                    if (!$btn.Contains([single]235, [single]32) -or $btn.IntersectsWith($pin)) { throw "$($spec.Name) mascot hit area" }
                    if ($base.GetField('zones', $flags).GetValue($w).Count -ne 1) { throw "$($spec.Name) missing pin after repaint" }
                } finally { $g.Dispose() }
            }
        }
        if ($type.GetField('animation', $flags).GetValue($w).Enabled) { throw "$($spec.Name) hidden animation running" }
    } finally {
        $bitmap.Dispose()
        $w.Dispose()
    }
}
Write-Host 'OK - Antigravity and Kimi widgets: moods, partial repaint, mascot hit area, pin, EN/ES'
