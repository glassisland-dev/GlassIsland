# Removes GlassIsland and gives Windows its taskbar and touchpad gestures back. Deletes only files that GlassIsland put there.
param([string]$Target = (Join-Path $env:USERPROFILE 'GlassIsland'))
$ErrorActionPreference = 'Stop'
$Target = $Target.TrimEnd('\'); $exe = "$Target\bin\GlassIsland.exe"
if (-not (Test-Path $exe)) { throw "Khong thay GlassIsland trong $Target" }

# Only the entries that point to this folder.
$task = Get-ScheduledTask -TaskName GlassIsland -ErrorAction SilentlyContinue
if ($task -and $task.Actions[0].Execute -like "$Target\bin\*") { Unregister-ScheduledTask -TaskName GlassIsland -Confirm:$false }
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if ((Get-ItemProperty $run -ErrorAction SilentlyContinue).GlassIsland -like "*$Target\bin\*") { Remove-ItemProperty $run -Name GlassIsland }

$mine = { Get-CimInstance Win32_Process -Filter "Name='GlassIsland.exe' OR Name='GlassStart.exe'" | Where-Object { $_.ExecutablePath -like "$Target\bin\*" } }
& $mine | Where-Object { $_.Name -eq 'GlassIsland.exe' -and $_.CommandLine -notmatch '--guard' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
$until = (Get-Date).AddSeconds(10); while ((& $mine) -and (Get-Date) -lt $until) { Start-Sleep -Milliseconds 200 }

# Taskbar and swipe settings as they were before GlassIsland.
$i = New-Object Diagnostics.ProcessStartInfo $exe, '--restore'; $i.UseShellExecute = $false
[Diagnostics.Process]::Start($i).WaitForExit(8000) | Out-Null

foreach ($f in 'GlassIsland.exe', 'GlassStart.exe', 'settings.ini', 'log.txt', 'check.txt', 'taskbar.state', 'swipe.state', 'swipe4.state') { Remove-Item "$Target\bin\$f" -Force -ErrorAction SilentlyContinue }
foreach ($f in 'uninstall.ps1', 'Go cai dat.cmd', 'Khoi phuc taskbar.cmd', 'LICENSE') { Remove-Item "$Target\$f" -Force -ErrorAction SilentlyContinue }
foreach ($d in "$Target\bin", $Target) { if ((Test-Path $d) -and -not (Get-ChildItem $d -Force)) { Remove-Item $d } }
if (Test-Path $exe) { throw 'Chua xoa duoc GlassIsland.exe, co the no van dang chay.' }
'Da go GlassIsland. Taskbar va cu chi touchpad cua Windows da tro lai nhu cu.'
if (Test-Path $Target) { "Thu muc $Target van con tep khac khong thuoc GlassIsland nen duoc giu lai." }
