param([string[]]$Targets = @('win-x64', 'linux-arm64'))
$ErrorActionPreference = 'Stop'
foreach ($rid in $Targets) {
    $out = Join-Path $PSScriptRoot "dist\$rid"
    if (Test-Path $out) { Remove-Item $out -Recurse -Force }
    $single = if ($rid -eq 'linux-arm64') { 'true' } else { 'false' }
    dotnet publish (Join-Path $PSScriptRoot 'src') -c Release -r $rid --self-contained `
        -p:PublishSingleFile=$single -p:IncludeNativeLibrariesForSelfExtract=$single -p:DebugType=none -o $out
    if ($LASTEXITCODE -ne 0) { throw "Publish failed for $rid" }
    Remove-Item (Join-Path $out '*.pdb')

    if ($rid -eq 'linux-arm64') {
        Copy-Item (Join-Path $PSScriptRoot 'add-to-menu.sh'), (Join-Path $PSScriptRoot 'uninstall.sh'), (Join-Path $PSScriptRoot 'update.sh'), (Join-Path $PSScriptRoot 'src\Assets\icon.png') $out
        & "$env:SystemRoot\System32\tar.exe" -czf (Join-Path $PSScriptRoot 'dist\Reframed-linux-arm64.tar.gz') -C $out .
        if ($LASTEXITCODE -ne 0) { throw 'Packaging failed' }
    }
}
