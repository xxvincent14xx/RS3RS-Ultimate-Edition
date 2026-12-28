# Paquets Xbox qui portent le nom d'un paquet PC : le PC passe en premier dans Paths= et masque les objets propres a la Xbox
# (vitres 52x116 / 64x64, bouteilles chimiques, pluie, peau d'otage...). On en fait des copies renommees « Xb<nom> » dans
# Mods\XboxCampaign, et la carte (alcatraz_rules.txt) pointe dessus. Relancable ; a faire avant build_alcatraz.ps1.
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $here))
$m = "$root\Mods\XboxCampaign"; $t = "$root\R6GoldLauncher\tools\pkgtool\PkgTool.exe"
$copies = @{ 'StaticMeshes\R6ActionObjects.usx' = 'StaticMeshes\XbR6ActionObjects.usx'; 'StaticMeshes\R6SFX_SM.usx' = 'StaticMeshes\XbR6SFX_SM.usx';
             'Textures\R6SFX_T.utx' = 'Textures\XbR6SFX_T.utx'; 'Textures\R6Characters_T.utx' = 'Textures\XbR6Characters_T.utx' }
foreach ($k in $copies.Keys) { Copy-Item "$m\$k" "$m\$($copies[$k])" -Force; "copie $($copies[$k])" }
# les matieres des static meshes renommes viennent du R6SFX_T Xbox
$r = "$env:TEMP\xbmeshes_rules.txt"; Set-Content $r "R6SFX_T>XbR6SFX_T" -Encoding ASCII
foreach ($p in 'XbR6ActionObjects','XbR6SFX_SM') { & $t remap "$m\StaticMeshes\$p.usx" $r }
# effets d'impact Xbox absents du PC, appeles par les matieres de la prison
$f = "$m\Textures\Al_prison_TSM.utx"; if (-not (Test-Path "$f.avant-effets")) { Copy-Item $f "$f.avant-effets" }
Copy-Item "$f.avant-effets" $f -Force
Set-Content $r "R6SFX.R6ChainEffect~R6SFX.R6MetalFenceEffect`r`nR6SFX.R6MeatEffect~R6SFX.R6BloodEffect" -Encoding ASCII
& $t remap $f $r
