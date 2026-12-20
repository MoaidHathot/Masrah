[CmdletBinding()]
param([string] $Output, [switch] $SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
Push-Location $root
try {
    if (!$Output) { $Output = Join-Path $root 'artifacts/webstage' }
    $Output = [IO.Path]::GetFullPath($Output)
    $www = Join-Path $Output 'wwwroot'
    if (!$SkipBuild) {
        dotnet build Masrah.slnx -c Release --nologo -v:q
        if ($LASTEXITCODE) { throw 'Build the reference assemblies first.' }
    }
    dotnet publish examples/WebStage -c Release -o $Output -v:q
    if ($LASTEXITCODE) { throw 'WebStage publish failed.' }
    $worker = Join-Path $root 'artifacts/codelab'
    dotnet publish examples/CodeLab -c Release -o $worker -v:q
    if ($LASTEXITCODE) { throw 'C# worker publish failed.' }
    $lab = New-Item -ItemType Directory -Force (Join-Path $www 'lab')
    Copy-Item "$worker/wwwroot/*" $lab.FullName -Recurse -Force
    $version = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version
    $html = Join-Path $www 'index.html'
    [IO.File]::WriteAllText($html, [IO.File]::ReadAllText($html).Replace('<body>',"<body data-site=`"$version`">"))
    # The changed entry point must not be shadowed by a stale compressed copy.
    Remove-Item "$html.br", "$html.gz" -ErrorAction SilentlyContinue
    dotnet run --project tools/ApiIndex -c Release -- "$www/catalog.json"
    if ($LASTEXITCODE) { throw 'API catalog failed.' }
    dotnet run --project tools/FrameProbe -c Release -- --report "$www/performance.json"
    if ($LASTEXITCODE) { throw 'Benchmark report failed.' }
    Write-Host "Static site: $www"
} finally { Pop-Location }
