# Voix francaises des equipiers (relancable).
# Le jeu Steam n'a que les voix anglaises (sounds\int) ; le disque Xbox a les voix francaises des equipiers
# (X_Voices_Weber / Price / Loiselle, sons dans HD_Stream.LS2). Pour chaque banque PC traitee, chaque replique PC
# qui a son equivalent Xbox (meme nom, a l'acteur pres : Play_TerroDown <-> Play_Weber_TerroDown) joue au hasard
# l'une des versions francaises des trois equipiers ; les autres gardent leur voix anglaise (SbTool merge).
# Les banques francaises vont dans sounds\frt (dossier de langue du jeu en francais), qui devient un vrai dossier :
# liens physiques vers les fichiers de sounds\int, sauf les banques remplacees.
param([string]$Iso = "$env:USERPROFILE\Downloads\Tom Clancy's Rainbow Six 3 (Germany) (En,Fr,De,Es,It)\Tom Clancy's Rainbow Six 3 (Germany) (En,Fr,De,Es,It).iso",
      [string]$Langue = 'fra')
$ErrorActionPreference = 'Stop'
$x = $PSScriptRoot; $jeu = (Resolve-Path "$x\..\..\..").Path
$w = "$x\work\sons"; $pc = "$w\pc"; New-Item -ItemType Directory -Force $pc | Out-Null
$acteurs = 'Weber', 'Price', 'Loiselle'
$pkg = "$x\..\pkgtool\PkgTool.exe"

$manque = @("Sounds/$Langue/HD_Stream.LS2") + ($acteurs | ForEach-Object { "Sounds/$Langue/X_Voices_$_.SB2" }) | Where-Object { -not (Test-Path "$w\$($_ -replace '/','\')") }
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
function Get-Key([string]$n) { ($n -replace '^Play_', '' -replace '_', '').ToLowerInvariant() }

# repliques Xbox : cle normalisee -> liste "banque.SB2:id"
$xb = @{}
foreach ($a in $acteurs) {
  $ids = Get-SoundIds "$x\work\xboxdynamic\Sounds\X_Voices_$a.uax"
  foreach ($n in $ids.Keys) {
    $k = Get-Key ($n -replace "^Play_$($a)_", 'Play_')
    if (-not $xb.ContainsKey($k)) { $xb[$k] = @() }
    $xb[$k] += "$w\Sounds\$Langue\X_Voices_$a.SB2:$($ids[$n])"
  }
}
# noms PC qui different de leur equivalent Xbox
$alias = @{ 'rainbowdoorreform' = 'doorreform'; 'receiveorderladder' = 'recieveorderladder'; 'gagging' = 'coughing';
            'teamhostagesecured' = 'hostagesecured'; 'teamhostagesafe' = 'hostagesafe'; 'terroviewrearengage' = 'terroviewengage';
            'teammoveout' = 'move'; 'teamholdup' = 'teamholdup' }

$banques = 'Voices_3rdPersonRainbow'
$faites = @()
foreach ($bq in $banques) {
  $ids = Get-SoundIds "$jeu\sounds\$bq.uax"
  $map = "$pc\$bq.map.txt"; $lignes = @(); $sans = @()
  foreach ($n in ($ids.Keys | Sort-Object)) {
    $k = Get-Key $n; if ($alias.ContainsKey($k)) { $k = $alias[$k] }
    if ($xb.ContainsKey($k)) { $lignes += "$($ids[$n])|$($xb[$k] -join '|')" } else { $sans += $n }
  }
  [IO.File]::WriteAllLines($map, $lignes)
  "${bq} : $($lignes.Count) repliques en francais, restent en anglais : $($sans -join ', ')"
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
