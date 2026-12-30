# Builds GlassIsland.exe with the C# compiler from the installed .NET SDK against the
# .NET Framework 4.8 that ships with Windows. Downloads nothing.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$sdk = Get-ChildItem 'C:\Program Files\dotnet\sdk' -Directory | Where-Object { Test-Path "$($_.FullName)\Roslyn\bincore\csc.dll" } | Sort-Object { [version]($_.Name -replace '-.*') } | Select-Object -Last 1
if (-not $sdk) { throw 'Khong tim thay .NET SDK' }
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$refs = 'mscorlib', 'System', 'System.Core', 'System.Drawing', 'System.Windows.Forms', 'System.Management', 'System.Xaml', 'Microsoft.CSharp',
    'System.Runtime', 'System.Threading.Tasks', 'System.IO', 'System.Runtime.InteropServices.WindowsRuntime' | ForEach-Object { "/r:$fw\$_.dll" }
$refs += 'WindowsBase', 'PresentationCore', 'PresentationFramework' | ForEach-Object { "/r:$fw\WPF\$_.dll" }
$refs += 'Windows.Foundation', 'Windows.Media', 'Windows.Storage', 'Windows.Devices', 'Windows.Networking', 'Windows.UI', 'Windows.Data', 'Windows.ApplicationModel' | ForEach-Object { "/r:C:\Windows\System32\WinMetadata\$_.winmd" }
New-Item -ItemType Directory -Force "$root\bin" | Out-Null
& dotnet "$($sdk.FullName)\Roslyn\bincore\csc.dll" /nologo /noconfig /nostdlib /target:winexe /platform:x64 /optimize+ /langversion:latest /nowarn:1701,1702 `
    "/win32manifest:$root\app.manifest" "/out:$root\bin\GlassIsland.exe" $refs (Get-ChildItem "$root\src\*.cs" | ForEach-Object FullName)
if ($LASTEXITCODE -ne 0) { throw "Build loi ($LASTEXITCODE)" }
& dotnet "$($sdk.FullName)\Roslyn\bincore\csc.dll" /nologo /noconfig /nostdlib /target:winexe /platform:x64 /optimize+ /langversion:latest `
    "/win32manifest:$root\app.manifest" "/out:$root\bin\GlassStart.exe" "/r:$fw\mscorlib.dll" "$root\starter\Starter.cs" "$root\src\Version.cs"
if ($LASTEXITCODE -ne 0) { throw "Build GlassStart loi ($LASTEXITCODE)" }
"OK: $root\bin\GlassIsland.exe ($([math]::Round((Get-Item "$root\bin\GlassIsland.exe").Length/1KB)) KB)"
