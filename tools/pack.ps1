[CmdletBinding()]
param(
    [ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z]+(\.[0-9A-Za-z]+)*)?$')]
    [string] $Version,
    [string] $OutputDirectory
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (!$Version) { $Version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version }
if (!$OutputDirectory) { $OutputDirectory = Join-Path $root 'artifacts/packages' }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
Push-Location $root
try {
    & dotnet pack Masrah.slnx -c Release "-p:Version=$Version" --output $OutputDirectory --nologo
    if ($LASTEXITCODE) { throw 'Packing Masrah failed.' }
    $expected = @(Get-Content (Join-Path $PSScriptRoot 'package-ids.txt'))
    $actual = @(Get-ChildItem -LiteralPath $OutputDirectory -Filter "*.$Version.nupkg" -File)
    if ($actual.Count -ne $expected.Count) { throw "Expected $($expected.Count) packages for $Version, found $($actual.Count). Use an empty output directory." }
    foreach ($id in $expected) {
        $file = Join-Path $OutputDirectory "$id.$Version.nupkg"
        if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing $file" }
    }
    Write-Host "dnx --source `"$OutputDirectory`" Masrah.Playground@$Version -- soundings"
} finally { Pop-Location }
