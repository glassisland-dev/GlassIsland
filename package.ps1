# Builds the program and packs the zip for the Releases page into build\.
param([string]$Version = '1.0.1')
$ErrorActionPreference = 'Stop'; $r = $PSScriptRoot
& "$r\build.ps1"
$t = "$r\build\GlassIsland-$Version"; if (Test-Path $t) { Remove-Item $t -Recurse -Force }
New-Item -ItemType Directory -Force "$t\bin" | Out-Null
Copy-Item "$r\bin\GlassIsland.exe", "$r\bin\GlassStart.exe" "$t\bin"
Copy-Item "$r\install.ps1", "$r\uninstall.ps1", "$r\Cai dat.cmd", "$r\Go cai dat.cmd", "$r\Khoi phuc taskbar.cmd", "$r\LICENSE", "$r\README.md" $t
Remove-Item "$t.zip" -Force -ErrorAction SilentlyContinue
Compress-Archive $t "$t.zip"
"{0}  {1}" -f (Get-FileHash "$t.zip").Hash.ToLower(), (Split-Path "$t.zip" -Leaf) | Tee-Object "$r\build\SHA256SUMS.txt"