# Windows PowerShell, after build.ps1. All replacements use disposable test files.
$ErrorActionPreference = 'Stop'
$file = Join-Path (Split-Path $PSScriptRoot) 'DeskWidgets.dll'
$data = [IO.File]::ReadAllBytes($file)
$assembly = [Reflection.Assembly]::Load($data)
$type = $assembly.GetType('Updates')
$flags = [Reflection.BindingFlags]'Static,NonPublic'
$candidate = $type.GetMethod('Candidate', $flags)
$replace = $type.GetMethod('Replace', $flags)
$release = $assembly.CreateInstance('Updates+Release')
$current = $assembly.GetName().Version
if ($type.GetProperty('Enabled').GetValue($null, $null)) { throw 'Unexpected automatic updates' }
foreach ($tag in 'v1.0.0','v2.1','v3.0.1-rc1','v2.0.0/../','main',("v"+$current.ToString(3))) {
    $release.tag_name = $tag
    if ($candidate.Invoke($null, @($release,$current))) { throw "Accepted $tag" }
}
$release.tag_name = 'v9.0.0'
if (!$candidate.Invoke($null, @($release,$current))) { throw 'Rejected upgrade' }
$release.prerelease = $true
if ($candidate.Invoke($null, @($release,$current))) { throw 'Accepted prerelease' }
$release.prerelease = $false
$release.draft = $true
if ($candidate.Invoke($null, @($release,$current))) { throw 'Accepted draft' }
$asset = $assembly.CreateInstance('Updates+Asset')
$asset.size = $data.Length
$asset.digest = 'sha256:' + (Get-FileHash $file).Hash.ToLowerInvariant()
$dir = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($dir)
$target = Join-Path $dir 'DeskWidgets.dll'
try {
    [IO.File]::WriteAllText($target, 'original')
    $bad = $data.Clone()
    $bad[10] = $bad[10] -bxor 1
    foreach ($case in 'tampered','wrongVersion') {
        $bytes = $data
        $expected = $current
        if ($case -eq 'tampered') { $bytes = $bad } else { $expected = [Version]'9.0.0.0' }
        try {
            $replace.Invoke($null, @($dir.psobject.BaseObject, $bytes, $asset, $expected))
            throw "Accepted $case"
        } catch [IO.InvalidDataException] { }
        if ([IO.File]::ReadAllText($target) -ne 'original') { throw 'Damaged original' }
    }
    $replace.Invoke($null, @($dir.psobject.BaseObject, $data, $asset, $current))
    if ((Get-FileHash $target).Hash -ne (Get-FileHash $file).Hash) { throw 'Incorrect replacement' }
    [IO.File]::Replace("$target.previous", $target, "$target.failed")
    if ([IO.File]::ReadAllText($target) -ne 'original') { throw 'Failed rollback' }
    Write-Host "OK - $current release selection, integrity, replacement and rollback"
} finally {
    foreach ($path in $target, "$target.failed", "$target.previous") {
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    }
    [IO.Directory]::Delete($dir)
}
