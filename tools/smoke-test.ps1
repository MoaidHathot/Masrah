[CmdletBinding()]
param(
    [ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z]+(\.[0-9A-Za-z]+)*)?$')]
    [string] $Version,
    [string] $Feed,
    [string] $Scratch
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (!$Version) { $Version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version }
if (!$Feed) { $Feed = Join-Path $root 'artifacts/packages' }
$Feed = (Resolve-Path -LiteralPath $Feed).Path
if (!$Scratch) { $Scratch = Join-Path $root 'artifacts/smoke' }
$temp = Join-Path ([IO.Path]::GetFullPath($Scratch)) ([Guid]::NewGuid().ToString('N'))
$tool = Join-Path $temp 'tool'
$oldFeed = $env:MASRAH_SMOKE_FEED
$oldDeps = $env:MASRAH_SMOKE_DEPS
Push-Location $root
try {
    foreach ($id in Get-Content (Join-Path $PSScriptRoot 'package-ids.txt')) {
        $file = Join-Path $Feed "$id.$Version.nupkg"
        $zip = [IO.Compression.ZipFile]::OpenRead($file)
        try {
            $reader = [IO.StreamReader]::new($zip.GetEntry("$id.nuspec").Open())
            try { [xml] $xml = $reader.ReadToEnd() } finally { $reader.Dispose() }
            $meta = $xml.package.metadata
            if ($meta.id -cne $id -or $meta.version -cne $Version) { throw "Invalid identity: $file" }
            $retired = 'Masrah.Elm','Masrah.Reactive','Masrah.Automation','Masrah.Export','Masrah.Documents','Masrah.Clipboard'
            foreach ($dep in $xml.SelectNodes("//*[local-name()='dependency']")) {
                if ($dep.id -in $retired) { throw "$id depends on retired package $($dep.id)" }
            }
            foreach ($old in $retired) {
                if ($zip.GetEntry("tools/net10.0/any/$old.dll")) { throw "Stale $old in $id" }
            }
            if (!$zip.GetEntry('README.md') -or !$zip.GetEntry('LICENSE')) { throw "Missing package docs: $id" }
            if ($id -in 'Masrah.Playground','Masrah.DevTools','Masrah.Pulse') {
                if (!$zip.GetEntry('tools/net10.0/any/Masrah.dll') -or !$zip.GetEntry('tools/net10.0/any/DotnetToolSettings.xml')) {
                    throw "Incomplete tool: $id"
                }
            } elseif ($id -eq 'Masrah.Analyzers') {
                if (!$zip.GetEntry('analyzers/dotnet/cs/Masrah.Analyzers.dll')) { throw 'Missing compiler analyzer' }
            } elseif ($id -eq 'Masrah.Templates') {
                if (@($zip.Entries | Where-Object FullName -Match 'template.json$').Count -ne 6) { throw 'Expected six templates.' }
            } elseif (!$zip.GetEntry("lib/net10.0/$id.dll")) { throw "Missing assembly: $id" }
            if ($id -eq 'Masrah' -and $xml.SelectNodes("//*[local-name()='dependency']").Count -ne 0) { throw 'Core has runtime package dependencies.' }
        } finally { $zip.Dispose() }
        Write-Host "Validated $id $Version"
    }
    & dotnet tool install Masrah.Playground --version $Version --tool-path $tool --source $Feed --no-http-cache
    if ($LASTEXITCODE) { throw 'Tool installation failed.' }
    $exe = Join-Path $tool $(if ($IsWindows) { 'masrah.exe' } else { 'masrah' })
    foreach ($item in @(@('Masrah.Pulse','pulse','PULSE'), @('Masrah.DevTools','masrah-devtools','DEVTOOLS'))) {
        & dotnet tool install $item[0] --version $Version --tool-path $tool --source $Feed --no-http-cache
        if ($LASTEXITCODE) { throw "Tool installation failed: $($item[0])" }
        $app = Join-Path $tool ($item[1] + $(if ($IsWindows) { '.exe' } else { '' }))
        $screen = & $app --snapshot
        if ($LASTEXITCODE -or ($screen -join "`n") -notmatch $item[2]) { throw "Snapshot failed: $app" }
    }
    $list = & $exe --list
    if ($LASTEXITCODE -or @($list).Count -ne 33 -or $list[0] -notmatch '^soundings\s') { throw 'Unexpected gallery contents.' }
    $desk = & $exe desk --snapshot --plain --width 120 --height 40
    if ($LASTEXITCODE -or ($desk -join "`n") -notmatch 'Collect sample') { throw 'Field Desk failed to render.' }
    $turntable = & $exe turntable --ascii --plain --tree
    if ($LASTEXITCODE -or ($turntable -join "`n") -notmatch 'Image#mesh') { throw 'Missing viewer semantics.' }
    $review = & $exe patchwork --snapshot --plain --ascii
    if ($LASTEXITCODE -or ($review -join "`n") -notmatch 'feature/preview') { throw 'Patchwork failed to render.' }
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
    # A .NET app with no project references exercises all library packages, including
    # the optional external decoder. Isolate package restores from earlier builds.
    $env:MASRAH_SMOKE_FEED = $Feed
    $env:MASRAH_SMOKE_DEPS = (& dotnet nuget locals global-packages --list --force-english-output) -replace '^global-packages:\s*',''
    $config = Join-Path $root 'tools/package-test.config'
    $consumer = Join-Path $temp 'consumer'
    New-Item -ItemType Directory -Path $consumer | Out-Null
    Copy-Item -LiteralPath 'Directory.Build.props','tests/PackageSmoke/PackageSmoke.csproj','tests/PackageSmoke/Program.cs' -Destination $consumer
    & dotnet run --project $consumer -c Release "-p:MasrahVersion=$Version" "-p:RestoreConfigFile=$config" "-p:RestorePackagesPath=$temp/packages"
    if ($LASTEXITCODE) { throw 'Packaged-library consumer failed.' }
    $analysis = & dotnet build $consumer -c Release --no-restore "-p:MasrahVersion=$Version" "-p:RestorePackagesPath=$temp/packages" '-p:DefineConstants=CHECK_ANALYZER' 2>&1
    if (!$LASTEXITCODE -or ($analysis -join "`n") -notmatch 'MAS002') { throw "Analyzer smoke test failed: $analysis" }
    Write-Host 'Packaged analyzer detected the intentional duplicate control ID.'
    $hive = Join-Path $temp 'hive'
    & dotnet new install (Join-Path $Feed "Masrah.Templates.$Version.nupkg") --debug:custom-hive $hive
    if ($LASTEXITCODE) { throw 'Template installation failed.' }
    foreach ($name in 'masrah', 'masrah-app', 'masrah-dashboard', 'masrah-animation', 'masrah-cli', 'masrah-game') {
        $project = Join-Path $temp $name
        & dotnet new $name --name HelloStage --output $project --debug:custom-hive $hive
        if ($LASTEXITCODE) { throw "Could not generate $name" }
        & dotnet run --project $project -c Release "-p:RestoreConfigFile=$config" "-p:RestorePackagesPath=$temp/packages" -- --test
        if ($LASTEXITCODE) { throw "Failed to run $name" }
    }
    $generated = Join-Path $temp 'studio'
    New-Item -ItemType Directory -Path $generated | Out-Null
    & $exe studio --export (Join-Path $generated 'Program.cs')
    if ($LASTEXITCODE) { throw 'Studio source export failed.' }
    $projectFile = Join-Path $generated 'Scene.csproj'
    Set-Content -LiteralPath $projectFile -Value "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType></PropertyGroup><ItemGroup><PackageReference Include='Masrah.Creative' Version='[$Version]' /></ItemGroup></Project>" -NoNewline
    $rendered = & dotnet run --project $projectFile -c Release "-p:RestoreConfigFile=$config" "-p:RestorePackagesPath=$temp/packages"
    if ($LASTEXITCODE -or !$rendered) { throw 'Generated Studio program failed.' }
    Write-Host 'Generated animation built and ran against the packaged library.'
    Write-Host 'Local tool and package smoke checks passed.'
} finally {
    $env:MASRAH_SMOKE_FEED = $oldFeed
    $env:MASRAH_SMOKE_DEPS = $oldDeps
    Pop-Location
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Recurse -Force }
}
