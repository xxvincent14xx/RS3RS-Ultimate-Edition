# Voix francaises des equipiers (relancable).
# Le jeu Steam n'a que les voix anglaises (sounds\int) ; le disque Xbox a les voix francaises des equipiers
# (X_Voices_Weber / Price / Loiselle, sons dans HD_Stream.LS2). Pour chaque banque PC traitee, chaque replique PC
# qui a son equivalent Xbox (meme nom a l'acteur pres, Play_TerroDown <-> Play_Weber_TerroDown, ou table $alias) joue au hasard
# l'une des versions francaises (voix du joueur : toujours Price) ; les autres gardent leur voix anglaise (SbTool merge).
# Les banques francaises vont dans sounds\frt (dossier de langue du jeu en francais), qui devient un vrai dossier :
# liens physiques vers les fichiers de sounds\int, sauf les banques remplacees.
param([string]$Iso = "$env:USERPROFILE\Downloads\Tom Clancy's Rainbow Six 3 (Germany) (En,Fr,De,Es,It)\Tom Clancy's Rainbow Six 3 (Germany) (En,Fr,De,Es,It).iso",
      [string]$Langue = 'fra')
$ErrorActionPreference = 'Stop'
$x = $PSScriptRoot; $jeu = (Resolve-Path "$x\..\..\..").Path
$w = "$x\work\sons"; $pc = "$w\pc"; New-Item -ItemType Directory -Force $pc | Out-Null
$acteurs = 'Weber', 'Price', 'Loiselle'
$pkg = "$x\..\pkgtool\PkgTool.exe"

$manque = @("Sounds/$Langue/HD_Stream.LS2") + ($acteurs | ForEach-Object { "Sounds/$Langue/X_Voices_$_.SB2" }) + (1..4 | ForEach-Object { "Sounds/X_Voices_Terro_SpanishSpeaking$_.SB2" }) | Where-Object { -not (Test-Path "$w\$($_ -replace '/','\')") }
if ($manque) { & "$x\..\..\Xbox\xiso-extract.ps1" -Iso $Iso -Out $w -Paths $manque }
if (-not (Test-Path "$x\work\xboxdynamic\Sounds")) { & "$x\umdx.ps1" -Umd "$x\..\..\Xbox\Alcatraz\System\xboxdynamic.umd" -Out "$x\work\xboxdynamic" }

# nom du son -> identifiant DARE (objet Sound : None, FName DareEvent, int identifiant)
function Get-SoundIds([string]$uax) {
  $b = [IO.File]::ReadAllBytes($uax); $r = @{}
  foreach ($l in (& $pkg exports $uax)) {
    if ($l -match '^Sound (\S+) off=(\d+)') { $r[$Matches[1]] = '{0:X8}' -f [BitConverter]::ToInt32($b, [int]$Matches[2] + 2) }
  }
  $r
}
function Get-Key([string]$n) { ($n -replace '^Play_', '' -replace '^\d\d_SpAcc_', '' -replace '_', '').ToLowerInvariant() }

# repliques Xbox par acteur : cle normalisee -> "banque.SB2:id"
$xb = @{}
foreach ($a in $acteurs) {
  $xb[$a] = @{}; $ids = Get-SoundIds "$x\work\xboxdynamic\Sounds\X_Voices_$a.uax"
  foreach ($n in $ids.Keys) { $xb[$a][(Get-Key ($n -replace "^Play_$($a)_", 'Play_'))] = "$w\Sounds\$Langue\X_Voices_$a.SB2:$($ids[$n])" }
}
# terroristes : 4 voix espagnoles Xbox (X_Voices_Terro_SpanishSpeaking1..4, banques non localisees, 45 sons chacune)
# pour les 2 voix PC (Voices_Terro_Spanish01/02, 39 sons) ; Spanish1_TerroRunAway <-> 01_SpAcc_TerroRunAway
foreach ($i in 1..4) {
  $a = "Terro$i"; $xb[$a] = @{}; $ids = Get-SoundIds "$x\work\xboxdynamic\Sounds\X_Voices_Terro_SpanishSpeaking$i.uax"
  foreach ($n in $ids.Keys) { $xb[$a][(Get-Key ($n -replace "^Spanish$($i)_", ''))] = "$w\Sounds\X_Voices_Terro_SpanishSpeaking$i.SB2:$($ids[$n])" }
}
# noms PC qui different de leur equivalent Xbox (cles normalisees). Le gaz et le fumigene n'ont pas toujours de version
# Xbox : on prend alors la replique « grenade » la plus proche.
$alias = @{
  # equipiers (3e personne)
  'rainbowdoorreform' = 'doorreform'; 'receiveorderladder' = 'recieveorderladder'; 'gagging' = 'coughing';
  'teamhostagesecured' = 'hostagesecured'; 'teamhostagesafe' = 'hostagesecured'; 'terroviewrearengage' = 'terroviewengage';
  'teammoveout' = 'move'; 'gasthrow' = 'gasthrown'; 'smokethrow' = 'smokethrown';
  'executeordernogaz' = 'executeordernofrag'; 'executeordernosmoke' = 'executeordernofrag';
  # joueur (1re personne)
  'hostagefollow' = 'tellhostagefollow'; 'hostagestay' = 'tellhostagestay'; 'teamregrouporder' = 'leadregroup';
  'teammoveorder' = 'move'; 'allteammoveout' = 'move'; 'allteamholdup' = 'teamholdup';
  'movefrag' = 'frag'; 'moveflash' = 'flash'; 'movegas' = 'frag'; 'movesmoke' = 'frag';
  'opendoorclear' = 'openclear'; 'opendoorfrag' = 'openfrag'; 'opendoorflash' = 'openflash'; 'opendoorgas' = 'openfrag'; 'opendoorsmoke' = 'openfrag';
  'opendoorfragclear' = 'openfragclear'; 'opendoorflashclear' = 'openflashclear'; 'opendoorgasclear' = 'openfragclear'; 'opendoorsmokeclear' = 'openfragclear';
  'teamfragclear' = 'fragclear'; 'teamflashclear' = 'flashclear'; 'teamgasclear' = 'fragclear'; 'teamsmokeclear' = 'fragclear';
  'teamladder' = 'climbladder'; 'teamsecureterro' = 'secureterro'; 'terroristdown' = 'terrodown'; 'wounded' = 'teamwounded';
  'godown' = 'teamgodown'; 'teamgethostage' = 'securehostage'; 'teamhostageorder' = 'securehostage'; 'useelectronic' = 'electronics';
  'usedemolition' = 'explosives'; 'playergagging' = 'coughing'; 'playerhostagesafe' = 'hostagesecured'; 'playerhostagesecured' = 'hostagesecured';
  # banques communes (Play_1rst_* / Play_3rd_*)
  '1rstwounded' = 'teamwounded'; '1rstgodown' = 'teamgodown'; '1rstgagging' = 'coughing'; '1rstterrodown' = 'terrodown';
  '3rdwounded' = 'teamwounded'; '3rdgodown' = 'teamgodown'; '3rdgagging' = 'coughing'; '3rdterrodown' = 'terrodown' }

# banque PC -> voix Xbox utilisees (la voix du joueur, Chavez, n'existe pas sur le disque : on lui donne celle de Price, toujours la meme)
$banques = [ordered]@{ 'Voices_3rdPersonRainbow' = $acteurs; 'Voices_Common_3rd' = $acteurs;
                       'Voices_1rstPersonRainbow' = @('Price'); 'Voices_Common_1rst' = @('Price');
                       'Voices_Terro_Spanish01' = @('Terro1', 'Terro3'); 'Voices_Terro_Spanish02' = @('Terro2', 'Terro4') }
$faites = @()
foreach ($bq in $banques.Keys) {
  $ids = Get-SoundIds "$jeu\sounds\$bq.uax"
  $map = "$pc\$bq.map.txt"; $lignes = @(); $sans = @()
  foreach ($n in ($ids.Keys | Sort-Object)) {
    $k = Get-Key $n; if ($alias.ContainsKey($k)) { $k = $alias[$k] }
    $src = @($banques[$bq] | Where-Object { $xb[$_].ContainsKey($k) } | ForEach-Object { $xb[$_][$k] })
    if ($src.Count) { $lignes += "$($ids[$n])|$($src -join '|')" } else { $sans += $n }
  }
  [IO.File]::WriteAllLines($map, $lignes)
  "${bq} : $($lignes.Count) repliques Xbox, gardent la voix PC : $($sans -join ', ')"
  & "$x\sbtool\SbTool.exe" merge "$jeu\sounds\int\$bq.SB0" "$pc\$bq.SB0" "$x\..\vgmstream\vgmstream-cli.exe" $map
  $faites += "$bq.SB0"
}

# sounds\frt : vrai dossier (liens physiques vers sounds\int) avec les banques francaises
$frt = "$jeu\sounds\frt"
if ((Test-Path $frt) -and (Get-Item $frt).LinkType -eq 'Junction') { cmd /c rmdir "$frt" | Out-Null }
New-Item -ItemType Directory -Force $frt | Out-Null
foreach ($f in Get-ChildItem "$jeu\sounds\int" -File) {
  $dst = "$frt\$($f.Name)"
  if ($faites -contains $f.Name) { Copy-Item "$pc\$($f.Name)" $dst -Force; continue }
  if (Test-Path $dst) { Remove-Item $dst -Force }
  New-Item -ItemType HardLink -Path $dst -Target $f.FullName | Out-Null
}
"sounds\frt : $((Get-ChildItem $frt -File).Count) fichiers, banques francaises : $($faites -join ', ')"
