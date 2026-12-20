# Windows 11 companion. This only builds a package. It does not install it,
# grant trust to certificates, enable developer mode or modify the taskbar.
[CmdletBinding()]
param(
    [ValidateSet('x64','arm64')][string]$Architecture,
    [ValidateSet('en','es')][string]$Language,
    [string]$MakeAppx,
    [string]$Publisher = 'CN=DeskWidgets',
    [switch]$LocalTest
)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'DeskWidgets.Provider.csproj'
$hostArch = if ($env:PROCESSOR_ARCHITEW6432) { $env:PROCESSOR_ARCHITEW6432 } else { $env:PROCESSOR_ARCHITECTURE }
$hostArch = if ($hostArch -eq 'ARM64') { 'arm64' } else { 'x64' }
if (!$Architecture) { $Architecture = $hostArch }
if (!$Language) { $Language = if ((Get-UICulture).TwoLetterISOLanguageName -in 'es','ca','gl','eu') { 'es' } else { 'en' } }
if ($LocalTest -and $Publisher -ne 'CN=DeskWidgets') { throw 'Do not use a signing identity for -LocalTest.' }
$doc = [xml][IO.File]::ReadAllText((Join-Path $PSScriptRoot 'AppxManifest.xml'))
$config = [xml][IO.File]::ReadAllText($project)
$version = $config.Project.PropertyGroup.Version
$id = $doc.Package.Identity
$id.SetAttribute('Version', "$version.0")
$id.SetAttribute('ProcessorArchitecture', $Architecture)
$id.SetAttribute('Publisher', $Publisher)
if ($LocalTest) {
    $id.SetAttribute('Publisher', 'CN=DeskWidgets, OID.2.25.311729368913984317654407730594956997722=1')
}
if ($Language -eq 'es') {
    $doc.Package.Properties.DisplayName = 'DeskWidgets para Windows'
    $doc.Package.Resources.Resource.SetAttribute('Language','es-ES')
    $names = @{
        TodayMail = @('Correo','Mensajes sin leer por cuenta','Ejemplo de recuentos de correo')
        TodaySessions = @('Sesiones','Actividad local de Codex y Claude','Ejemplo de sesiones de trabajo')
        TodayNews = @('Noticias','Titulares de tus temas y fuentes RSS','Ejemplo de titulares')
    }
    foreach ($item in $doc.SelectNodes("//*[local-name()='Definition']")) {
        $labels = $names[$item.Id]
        $item.SetAttribute('DisplayName', "Hoy $([char]183) " + $labels[0])
        $item.SetAttribute('Description', $labels[1])
        $item.ThemeResources.Screenshots.Screenshot.SetAttribute('DisplayAltText', $labels[2])
    }
    $doc.SelectSingleNode("//*[local-name()='VisualElements']").SetAttribute('Description','DeskWidgets para Windows')
}

# A fresh directory for each publish prevents old or local files from getting
# into the package. 'out' is excluded from the project and source control.
$out = Join-Path $PSScriptRoot 'out'
$folder = Join-Path $out ([Guid]::NewGuid().ToString('N'))
$stage = Join-Path $folder 'publish'
$null = New-Item -ItemType Directory -Path $stage
$flavor = if ($LocalTest) { 'local' } else { 'signable' }
$file = Join-Path $out "DeskWidgets.Windows-$version-$Architecture-$Language-$flavor.msix"
& dotnet publish $project -c Release -r "win-$Architecture" --no-self-contained -o $stage --nologo
if ($LASTEXITCODE) { throw 'Could not build the provider. Install the .NET 8 SDK and retry.' }
if (!$MakeAppx) {
    $nuget = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget\packages' }
    $sdk = Join-Path $nuget 'microsoft.windows.sdk.buildtools'
    $MakeAppx = Get-ChildItem -LiteralPath $sdk -Filter makeappx.exe -Recurse -File |
        Where-Object { $_.Directory.Name -eq $hostArch } |
        Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (!$MakeAppx -or !(Test-Path -LiteralPath $MakeAppx -PathType Leaf)) { throw 'Supply the Windows SDK MakeAppx.exe with -MakeAppx.' }
$doc.Save((Join-Path $stage 'AppxManifest.xml'))
$assets = Join-Path $stage 'Assets'
$public = Join-Path $stage 'Public'
$null = New-Item -ItemType Directory -Path $assets,$public
foreach ($image in 'Small.png','Large.png','Store.png') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot "Assets\$image") -Destination $assets
}
Copy-Item -LiteralPath (Join-Path $assets 'Store.png') -Destination $public
foreach ($kind in 'TodayMail','TodaySessions','TodayNews') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot "Assets\$Language\$kind.png") -Destination $assets
}
$msix = Join-Path $folder 'DeskWidgets.msix'
& $MakeAppx pack /o /d $stage /p $msix
if ($LASTEXITCODE -ne 0) { throw 'MSIX validation failed.' }
Copy-Item -LiteralPath $msix -Destination $file -Force
Write-Host "MSIX -> $file"
Write-Host ('SHA256 ' + (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash)
