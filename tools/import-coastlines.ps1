# Regenerate the embedded, public-domain Natural Earth 1:110m land polygons.
# https://www.naturalearthdata.com/about/terms-of-use/
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$file = Join-Path $root 'artifacts/land-110m.json'
New-Item -ItemType Directory -Force (Split-Path $file) | Out-Null
$revision = 'ca96624a56bd078437bca8184e78163e5039ad19'
Invoke-WebRequest "https://raw.githubusercontent.com/nvkelso/natural-earth-vector/$revision/geojson/ne_110m_land.geojson" -OutFile $file
if ((Get-FileHash $file).Hash -ne '9E0729EE253CA7D7A5C4AE9395FB1902264C5377C52E224D13DD85010E2835D9') { throw 'Unexpected source data' }
$data = (Get-Content -Raw $file | ConvertFrom-Json -Depth 30).features
$writer = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $root 'src/Masrah.Charts/land.bin')))
try {
    foreach ($feature in $data) {
        if ($feature.geometry.type -ne 'Polygon') { throw 'Expected land polygons' }
        $exterior = $true
        foreach ($ring in $feature.geometry.coordinates) {
            $writer.Write([int16]$(if ($exterior) { $ring.Count } else { -$ring.Count }))
            foreach ($point in $ring) {
                $writer.Write([int16]($point[0] * 100))
                $writer.Write([int16]($point[1] * 100))
            }
            $exterior = $false
        }
    }
    $writer.Write([int16]0)
} finally { $writer.Dispose() }
