# Compile le paquet R6Gameplay (script des missions Xbox) avec l'environnement du SDK (..\R6SDK\env), puis le copie dans le jeu.
# Sources : ..\R6SDK\env\R6Gameplay\Classes (decompilees du disque Xbox, adaptees au PC ; hors depot). Affiche les erreurs.
param([switch]$noinstall)
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)))
$s = "$root\R6SDK\env\system"; $g = "$root\system"
Remove-Item "$s\R6Gameplay.u" -ErrorAction SilentlyContinue
$p = Start-Process "$s\ucc.exe" -ArgumentList "make", "-silent" -WorkingDirectory $s -PassThru -Wait -WindowStyle Hidden
$log = Get-Content "$s\UCC.log"
$err = $log | Where-Object { $_ -match '^Error:|: Error,|^Warning:.*R6Gameplay' }
$err | Select-Object -First 15
if (Test-Path "$s\R6Gameplay.u") {
  "R6Gameplay.u compile (" + (Get-Item "$s\R6Gameplay.u").Length + " octets)"
  if (-not $noinstall) { Copy-Item "$s\R6Gameplay.u" "$g\R6Gameplay.u" -Force; "copie dans $g" }
} elseif (-not $err) { "echec sans message ; fin du journal :"; $log | Select-Object -Last 15 }
