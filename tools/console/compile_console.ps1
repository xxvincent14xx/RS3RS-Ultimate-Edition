# Compile RS3RSConsole.u (console qui active au demarrage le mod choisi dans le lanceur) avec l'environnement du SDK
# (..\R6SDK\env, en-tetes 1.60), puis copie le paquet a cote de la source et dans ..\system.
# La source est recopiee dans ..\R6SDK\env\RS3RSConsole\Classes ; EditPackages=RS3RSConsole doit etre dans
# ..\R6SDK\env\system\ravenshield.ini.
param([switch]$noinstall)
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $here))
$s = "$root\R6SDK\env\system"; $g = "$root\system"
New-Item -ItemType Directory -Force "$root\R6SDK\env\RS3RSConsole\Classes" | Out-Null
Copy-Item "$here\RS3RSConsole.uc" "$root\R6SDK\env\RS3RSConsole\Classes\" -Force
Remove-Item "$s\RS3RSConsole.u" -ErrorAction SilentlyContinue
Start-Process "$s\ucc.exe" -ArgumentList "make", "-silent" -WorkingDirectory $s -Wait -WindowStyle Hidden
$log = Get-Content "$s\UCC.log"
$log | Where-Object { $_ -match '^Error:|: Error,|RS3RSConsole.*Warning' } | Select-Object -First 15
if (Test-Path "$s\RS3RSConsole.u") {
  Copy-Item "$s\RS3RSConsole.u" "$here\RS3RSConsole.u" -Force
  "RS3RSConsole.u compile (" + (Get-Item "$s\RS3RSConsole.u").Length + " octets)"
  if (-not $noinstall) { Copy-Item "$s\RS3RSConsole.u" "$g\RS3RSConsole.u" -Force; "copie dans $g" }
} else { "echec ; fin du journal :"; $log | Select-Object -Last 15 }
