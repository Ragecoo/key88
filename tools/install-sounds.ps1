# Salamander Grand Piano V3, Alexander Holm, CC BY 3.0
# https://freepats.zenvoid.org/Piano/acoustic-grand-piano.html#SalamanderGrandPiano
param([string]$Archive)
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '..\Sounds'
$null = New-Item -Path $root -ItemType Directory -Force
$name = 'SalamanderGrandPianoV3+20161209_44khz16bit.tar.xz'
if (-not $Archive) {
    $Archive = Join-Path $root $name
    if (-not (Test-Path -LiteralPath $Archive)) {
        $url = "https://freepats.zenvoid.org/Piano/SalamanderGrandPiano/$name"
        curl.exe --fail --location --retry 3 -C - --output "$Archive.part" $url
        if ($LASTEXITCODE -ne 0) { throw 'Download failed. Run again to resume.' }
        Move-Item -LiteralPath "$Archive.part" -Destination $Archive
    }
}
$expected = '58750EB1366761E187F71DDB9B932355EA894D28EC4331E74AB8ACB44C819936'
if ((Get-FileHash -LiteralPath $Archive -Algorithm SHA256).Hash -ne $expected) {
    throw 'Unexpected archive. Check the 44.1 kHz 16-bit FreePats download.'
}
$folder = 'SalamanderGrandPianoV3_44.1khz16bit'
tar.exe -xf $Archive -C $root "$folder/44.1khz16bit/*v[0-9]*.wav" "$folder/SalamanderGrandPianoV3.sfz"
if ($LASTEXITCODE -ne 0) { throw 'Unable to unpack the sound bank.' }
$files = Get-ChildItem -LiteralPath (Join-Path $root "$folder/44.1khz16bit") -Filter '*.wav'
if ($files.Count -lt 480) { throw 'Incomplete sound bank.' }
Write-Host "Installed $($files.Count) samples in $root"
