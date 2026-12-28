# Briefing d'Alcatraz dans le jeu PC : textes de mission et d'objectifs, images du menu, plans par defaut.
# Les textes viennent de R6Mission.* et R6MissionObjectives.* du disque Xbox (System/xboxdynamic.umd), remis en minuscules.
# Usage : powershell -File briefing_alcatraz.ps1   (relancable : ne rajoute pas une section deja presente)
$ErrorActionPreference = "Stop"
$tools = Split-Path $PSScriptRoot -Parent
$root  = Split-Path (Split-Path $tools -Parent) -Parent
$sys   = "$root\system"
$bak   = "$(Split-Path $tools -Parent)\_sauvegarde_system_u"
$loc   = "$PSScriptRoot\loc"
New-Item -ItemType Directory -Force $bak | Out-Null

function Add-Loc([string]$file, [string]$textFile, [string]$marker) {
  Add-LocTo "$sys\$file" $textFile $marker "$bak\$file.avant-briefing"
  # Le lanceur recopie R6GoldLauncher\vf\*.frt dans system a chaque lancement : y ajouter aussi les textes francais
  $vf = "$(Split-Path $tools -Parent)\vf\$file"
  if ($file -like "*.frt" -and (Test-Path $vf)) { Add-LocTo $vf $textFile $marker "$bak\vf_$file.avant-briefing" }
}
function Add-LocTo([string]$path, [string]$textFile, [string]$marker, [string]$backup) {
  $file = $path
  if (-not (Test-Path $backup)) { Copy-Item $path $backup }
  $cur = [IO.File]::ReadAllText($path, [Text.Encoding]::Unicode)
  if ($cur -match [regex]::Escape($marker)) { "$file : deja present"; return }
  $add = [IO.File]::ReadAllText($textFile, [Text.Encoding]::UTF8)
  if (-not $cur.EndsWith("`n")) { $cur += "`r`n" }
  [IO.File]::WriteAllText($path, $cur + ($add -replace "`r?`n", "`r`n"), (New-Object Text.UnicodeEncoding($false, $true)))
  "$file : ajoute"
}
Add-Loc "R6Mission.int" "$loc\R6Mission.int.txt" "[Alcatraz]"
Add-Loc "R6Mission.frt" "$loc\R6Mission.frt.txt" "[Alcatraz]"
Add-Loc "R6MissionObjectives.int" "$loc\R6MissionObjectives.int.txt" "usethesewerstoinfiltratetheprison="
Add-Loc "R6MissionObjectives.frt" "$loc\R6MissionObjectives.frt.txt" "usethesewerstoinfiltratetheprison="

# Plans par defaut (bouton de lancement rapide) : copie des plans OIL_*_ACTION, carte et point de depart remplaces.
# Point de depart : zone d'insertion R6InsertionZone0 d'Alcatraz ; etages de planification Alcatraz = 100.
$start = [single[]](-19175.1, 12597.9, 500.0)
$plans = @{ "Mission" = "MISSION"; "Terrorist Hunt" = "TERRORIST"; "Hostage Rescue" = "HOSTAGE"; "Lone Wolf" = "LONE" }
foreach ($dir in $plans.Keys) {
  $src = "$root\Save\Plan\Oil Refinery\$dir\OIL_$($plans[$dir])_ACTION.pln"
  if (-not (Test-Path $src)) { "plan absent : $src"; continue }
  $b = [IO.File]::ReadAllBytes($src)
  $oldName = [Text.Encoding]::ASCII.GetBytes("Oil_Refinery")
  if ($b[4] -ne 13) { throw "en-tete inattendu : $src" }
  $newName = [Text.Encoding]::ASCII.GetBytes("Alcatraz")
  $out = New-Object System.Collections.Generic.List[byte]
  $out.AddRange([byte[]]$b[0..3]); $out.Add([byte]($newName.Length + 1)); $out.AddRange($newName); $out.Add(0)
  $out.AddRange([byte[]]$b[18..($b.Length - 1)])
  $o = $out.ToArray()
  $hx = ($o | ForEach-Object { '{0:X2}' -f $_ }) -join ''
  $m = [regex]::Match($hx, '6500000065000000')
  if (-not $m.Success) { throw "etages introuvables : $src" }
  $fl = $m.Index / 2; $v = $fl - 44
  for ($k = 0; $k -lt 3; $k++) { [Array]::Copy([BitConverter]::GetBytes($start[$k]), 0, $o, $v + 4 * $k, 4) }
  $o[$fl] = 100; $o[$fl + 4] = 100
  $dest = "$root\Save\Plan\Alcatraz\$dir"; New-Item -ItemType Directory -Force $dest | Out-Null
  [IO.File]::WriteAllBytes("$dest\XAL_$($plans[$dir])_ACTION.pln", $o)
  "plan : $dir\XAL_$($plans[$dir])_ACTION.pln"
}
