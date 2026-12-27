# Lance le jeu sur Alcatraz (mod XboxCampaign), attend, et renvoie la cause d'arret du journal.
param([int]$wait = 75)
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path))); $g="$root\system"; $s=$env:TEMP
$env:SteamAppId='19830'; $env:SteamGameId='19830'
Remove-Item "$g\xbox_test.log" -ErrorAction SilentlyContinue
$p = Start-Process "$g\RavenShield.exe" -ArgumentList "INI=XboxCampaign.ini","LOG=xbox_test.log","EXEC=xbox_open.txt" -WorkingDirectory $g -PassThru
$p.Id | Set-Content "$s\game_pid.txt"
$t0 = Get-Date; $res = $null
while (((Get-Date) - $t0).TotalSeconds -lt $wait) {
  Start-Sleep -Seconds 3
  $l = Get-Content "$g\xbox_test.log" -ErrorAction SilentlyContinue
  $h = $l | Where-Object { $_ -match '^(Critical|History):|Serial size mismatch|General protection|Assertion' }
  if ($h) { Start-Sleep -Seconds 2; $l = Get-Content "$g\xbox_test.log"; $crit = ($l | Where-Object { $_ -match '^Critical:' } | ForEach-Object { $_.Substring(10) }) -join ' <- '; $res = "PLANTAGE : " + $crit; break }
  if ($p.HasExited) { $res = "jeu ferme (code $($p.ExitCode))"; break }
}
if (-not $res) { $res = "TOUJOURS EN COURS apres $wait s. Dernieres lignes : " + (($l | Where-Object { $_ -match 'LoadMap|Browse|Game class|Alcatraz|Spawn|Bringing' } | Select-Object -Last 6) -join ' | ') }
$res
$pp = Get-Process -Id $p.Id -ErrorAction SilentlyContinue; if ($pp -and $pp.ProcessName -eq "RavenShield") { Stop-Process -Id $p.Id -Force }

