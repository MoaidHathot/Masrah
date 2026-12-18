[CmdletBinding()]
param(
    [ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z]+(\.[0-9A-Za-z]+)*)?$')]
    [string] $Version,
    [string] $Feed
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (!$Version) { $Version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version }
if (!$Feed) { $Feed = Join-Path $root 'artifacts/packages' }
$Feed = (Resolve-Path -LiteralPath $Feed).Path
$temp = Join-Path $root "artifacts/smoke/$([Guid]::NewGuid().ToString('N'))"
$tool = Join-Path $temp 'tool'
$oldFeed = $env:MASRAH_SMOKE_FEED
$oldDeps = $env:MASRAH_SMOKE_DEPS
Push-Location $root
try {
    foreach ($id in 'Masrah', 'Masrah.Imaging.Stb', 'Masrah.Testing', 'Masrah.Playground') {
        $file = Join-Path $Feed "$id.$Version.nupkg"
        $zip = [IO.Compression.ZipFile]::OpenRead($file)
        try {
            $reader = [IO.StreamReader]::new($zip.GetEntry("$id.nuspec").Open())
            try { [xml] $xml = $reader.ReadToEnd() } finally { $reader.Dispose() }
            $meta = $xml.package.metadata
            if ($meta.id -cne $id -or $meta.version -cne $Version) { throw "Invalid identity: $file" }
            if (!$zip.GetEntry('README.md') -or !$zip.GetEntry('LICENSE')) { throw "Missing package docs: $id" }
            if ($id -eq 'Masrah.Playground') {
                if (!$zip.GetEntry('tools/net10.0/any/Masrah.dll') -or !$zip.GetEntry('tools/net10.0/any/DotnetToolSettings.xml')) {
                    throw 'Incomplete playground tool'
                }
            } elseif (!$zip.GetEntry("lib/net10.0/$id.dll")) { throw "Missing assembly: $id" }
            if ($id -eq 'Masrah' -and $xml.SelectNodes("//*[local-name()='dependency']").Count -ne 0) { throw 'Core has runtime package dependencies.' }
        } finally { $zip.Dispose() }
        Write-Host "Validated $id $Version"
    }
    & dotnet tool install Masrah.Playground --version $Version --tool-path $tool --source $Feed --no-http-cache
    if ($LASTEXITCODE) { throw 'Tool installation failed.' }
    $exe = Join-Path $tool $(if ($IsWindows) { 'masrah.exe' } else { 'masrah' })
    $list = & $exe --list
    if ($LASTEXITCODE -or @($list).Count -ne 15 -or $list[0] -notmatch '^soundings\s') { throw 'Unexpected gallery contents.' }
    $prism = & $exe prism --level 8 --snapshot --ascii --plain
    if ($LASTEXITCODE -or ($prism -join "`n") -notmatch 'Supernova') { throw 'Prism Relay failed to render.' }
    $acre = & $exe acre --view tunnel --snapshot --ascii --plain
    if ($LASTEXITCODE -or ($acre -join "`n") -notmatch "TEMPLARS' TUNNEL") { throw 'Acre failed to render.' }
    $hero = & $exe --snapshot --width 120 --height 40 --ascii --plain --night --rain
    if ($LASTEXITCODE -or ($hero -join "`n") -notmatch 'PUGET SOUND.*RAIN') { throw 'Soundings failed to render.' }
    $source = & $exe soundings --show-code --snapshot --ascii --plain
    if ($LASTEXITCODE -or ($source -join "`n") -notmatch 'Soundings.cs') { throw 'Missing Soundings source.' }
    $shot = & $exe train --snapshot --width 120 --height 40 --ascii --plain
    if ($LASTEXITCODE -or ($shot -join "`n") -notmatch 'ELLIOTT BAY') { throw 'Train failed to render.' }
    $code = & $exe widgets --show-code --snapshot --ascii --plain
    if ($LASTEXITCODE -or ($code -join "`n") -notmatch 'Controls.cs') { throw 'Embedded C# source unavailable.' }
    # A .NET app with no project references exercises all three packages, including
    # the optional external decoder. Isolate package restores from earlier builds.
    $env:MASRAH_SMOKE_FEED = $Feed
    $env:MASRAH_SMOKE_DEPS = (& dotnet nuget locals global-packages --list --force-english-output) -replace '^global-packages:\s*',''
    $config = Join-Path $root 'tools/package-test.config'
    & dotnet run --project tests/PackageSmoke -c Release "-p:MasrahVersion=$Version" "-p:RestoreConfigFile=$config" "-p:RestorePackagesPath=$temp/packages"
    if ($LASTEXITCODE) { throw 'Packaged-library consumer failed.' }
    Write-Host 'Local tool and package smoke checks passed.'
} finally {
    $env:MASRAH_SMOKE_FEED = $oldFeed
    $env:MASRAH_SMOKE_DEPS = $oldDeps
    Pop-Location
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Recurse -Force }
}
