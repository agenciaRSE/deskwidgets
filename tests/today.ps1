param([string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$wpf = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\WPF'
$src = @(Get-ChildItem -LiteralPath "$root\src" -Filter '*.cs' | Where-Object { $_.Name -notlike '*_conflict_*' } | ForEach-Object {$_.FullName})
$src += (Join-Path $PSScriptRoot 'TodayTests.cs')
$out = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N') + '.dll')
try {
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:library /optimize+ /platform:anycpu /out:$out /r:System.dll /r:System.Core.dll /r:System.Xml.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll "/lib:$wpf" /r:UIAutomationClient.dll /r:UIAutomationTypes.dll /r:WindowsBase.dll $src
    if ($LASTEXITCODE) {throw 'Failed to build tests'}
    $asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($out))
    $save = [bool]$OutputDirectory
    if ($save) { [void][IO.Directory]::CreateDirectory($OutputDirectory) }
    try {
        $asm.GetType('TodayTests').GetMethod('Run').Invoke($null, @([string]$OutputDirectory, $save))
    } catch { Write-Output $_.Exception.GetBaseException().ToString(); throw }
} finally {
    if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out }
}
