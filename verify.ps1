# Build, gesture checks and rendered previews (made-up content, never the real screen).
$r = $PSScriptRoot; $o = "$r\shots"
& powershell -NoProfile -ExecutionPolicy Bypass -File "$r\build.ps1"
if ($LASTEXITCODE -ne 0) { exit 1 }
Remove-Item "$o\error.txt", "$r\bin\check.txt", "$o\frames.txt" -ErrorAction SilentlyContinue
$c = Start-Process "$r\bin\GlassIsland.exe" '--check' -PassThru
$s = Start-Process "$r\bin\GlassIsland.exe" "--shots `"$o`"" -PassThru
if (-not $s.WaitForExit(60000)) { $s.Kill(); 'qua gio' }
$c.WaitForExit(3000) | Out-Null
Get-Content "$r\bin\check.txt", "$o\error.txt", "$o\frames.txt", "$r\bin\log.txt" -ErrorAction SilentlyContinue
Add-Type -AssemblyName System.Drawing
$b = New-Object Drawing.Bitmap 1780, 1240; $g = [Drawing.Graphics]::FromImage($b)
foreach ($p in @(('1-idle', 0, 0), ('3-media', 0, 110), ('6-timer', 0, 220),  ('2-control', 0, 330), ('9-dock', 0, 700), ('F-close', 0, 970), ('A-panel', 700, 0), ('E-power', 1240, 0))) {
    if (Test-Path "$o\$($p[0]).png") { $i = [Drawing.Image]::FromFile("$o\$($p[0]).png"); $g.DrawImage($i, $p[1], $p[2], $i.Width, $i.Height); $i.Dispose() }
}
$b.Save("$o\all.png"); $g.Dispose(); $b.Dispose()
# Notifications on a sheet of their own.
$b = New-Object Drawing.Bitmap 600, 420; $g = [Drawing.Graphics]::FromImage($b); $y = 0
foreach ($p in 'G-notice', 'H-notice-long', 'I-notice-one') { if (Test-Path "$o\$p.png") { $i = [Drawing.Image]::FromFile("$o\$p.png"); $g.DrawImage($i, (New-Object Drawing.Rectangle 0, $y, 600, 140), 0, 0, 600, 140, 'Pixel'); $i.Dispose() }; $y += 140 }
$b.Save("$o\notices.png"); $g.Dispose(); $b.Dispose()
