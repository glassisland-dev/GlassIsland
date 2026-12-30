# Installs GlassIsland for the current Windows user: no administrator rights, nothing is downloaded.
#   -Target   folder to install to
#   -NoStart  only copy the files; no start with Windows, not started now
param([string]$Target = (Join-Path $env:USERPROFILE 'GlassIsland'), [switch]$NoStart)
$ErrorActionPreference = 'Stop'

if (-not (Test-Path "$PSScriptRoot\bin\GlassIsland.exe")) { throw 'Khong thay bin\GlassIsland.exe. Hay giai nen ca tep zip truoc, hoac chay build.ps1 neu ban tai ma nguon.' }
if (-not [Environment]::Is64BitOperatingSystem) { throw 'GlassIsland can Windows 64-bit.' }
$net = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' -ErrorAction SilentlyContinue).Release
if (-not $net -or $net -lt 528040) { throw 'May chua co .NET Framework 4.8. Hay cap nhat Windows roi cai lai.' }
if ([Environment]::OSVersion.Version.Build -lt 22000) { 'Luu y: GlassIsland moi duoc thu tren Windows 11.' }

$Target = $Target.TrimEnd('\'); $exe = "$Target\bin\GlassIsland.exe"

# Close the running copy from that folder. Its guard puts the taskbar back and then ends on its own.
$mine = { Get-CimInstance Win32_Process -Filter "Name='GlassIsland.exe' OR Name='GlassStart.exe'" | Where-Object { $_.ExecutablePath -like "$Target\bin\*" } }
& $mine | Where-Object { $_.Name -eq 'GlassIsland.exe' -and $_.CommandLine -notmatch '--guard' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
$until = (Get-Date).AddSeconds(10); while ((& $mine) -and (Get-Date) -lt $until) { Start-Sleep -Milliseconds 200 }
if (& $mine) { throw 'Ban cu van dang chay. Bam chuot phai vao dao, chon Thoat GlassIsland, roi cai lai.' }

New-Item -ItemType Directory -Force "$Target\bin" | Out-Null
Copy-Item "$PSScriptRoot\bin\GlassIsland.exe", "$PSScriptRoot\bin\GlassStart.exe" "$Target\bin" -Force
# The files come from a downloaded zip and carry its "from the Internet" mark. The person installing has already been asked about that;
# without this Windows would ask again at every sign-in.
Get-ChildItem "$Target\bin\Glass*.exe" | Unblock-File
foreach ($f in 'uninstall.ps1', 'Go cai dat.cmd', 'Khoi phuc taskbar.cmd', 'LICENSE') { Copy-Item "$PSScriptRoot\$f" $Target -Force }
"Da chep vao: $Target"
if ($NoStart) { return }

Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name GlassIsland -Value "`"$exe`""
# Programs under Run wait in line after sign-in. A sign-in task of this user starts at once; the Run entry stays as a fallback and does nothing if it is already running.
$me = "$env:USERDOMAIN\$env:USERNAME"
try {
    $task = @{
        TaskName  = 'GlassIsland'
        Action    = New-ScheduledTaskAction -Execute "$Target\bin\GlassStart.exe"
        Trigger   = New-ScheduledTaskTrigger -AtLogOn -User $me
        Principal = New-ScheduledTaskPrincipal -UserId $me -LogonType Interactive -RunLevel Limited
        Settings  = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit 0 -Priority 2 -MultipleInstances IgnoreNew
    }
    Register-ScheduledTask @task -Description 'Starts GlassIsland at sign-in' -Force -ErrorAction Stop | Out-Null
    Start-ScheduledTask -TaskName GlassIsland
}
catch {
    'Khong tao duoc tac vu dang nhap (' + $_.Exception.Message.Trim() + '). GlassIsland van tu mo cung Windows, chi cham hon mot chut.'
    explorer.exe $exe
}
Start-Sleep -Seconds 3
if (Get-Process GlassIsland -ErrorAction SilentlyContinue) { 'Xong! Nhin len giua mep tren man hinh de thay dao.' } else { 'Da cai nhung chua thay GlassIsland chay. Xem tep bin\log.txt trong thu muc tren.' }
