[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Baseline,
    [string] $Current = (Join-Path $PSScriptRoot 'FrameProbe/bin/Release/net10.0'),
    [ValidateRange(1, 25)][int] $Runs = 5
)

# Each directory must contain the same FrameProbe driver beside the corresponding
# Playground build. Counterbalance order to reduce cold-cache and frequency bias.
$ErrorActionPreference = 'Stop'
$oldTiering = $env:DOTNET_TieredCompilation
try {
    $env:DOTNET_TieredCompilation = '0'
    $rows = foreach ($pair in 1..$Runs) {
        $order = if ($pair % 2) { 'Before', 'After' } else { 'After', 'Before' }
        foreach ($build in $order) {
            $dir = if ($build -eq 'Before') { $Baseline } else { $Current }
            $lines = & dotnet (Join-Path $dir 'FrameProbe.dll')
            if ($LASTEXITCODE) { throw "FrameProbe failed: $dir" }
            foreach ($line in $lines) {
                if ($line -notmatch '^(\S+)\s+median\s+([\d.,]+) us,\s+(\d+) UI bytes/frame,\s+(\d+) total') { throw "Unexpected probe output: $line" }
                [pscustomobject]@{Scene=$Matches[1]; Build=$build; Time=[double]$Matches[2].Replace(',', '.'); Alloc=[long]$Matches[3]; Bytes=[long]$Matches[4]}
            }
        }
    }
    $rows | Group-Object Scene | ForEach-Object {
        $a = @(($_.Group | Where-Object Build -eq 'Before').Time | Sort-Object)
        $b = @(($_.Group | Where-Object Build -eq 'After').Time | Sort-Object)
        if ($a.Count -ne $Runs -or $b.Count -ne $Runs) { throw "Missing sample for $($_.Name)" }
        $mid = [int][Math]::Floor($Runs / 2)
        $before = ($a[$mid] + $a[$Runs - 1 - $mid]) / 2
        $after = ($b[$mid] + $b[$Runs - 1 - $mid]) / 2
        [pscustomobject]@{
            Scene=$_.Name; BeforeUs=$before; AfterUs=$after; Percent=[Math]::Round(100*($after/$before - 1),2)
            Ranges="$($a[0])..$($a[-1]) / $($b[0])..$($b[-1])"
            Allocations=($_.Group.Alloc | Sort-Object -Unique) -join ','
            WireBytes=($_.Group.Bytes | Sort-Object -Unique) -join ','
        }
    }
} finally { $env:DOTNET_TieredCompilation = $oldTiering }
