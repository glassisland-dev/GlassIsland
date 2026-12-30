# Builds Film.exe, the maker of the guide video, from the program's own source plus Film.cs.
$ErrorActionPreference = 'Stop'; $r = Split-Path (Split-Path $PSScriptRoot); $out = "$r\build\film"; New-Item -ItemType Directory -Force $out | Out-Null
$sdk = Get-ChildItem 'C:\Program Files\dotnet\sdk' -Directory | Where-Object { Test-Path "$($_.FullName)\Roslyn\bincore\csc.dll" } | Sort-Object { [version]($_.Name -replace '-.*') } | Select-Object -Last 1
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$refs = 'mscorlib', 'System', 'System.Core', 'System.Drawing', 'System.Windows.Forms', 'System.Management', 'System.Xaml', 'Microsoft.CSharp', 'System.Runtime', 'System.Threading.Tasks', 'System.IO', 'System.Runtime.InteropServices.WindowsRuntime' | ForEach-Object { "/r:$fw\$_.dll" }
$refs += 'WindowsBase', 'PresentationCore', 'PresentationFramework' | ForEach-Object { "/r:$fw\WPF\$_.dll" }
$refs += 'Windows.Foundation', 'Windows.Graphics', 'Windows.Media', 'Windows.Storage', 'Windows.Devices', 'Windows.Networking', 'Windows.UI', 'Windows.Data', 'Windows.ApplicationModel' | ForEach-Object { "/r:C:\Windows\System32\WinMetadata\$_.winmd" }
& dotnet "$($sdk.FullName)\Roslyn\bincore\csc.dll" /nologo /noconfig /nostdlib /target:winexe /platform:x64 /optimize+ /langversion:latest /nowarn:1701,1702 /main:GlassIsland.Film "/win32manifest:$r\app.manifest" "/out:$out\Film.exe" $refs (Get-ChildItem "$r\src\*.cs" | ForEach-Object FullName) "$PSScriptRoot\Film.cs"
if ($LASTEXITCODE -ne 0) { throw "Build Film loi ($LASTEXITCODE)" }
"OK: $out\Film.exe"