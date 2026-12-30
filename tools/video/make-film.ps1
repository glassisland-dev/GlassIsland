# Draws the scenes (a few at a time, low priority), mixes the sound and writes build\GlassIsland-huong-dan.mp4.
# Run build-film.ps1 first, then Film.exe --voice build\film.
param([int[]]$Only = 0..9, [int]$AtOnce = 4, [int]$Kbps = 5000)
$ErrorActionPreference = 'Stop'; $r = Split-Path (Split-Path $PSScriptRoot); $o = "$r\build\film"; $exe = "$o\Film.exe"
$long = @{}; $i = 0; Get-Content "$o\timeline.txt" | ForEach-Object { $long[$i++] = [double]::Parse($_.Split(' ')[1], [Globalization.CultureInfo]::InvariantCulture) }
Remove-Item "$o\film-error*.txt" -ErrorAction SilentlyContinue
foreach ($n in $Only) { if (Test-Path "$o\scene$n") { Remove-Item "$o\scene$n" -Recurse -Force } }
$queue = [Collections.Queue]@($Only | Sort-Object { -$long[$_] }); $run = @(); $clock = [Diagnostics.Stopwatch]::StartNew()
while ($queue.Count -or $run.Count) {
    while ($queue.Count -and $run.Count -lt $AtOnce) { $n = $queue.Dequeue(); $p = Start-Process $exe "--scene $n `"$o`"" -PassThru; [void]$p.Handle; $p.PriorityClass = 'BelowNormal'; $run += [pscustomobject]@{ N = $n; P = $p; T = $clock.Elapsed.TotalSeconds } }
    foreach ($x in @($run | Where-Object { $_.P.HasExited })) { "canh $($x.N): ma $($x.P.ExitCode), {0:0} s, nhip chuan {1:0} s" -f ($clock.Elapsed.TotalSeconds - $x.T), ($long[$x.N] / .2); $run = @($run | Where-Object { $_ -ne $x }) }
    Start-Sleep -Milliseconds 300
}
if (Test-Path "$o\film-error*.txt") { Get-Content "$o\film-error*.txt"; exit 1 }
$p = Start-Process $exe "--mix `"$o`"" -PassThru; [void]$p.Handle; $p.WaitForExit(); "tieng: ma $($p.ExitCode)"
$out = "$r\build\GlassIsland-huong-dan.mp4"
$p = Start-Process $exe "--encode `"$o`" `"$out`" $Kbps" -PassThru; [void]$p.Handle; $p.PriorityClass = 'BelowNormal'; $p.WaitForExit(); "mp4: ma $($p.ExitCode), {0:0.0} MB, tong {1:0} s" -f ((Get-Item $out).Length / 1MB), $clock.Elapsed.TotalSeconds
Get-Content "$o\film-error*.txt" -ErrorAction SilentlyContinue
