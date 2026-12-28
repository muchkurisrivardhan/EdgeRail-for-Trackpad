# Builds the unsigned Microsoft Store packages: packaging\build.ps1, then upload out\*.msix. See STORE.md.
param([ValidateSet('x64', 'arm64')][string[]]$Arch = @('x64', 'arm64'))
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'out'
$version = ([xml](Get-Content "$root\EdgeRail.csproj" -Raw)).Project.PropertyGroup.Version + '.0'
$tool = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'arm64' } else { 'x64' }
$makeappx = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\$tool\makeappx.exe" | Sort-Object { [version]$_.Directory.Parent.Name } | Select-Object -Last 1
if (-not $makeappx) { throw 'makeappx.exe was not found. Install the Windows SDK.' }
New-Item -ItemType Directory -Force $out | Out-Null

foreach ($a in $Arch) {
    $stage = "$out\stage-$a"
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    dotnet publish "$root\EdgeRail.csproj" -c Release -r "win-$a" --self-contained -p:DebugType=none -o $stage -v q --nologo
    if ($LASTEXITCODE) { throw 'dotnet publish failed' }
    Copy-Item "$PSScriptRoot\Images" $stage -Recurse

    $manifest = New-Object xml
    $manifest.Load("$PSScriptRoot\AppxManifest.xml")
    $manifest.Package.Identity.SetAttribute('Version', $version)
    $manifest.Package.Identity.SetAttribute('ProcessorArchitecture', $a)
    $manifest.Save("$stage\AppxManifest.xml")

    $package = "$out\EdgeRail-$version-$a.msix"
    & $makeappx pack /d $stage /p $package /o | Select-Object -Last 3
    if ($LASTEXITCODE) { throw 'makeappx failed' }
    if ($manifest.Package.Identity.Name -like '*PLACEHOLDER*') { Write-Warning "$package has placeholder names, so the Store will refuse it. See step 3 of STORE.md." }
}
