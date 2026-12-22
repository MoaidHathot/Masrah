param(
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z]+(\.[0-9A-Za-z]+)*)?$')]
    [string] $Version,
    [string] $CompareLocalFeed
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$packages = Join-Path $root 'artifacts/packages'
$pending = [Collections.Generic.HashSet[string]]::new([string[]](Get-Content (Join-Path $PSScriptRoot 'package-ids.txt')))
# The previous release took 53 minutes from HTTP 201 to the last indexed archive.
$deadline = [DateTime]::UtcNow.AddMinutes(85)
$interval = 20

function Read-Contents([string] $Path) {
    $archive = [IO.Compression.ZipFile]::OpenRead($Path)
    try {
        foreach ($entry in $archive.Entries | Sort-Object FullName) {
            # NuGet repository signing changes the outer archive and adds this entry.
            if ($entry.FullName -eq '.signature.p7s') { continue }
            $stream = $entry.Open()
            try {
                $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream))
                "$hash $($entry.FullName)"
            } finally { $stream.Dispose() }
        }
    } finally { $archive.Dispose() }
}

while ($pending.Count -and [DateTime]::UtcNow -lt $deadline) {
    foreach ($id in @($pending)) {
        $name = "$id.$Version.nupkg"
        $local = Join-Path $packages $name
        $remote = if ($CompareLocalFeed) { Join-Path $CompareLocalFeed $name } else { [IO.Path]::GetTempFileName() }
        if ($CompareLocalFeed -and !(Test-Path -LiteralPath $remote)) {
            $key = $id.ToLowerInvariant()
            $v = $Version.ToLowerInvariant()
            $remote = Join-Path $CompareLocalFeed "$key/$v/$key.$v.nupkg"
        }
        try {
            if (!$CompareLocalFeed) {
                $key = $id.ToLowerInvariant()
                $v = $Version.ToLowerInvariant()
                $url = "https://api.nuget.org/v3-flatcontainer/$key/$v/$key.$v.nupkg"
                try {
                    $response = Invoke-WebRequest -Uri $url -TimeoutSec 20 -OutFile $remote -PassThru -SkipHttpErrorCheck
                } catch [System.Net.Http.HttpRequestException], [System.OperationCanceledException] {
                    Write-Warning "Waiting for $name to be reachable."
                    continue
                }
                if ($response.StatusCode -eq 404 -or $response.StatusCode -eq 429 -or $response.StatusCode -ge 500) { continue }
                if ($response.StatusCode -ne 200) { throw "Unexpected status $($response.StatusCode) for $name" }
            }
            $diff = Compare-Object -ReferenceObject @(Read-Contents $local) -DifferenceObject @(Read-Contents $remote) -CaseSensitive
            if ($diff) { throw "Published contents do not match the CI artifact: $name" }
            $pending.Remove($id) | Out-Null
            Write-Host "Verified $name"
        } finally {
            if (!$CompareLocalFeed) { Remove-Item -LiteralPath $remote -Force -ErrorAction SilentlyContinue }
        }
    }
    if ($pending.Count) {
        Write-Host "Awaiting $($pending.Count) package(s) on NuGet.org; rechecking in $interval seconds."
        Start-Sleep -Seconds $interval
        $interval = [Math]::Min(60, $interval * 2)
    }
}
if ($pending.Count) { throw "Not indexed within the verification window: $($pending -join ', ')" }
