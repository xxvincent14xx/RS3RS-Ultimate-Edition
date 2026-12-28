param([string]$Iso = "$env:USERPROFILE\Downloads\Tom Clancy's Rainbow Six 3 (Germany) (En,Fr,De,Es,It)\Tom Clancy's Rainbow Six 3 (Germany) (En,Fr,De,Es,It).iso",
      [string]$Langue = "fra")
# Voix Xbox d'Alcatraz pour le jeu PC (relancable).
# 1. extrait du disque Xbox les banques Sounds/<langue>/X_Voices_*_M08.SB2 et le flux Alcatraz.LS2 ;
# 2. SbTool build : banque PC (.SB0, version 0x0B, sons PCM internes decodes par vgmstream) -> ..\..\..\sounds\int ;
#    SbTool sp0add : inscrit les banques dans sounds\MacArthur.SP0 (le moteur ne charge que les banques qui y sont ; original : MacArthur.SP0.original-pc) ;
# 3. PkgTool pcsounds : paquets .uax Xbox (archive xboxdynamic.umd) aux objets Sound au format PC -> ..\Mods\XboxCampaign\Sounds.
# Ensuite : build_alcatraz.ps1 puis l'eclairage dans UnrealEd (sinon UnrealEd efface les sons introuvables).
$ErrorActionPreference = 'Stop'
$x = $PSScriptRoot; $jeu = (Resolve-Path "$x\..\..\..").Path
$w = "$x\work\sons"; $pc = "$w\pc"; New-Item -ItemType Directory -Force $pc | Out-Null
$banques = 'X_Voices_Script_M08', 'X_Voices_Clark_DebriefM08', 'X_Voices_Hostage1_M08', 'X_Voices_Hostage2_M08'

$manque = @("Sounds/$Langue/Alcatraz.LS2") + ($banques | ForEach-Object { "Sounds/$Langue/$_.SB2" }) | Where-Object { -not (Test-Path "$w\$($_ -replace '/','\')") }
if ($manque) { & "$x\..\..\Xbox\xiso-extract.ps1" -Iso $Iso -Out $w -Paths $manque }
if (-not (Test-Path "$x\work\xboxdynamic\Sounds")) { & "$x\umdx.ps1" -Umd "$x\..\..\Xbox\Alcatraz\System\xboxdynamic.umd" -Out "$x\work\xboxdynamic" }

foreach ($b in $banques) {
  & "$x\sbtool\SbTool.exe" build "$w\Sounds\$Langue\$b.SB2" "$pc\$b.SB0" "$x\..\vgmstream\vgmstream-cli.exe"
  & "$x\..\pkgtool\PkgTool.exe" pcsounds "$x\work\xboxdynamic\Sounds\$b.uax" "$pc\$b.uax" | Select-Object -Last 1
  Copy-Item "$pc\$b.SB0" "$jeu\sounds\int\" -Force
  Copy-Item "$pc\$b.uax" "$jeu\Mods\XboxCampaign\Sounds\" -Force
}
$sp0 = "$jeu\sounds\MacArthur.SP0"; if (-not (Test-Path "$sp0.original-pc")) { Copy-Item $sp0 "$sp0.original-pc" }
& "$x\sbtool\SbTool.exe" sp0add "$sp0.original-pc" $sp0 "$jeu\system\SNDDSound3DDLL_ret.dll" @banques
"Banques dans $jeu\sounds\int, paquets dans $jeu\Mods\XboxCampaign\Sounds"
if ((Test-Path "$jeu\sounds\frt") -and -not (Get-Item "$jeu\sounds\frt").LinkType) { "sounds\frt est un vrai dossier : relancer voix_equipe.ps1 pour y relier les nouvelles banques" }
