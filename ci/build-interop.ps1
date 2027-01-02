# Reference-only build on a temporary Windows runner.
$ErrorActionPreference = 'Stop'
$folder = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString())
New-Item -ItemType Directory -Path $folder | Out-Null
$package = Join-Path $folder 'interop.zip'
$uri = 'https://api.nuget.org/v3-flatcontainer/solidworks.interop.sldworks/32.1.0/solidworks.interop.sldworks.32.1.0.nupkg'
Invoke-WebRequest -Uri $uri -OutFile $package -UseBasicParsing
$expected = 'B5EAEA9758A3C0923BA92B73565D3201E7BCA945DD2E9CFE24462DA3C2365A1E'
if ((Get-FileHash -Algorithm SHA256 -LiteralPath $package).Hash -ne $expected) {
    throw 'Unexpected interop package. Review the source before changing the digest.'
}
Expand-Archive -LiteralPath $package -DestinationPath (Join-Path $folder 'ref')
& "$PSScriptRoot/../solidworks-mcp/build.ps1" -SwDir (Join-Path $folder 'ref/lib/netstandard2.0')
