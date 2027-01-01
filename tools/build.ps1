$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '..'
$out = Join-Path $root 'out'
dotnet publish (Join-Path $root 'key88.csproj') -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:EnableRuntimePackDownload=false -o $out
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
Copy-Item -LiteralPath (Join-Path $out 'key88.exe') -Destination (Join-Path $root 'key88.exe') -Force
