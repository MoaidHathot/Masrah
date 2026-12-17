param([Parameter(Mandatory)] [string] $Tag)

$ErrorActionPreference = 'Stop'
$props = Join-Path (Split-Path $PSScriptRoot -Parent) 'Directory.Build.props'
$declared = ([xml](Get-Content -Raw -LiteralPath $props)).Project.PropertyGroup.Version
if ($Tag -cnotmatch '\Av(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)(?:-[0-9A-Za-z]+(?:\.[0-9A-Za-z]+)*)?\z') {
    throw 'Use a release tag like v0.1.0 or v0.1.0-alpha.1.'
}
if ($Tag -cne "v$declared") { throw "Tag must match v$declared from Directory.Build.props." }
Write-Output $declared
