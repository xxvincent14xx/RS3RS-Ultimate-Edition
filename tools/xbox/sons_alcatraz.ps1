param([string]$Iso = "$env:USERPROFILE\Downloads\Tom Clancy's Rainbow Six 3 (Germany) (En,Fr,De,Es,It)\Tom Clancy's Rainbow Six 3 (Germany) (En,Fr,De,Es,It).iso",
      [string]$Langue = "fra", [switch]$Refaire, [switch]$MusiqueXbox)
# Sons Xbox d'Alcatraz pour le jeu PC (relancable ; -Refaire reconvertit les banques deja faites).
# 1. extrait du disque Xbox les banques : voix Sounds/<langue>/X_Voices_*_M08.SB2 (localisees) et effets / voix des terroristes Sounds/*.SB2 ;
# 2. SbTool build : banque PC (.SB0, version 0x0B, sons PCM internes decodes par vgmstream) -> ..\..\..\sounds\int (voix) ou ..\..\..\sounds (effets) ;
#    SbTool sp0add : inscrit les banques dans sounds\MacArthur.SP0 (le moteur ne charge que les banques qui y sont ; original : MacArthur.SP0.original-pc) ;
# 3. PkgTool pcsounds : paquets .uax Xbox (archive xboxdynamic.umd) aux objets Sound au format PC -> ..\Mods\XboxCampaign\Sounds.
# Musique : XbMusic (flux Xbox recopie au format PC, banque sur le modele de Prison). Pas converti : X_DSP (reverberation : presets PC, voir alcatraz_rules.txt).
# Ensuite : build_alcatraz.ps1 puis l'eclairage dans UnrealEd (sinon UnrealEd efface les sons introuvables).
$ErrorActionPreference = 'Stop'
$x = $PSScriptRoot; $jeu = (Resolve-Path "$x\..\..\..").Path
$w = "$x\work\sons"; $pc = "$w\pc"; New-Item -ItemType Directory -Force $pc | Out-Null
$voix = 'X_Voices_Script_M08', 'X_Voices_Clark_DebriefM08', 'X_Voices_Hostage1_M08', 'X_Voices_Hostage2_M08'
$effets = 'X_SFX_Alcatraz', 'X_SFX_SoftBodies', 'X_Voices_Terro_Spanish', 'X_Voices_Terro_SpanishSpeaking1', 'X_Voices_Terro_SpanishSpeaking2', 'X_Voices_Terro_SpanishSpeaking3', 'X_Voices_Terro_SpanishSpeaking4'
$src = @{}; foreach ($b in $voix) { $src[$b] = "Sounds/$Langue/$b.SB2" }; foreach ($b in $effets) { $src[$b] = "Sounds/$b.SB2" }

$manque = @("Sounds/$Langue/Alcatraz.LS2") + $src.Values | Where-Object { -not (Test-Path "$w\$($_ -replace '/','\')") }
if ($manque) { & "$x\..\..\Xbox\xiso-extract.ps1" -Iso $Iso -Out $w -Paths $manque }
if (-not (Test-Path "$x\work\xboxdynamic\Sounds")) { & "$x\umdx.ps1" -Umd "$x\..\..\Xbox\Alcatraz\System\xboxdynamic.umd" -Out "$x\work\xboxdynamic" }

foreach ($b in $voix + $effets) {
  if ($Refaire -or -not (Test-Path "$pc\$b.SB0")) { & "$x\sbtool\SbTool.exe" build "$w\$($src[$b] -replace '/','\')" "$pc\$b.SB0" "$x\..\vgmstream\vgmstream-cli.exe" | Select-Object -Last 1 }
  & "$x\..\pkgtool\PkgTool.exe" pcsounds "$x\work\xboxdynamic\Sounds\$b.uax" "$pc\$b.uax" | Select-Object -Last 1
  $dest = if ($voix -contains $b) { "$jeu\sounds\int" } else { "$jeu\sounds" }
  Copy-Item "$pc\$b.SB0" "$dest\" -Force
  Copy-Item "$pc\$b.uax" "$jeu\Mods\XboxCampaign\Sounds\" -Force
}

# Musique : flux Xbox en couches (Ambiences_Alcatraz.SB2 -> Sounds/STREAM.SS2) recopie sans recompression au format PC (XbMusic),
# dans une banque faite sur le modele de Ambiences_Prison (memes evenements : theme, 3 pistes, entrees, sorties, attenuations),
# groupe 01F3 ; paquet XbMusicAlcatraz.uax = Ambiences_Prison.uax aux identifiants du nouveau groupe.
$mus = "$w\musique"; New-Item -ItemType Directory -Force $mus | Out-Null
if (-not (Test-Path "$w\Sounds\STREAM.SS2")) { & "$x\..\..\Xbox\xiso-extract.ps1" -Iso $Iso -Out $w -Paths @('Sounds/STREAM.SS2', 'Sounds/Ambiences_Alcatraz.SB2') }
& "$x\sbtool\XbMusic.exe" "$w\Sounds\Ambiences_Alcatraz.SB2" "$w\Sounds\STREAM.SS2" "$jeu\sounds\Ambiences_Prison.SB0" XbMusicAlcatraz 01F3 4 $mus $(if (-not $MusiqueXbox) { 'prison' })
# -MusiqueXbox : flux Xbox (IMA en couches) ; fait planter le moteur PC au lancement de l'action (UDareAudioSubsystem::Update), d'ou la musique de Prison par defaut
$u = [IO.File]::ReadAllBytes("$jeu\sounds\Ambiences_Prison.uax")
foreach ($l in (& "$x\..\pkgtool\PkgTool.exe" exports "$jeu\sounds\Ambiences_Prison.uax")) { if ($l -match '^Sound \S+ off=(\d+)') { $p = [int]$Matches[1] + 4; $u[$p] = 0xF3; $u[$p + 1] = 0x01 } }
[IO.File]::WriteAllBytes("$mus\XbMusicAlcatraz.uax", $u)
Copy-Item "$mus\XbMusicAlcatraz.SB0" "$jeu\sounds\" -Force; if ($MusiqueXbox) { Copy-Item "$mus\XbMusicAlcatraz.SS0" "$jeu\sounds\" -Force }
Copy-Item "$mus\XbMusicAlcatraz.uax" "$jeu\Mods\XboxCampaign\Sounds\" -Force

$sp0 = "$jeu\sounds\MacArthur.SP0"; if (-not (Test-Path "$sp0.original-pc")) { Copy-Item $sp0 "$sp0.original-pc" }
& "$x\sbtool\SbTool.exe" sp0add "$sp0.original-pc" $sp0 "$jeu\system\SNDDSound3DDLL_ret.dll" @($voix + (($effets + 'XbMusicAlcatraz') | ForEach-Object { "$_@0" }))
"Voix dans $jeu\sounds\int, effets dans $jeu\sounds, paquets dans $jeu\Mods\XboxCampaign\Sounds"
if ((Test-Path "$jeu\sounds\frt") -and -not (Get-Item "$jeu\sounds\frt").LinkType) { "sounds\frt est un vrai dossier : relancer voix_equipe.ps1 pour y relier les nouvelles banques" }
