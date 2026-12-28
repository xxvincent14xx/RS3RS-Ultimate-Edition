# RS3RS Ultimate Edition : launcher Rainbow Six 3 Gold + mod « campagne Xbox »

L'utilisateur écrit en français : réponds en français.

Ce dossier vit dans le jeu Steam : `C:\Program Files (x86)\Steam\steamapps\common\Rainbow Six 3 Gold\R6GoldLauncher`.
Le jeu (Raven Shield 1.60, Steam appid 19830) est dans le dossier parent (`..\system`, `..\Maps`, `..\Mods`…).

## 1. Le launcher (R6GoldLauncher.exe)

Interface WinForms dessinée à la main, dans le style du launcher GHWoR Ultimate Edition. C# 5, compilé avec le csc de .NET Framework 4 :

```powershell
& "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /codepage:65001 /optimize+ "/win32icon:..\RavenShield.ico" /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /out:R6GoldLauncher.exe R6GoldLauncher.cs LauncherUi.cs Features.cs Discord.cs PadMapper.cs Audio.cs Updates.cs
```

| Fichier | Rôle |
|---|---|
| `R6GoldLauncher.cs` | Réglages du jeu (RavenShield.ini, User.ini, dgVoodoo2), lancement, temps de jeu |
| `LauncherUi.cs` | Interface : onglets, cartes, plein écran / fenêtre redimensionnable, navigation clavier/manette. `--capture <dossier>` fait des captures de toutes les pages sans rien appliquer |
| `Features.cs` | Mods, packs de cartes (rvs.go2.rip), Xbox/xemu, galerie de captures, campagne et succès, ReShade/DSOAL/OpenRVS |
| `PadMapper.cs` | Traducteur manette → clavier/souris (XInput), ordres d'équipe sur View maintenu |
| `Discord.cs` | Rich Presence (identifiant d'application dans R6GoldLauncher.ini) |
| `Audio.cs` | Musique du menu (extraite de `..\sounds\Music.SB0` avec vgmstream) et sons d'interface |
| `Updates.cs` | Vérifie les versions de dgVoodoo2, ReShade, DSOAL, OpenRVS (n'installe rien) |

Steam lance ce launcher à la place du jeu (options de lancement ; l'original est sauvegardé dans `localconfig.vdf.avant-r6launcher`).
**Conséquence :** `RavenShield.exe` a une DRM Steam : lancé seul, il relance Steam qui ouvre… le launcher. Pour lancer le jeu en direct (tests), définir `SteamAppId=19830` et `SteamGameId=19830` dans l'environnement.

## 2. Le mod « campagne Xbox » (en cours)

But : jouer les cartes et la campagne de la version Xbox de Rainbow Six 3 dans le moteur PC, à partir de l'image disque de l'utilisateur (XISO).

### Où en est-on (27/12/2026)

- **Code Xbox :** `xboxufiles.umd` = 15 paquets de script. Tout se décompile avec UELib (`tools\uetool`). Détail dans `Xbox\LISEZMOI-analyse.txt`.
- **Décors :** 99 des 145 paquets Xbox (textures, static meshes) se chargent dans le moteur PC après `fixheader`. Animations non converties.
- **Carte Alcatraz :** convertie par `build_alcatraz.ps1`. Le jeu PC lit l'en-tête, le niveau, la géométrie BSP (éclairage précalculé retiré), les lumières, zones, brushes, points de passage. Voir « Dernier état » plus bas.
- **Script des missions (R6Gameplay) :** compile et tourne dans le jeu PC depuis le 28/12 (voir « Script des missions » dans « Dernier état »).

### 2.1 Chaîne de conversion d'une carte

Script : `tools\xbox\build_alcatraz.ps1` (entrée : `tools\xbox\work\Alcatraz.rsm.fixheader`). Étapes, sur une copie de la carte Xbox déjà passée par `fixheader` :

1. `PkgTool fixmodels` : convertit les Model BSP (nœuds +16 octets, ZoneMask <<1, surfaces/polys lightinfo 4→14 octets, StaticMesh −4, zones 16→32 octets, éclairage précalculé remplacé par « 00 00 » et iLightMap = −1).
2. `PkgTool blank <classes>` : vide les objets script Xbox (R6ACTION_*, R6EVENT_*, R6SB*) → `[None]`, sans pile d'état.
3. `PkgTool actorpad <nonActeurs> [classesForcées]` : ajoute l'octet natif `00` après les propriétés (tous les acteurs PC l'ont, les Xbox non). Pour les classes forcées (variable `PKG_FORCE`, vide aujourd'hui), la fin illisible est coupée puis remplacée par `00`.
4. `PkgTool remap alcatraz_rules.txt` : redirige les imports des classes absentes du PC (`Pkg.Obj~NewPkg.NewObj`, paquets manquants `Pkg>Engine`). Remplaçants concrets obligatoires (Keypoint, ScriptedAction, R6Hostage… sont abstraits) : `Engine.Note` pour les acteurs, `Gameplay.ACTION_WaitForTimer` pour les objets script, `R6Game.R6MObjNeutralizeTerrorist` pour les objectifs.
5. `PkgTool levelfix` : retire l'INT en trop après le FURL du Level Xbox.
6. `PkgTool fixframes` : remet LatentAction à 0 dans les piles d'état (octets parasites côté Xbox).
7. `PkgTool addpv` : ajoute un `DefaultPhysicsVolume` (absent des cartes Xbox) et le référence depuis LevelInfo et les acteurs.

Sortie : `..\Mods\XboxCampaign\Maps\Alcatraz.rsm`.

### 2.2 Différences de format Xbox → PC (paquets UE2 version 118)

- En-tête : les paquets Xbox licence 19/20 n'ont pas le champ « version moteur » → `fixheader` (table des noms recopiée en fin de fichier). Alcatraz : licence 21.
- Pile d'état (flag 0x02000000) : Node, StateNode, ProbeMask 8 octets, LatentAction 4 octets (déchets côté Xbox), Offset si Node ≠ 0.
- Acteurs : PC = 1 octet `00` après le None des propriétés ; Xbox = rien.
- Level : INT supplémentaire après le FURL côté Xbox.
- Model : voir `fixmodels` ci-dessus ; zones = ZoneActor, int n + n octets, int m + m octets, 4 octets ; masques Xbox 16 octets, PC 32.
- Tableaux de structs (`m_StateList`, `RandomMeshes`, `RandomSkins`, `ActorList` de R6InteractiveObject et sous-classes) : chaque élément est une liste de propriétés balisées terminée par None. La taille annoncée dans la balise est fausse (trop courte dès qu'un élément référence un objet), **sur Xbox comme dans les cartes PC d'origine** ; le moteur lit élément par élément. PkgTool fait pareil (`ReadTag` / `SkipTaggedList`, liste `StructArrays`) : à compléter si un autre tableau de structs apparaît.

### 2.3 Tester

- `UCC batchexport` **ne sert pas** à valider une carte : même une carte PC d'origine y plante dans `AActor::Serialize` (pointeur global nul dans Engine.dll+0x7C1A3, absent en mode commandlet).
- Test dans le vrai jeu : `tools\xbox\run_game.ps1` lance `RavenShield.exe INI=XboxCampaign.ini LOG=xbox_test.log EXEC=xbox_open.txt` (avec SteamAppId), lit `..\system\xbox_test.log`, renvoie la pile du plantage et ferme le jeu. `..\system\xbox_open.txt` contient `open Alcatraz.rsm?Game=R6Game.R6NoRules`. Le jeu ignore la carte passée en ligne de commande et `LocalMap` de l'ini.
- `..\system\XboxCampaign.ini` : copie de RavenShield.ini, chemins PC d'abord puis `..\Mods\XboxCampaign\*`.

### 2.4 SDK et compilation

- `..\R6SDK\env` : environnement du « Raven Shield Unofficial SDK » de .Twi (2010), avec ses propres binaires 1.56. C'est le seul qui compile (`UCC make`) : les .u du jeu PC ont leur ScriptText retiré, et les .u SDK160 (moteur 393) ne se chargent pas dans l'UCC du jeu (412).
- Sources R6Gameplay Xbox adaptées : `..\R6SDK\env\R6Gameplay\Classes` (hors dépôt). Compiler : `tools\xbox\compile_gameplay.ps1` (`-noinstall` pour ne pas copier `R6Gameplay.u` dans `..\system`). Écarts Xbox/PC et choix faits : `tools\xbox\R6Gameplay-adaptations.txt`. Signatures PC 1.60 : décompiler `..\R6SDK\env\SDK160\*.u` avec `tools\uetool` (les sources `..\R6SDK\src156` sont en 1.56 mais ont les corps de fonctions).
- Autre source de code : github.com/FilRip/RainbowSix_RavenShield (sources .uc, archivé).
- **Ne pas publier** le SDK ni les fichiers extraits du disque Xbox ou du jeu (code et contenus Ubisoft).

### 2.5 Outils (tools\)

- `pkgtool\PkgTool.cs` : tout le travail binaire. Commandes : fixsmcol, smwalk, setbool, copyname, fixheader, info, imports, exports, props, tails, tailsof, leveldump, levelfix, modeltail, fixmodels, blank, actorpad, remap, dropprop, fixframes, addpv, striptext, extract, inject. Compiler : `csc /nologo /out:PkgTool.exe PkgTool.cs`.
- `uetool\UeTool.exe` : décompilation via UELib (`UeTool <paquet> [sortie] [R6RS] [filtre]`, `--scripttext`).
- `ue-explorer\` : UE Explorer 1.6.2 portable. `vgmstream\`, `extract-xiso.exe`.
- `dbg\MiniDbg.cs` : mini débogueur (attrape la première violation d'accès : module+offset, registres, pile). Argument : un fichier texte (exe / ligne de commande / dossier).
- `dbg\BankWatch.cs` : relève, sans débogueur (lecture mémoire), les banques DARE chargées pendant une partie et note chaque changement (`BankWatch <journal.txt>`, attend que le jeu soit lancé, s'arrête à sa fermeture). `dbg\BankTrace.cs` (points d'arrêt sur les fonctions de banques) **ne sert pas** : la DRM Steam ferme le jeu lancé sous débogueur ou dès qu'on s'y attache.
- `xbox\sbtool\SbTool.cs` : banques sonores Ubisoft DARE. `dump`, `build <xbox.SB2> <sortie.SB0> <vgmstream-cli>` (banque PC version 0x0B, sons PCM), `sp0add <SP0 d'origine> <sortie> <SNDDSound3DDLL_ret.dll> <banques…>` (inscrit des banques dans `sounds\MacArthur.SP0`).

## 3. Prochaines étapes

1. Finir le chargement d'Alcatraz dans le jeu (voir « Dernier état »), puis s'y déplacer (console : `open`, `ghost`/`fly` si dispo).
2. ~~Lire correctement `m_StateList` pour garder portes et objets interactifs~~ : fait le 28/12.
3. Remplaçants script pour R6LightBeam, R6LightProjector, R6BlockingVolume, R6RainbowCoverSpot… (paquet de mod plutôt que Engine.Note).
4. ~~Compiler R6Gameplay et brancher les séquences scriptées~~ : fait le 28/12 (objectifs validés en jeu ; otages pas encore vérifiés).
5. ~~Éclairage : recalculer dans UnrealEd~~ : fait le 28/12.
6. Sons (format Xbox) et animations.

## Dernier état (28/12/2026) : Alcatraz Xbox jouable et visible dans le jeu PC

- **Jalon atteint** : la carte s'affiche et se joue (Solo → Mission personnalisée → Alcatraz → Entraînement). Rendu plat (pleine lumière), pas de scénario.
- **Lancer la carte** : `..\Maps\Alcatraz.rsm` + `..\Maps\Alcatraz.ini` (fiche de mission copiée d'Oil_Refinery). Passer par le menu Mods ne marche pas : la carte doit être dans `..\Maps`. Les paquets de décors du mod sont ajoutés en fin de `Paths=` dans `..\system\RavenShield.ini` (original : `_sauvegarde_system_u\RavenShield.ini.avant-xbox`).
- **Fiches de terroristes** : la carte réclame 10 fiches `E3-*.tpt` absentes du PC → créées dans `..\template\` à partir de `MP-Prison.tpt` (copies dans `tools\xbox\template\`). Approximations, pas les fiches Xbox.
- **Nœuds BSP (corrigé le 28/12)** : le ZoneMask est un tableau d'octets précédé de sa longueur (Xbox 16, PC 32), pas un entier à décaler ; NodeFlags vient juste après ; les 3 INT de fin de nœud (iSection, iFirstVertex, iLightMap) sont dans le même ordre ; iLightMap = −1. Tant que c'était faux : carte entièrement noire + effet « galerie des glaces ».
- **Contournements en place** (`tools\xbox\build_alcatraz.ps1`) :
  - portes, objets interactifs, barils : **gardés avec leurs vraies classes depuis le 28/12** (43 R6IORotatingDoor, 108 R6InteractiveObject, 4 R6ExplodingBarel ; `PKG_FORCE` vide, plus de `dropprop m_StateList` ni de remap vers `Engine.Note`). Vérifié en jeu par l'utilisateur : les portes s'affichent et s'ouvrent. Ancienne carte sans portes : `..\Mods\XboxCampaign\Maps\Alcatraz_eclairee_sansportes.rsm` ;
  - `Base` et `Attached` retirés de tous les acteurs (plantage SetBase/Debase) ; `addpv` remet `Level` aux objets qui l'ont perdu ;
  - collision des static meshes : **corrigée le 28/12** (`PkgTool fixsmcol` sur chaque `.usx` de `..\Mods\XboxCampaign\StaticMeshes`, originaux dans `_avant_fixsmcol`). Dans l'arbre de collision (FStaticMeshCollisionNode : 4 index compacts + FBox), la Xbox écrit « aucun » = 65535, le PC −1 ; sinon plantage dans `UStaticMesh::PointCheck`. Le reste du StaticMesh est identique au PC ;
  - éclairage : **recalculé le 28/12 dans UnrealEd** (`..\system\UnrealEd.exe`, fourni avec le jeu, lancé avec SteamAppId). Construire avec `PKG_UNLIT=0`, puis dans la ligne de commande de l'éditeur : `MAP LOAD FILE="..\Maps\Alcatraz.rsm"`, menu Build → Rebuild Lighting Only (pas la géométrie), `MAP SAVE FILE="..\Maps\Alcatraz.rsm"`. L'éditeur met à NULL les ressources introuvables (sons Xbox…). Vérifié en jeu par l'utilisateur. `PKG_UNLIT=1` (surfaces PF_Unlit + `bUnlit`) reste disponible pour une carte jouable sans passer par l'éditeur ; copie pleine lumière : `..\Mods\XboxCampaign\Maps\Alcatraz_pleinelumiere.rsm`.
- **Briefing (28/12)** : `tools\xbox\briefing_alcatraz.ps1` (relançable) ajoute la section `[Alcatraz]` à `..\system\R6Mission.int/.frt` et les 4 objectifs à `R6MissionObjectives.int/.frt` `[Game]` (textes Xbox remis en minuscules, dans `tools\xbox\loc\`, hors dépôt ; **les .frt sont aussi modifiés dans `vf\`**, car le lanceur recopie `vf\*.frt` dans `system` à chaque lancement et écraserait tout ajout fait seulement dans `system` ; originaux `*.avant-briefing` dans `_sauvegarde_system_u`), et crée les plans par défaut `..\Save\Plan\Alcatraz\<type>\XAL_*_ACTION.pln` (copies des plans OIL, carte renommée, point de départ = `R6InsertionZone0`, étage 100). Sans `ID_MENUNAME`, le jeu affiche la carte « Inconnue » ; le bouton de lancement rapide charge `<m_ShortName><m_szDefaultActionPlan>` dans `Save\Plan\<ID_MENUNAME anglais>\<type>`. Images du menu : `RS3Menus.Preview.P_Alcatraz` et `RS3Menus.Briefing.B_Alcatraz` (paquet Xbox converti, 512×128 DXT5) dans `Alcatraz.ini`. Textes sources Xbox : archive UMOD `System/xboxdynamic.umd` (extraction : pied de 20 octets `A3 C5 E3 9F`, puis répertoire nom/position/taille/drapeaux).
- **Vidéo du briefing (28/12)** : `..\Videos\<m_MapName>.bik`, 438×230, lue à sa taille réelle. `tools\xbox\video_alcatraz.ps1` la fabrique depuis `Videos/Alcatraz_Intro.bik` du disque Xbox (640×480 à bandes noires, 20 pistes son = 5 langues × 4) avec RAD Video Tools (`radvideo64 binkc … /Bink1Old /BinkAudio1Deprecated` : le binkw32 du jeu ne lit que l'ancien Bink 1 `BIKi`). Français supposé = pistes 4 + 5.
- **Menu « Campagne Xbox » (28/12)** : pas d'onglet possible sans recompiler `R6Menu.u`, donc via le système de mods. `..\Mods\XboxCampaign.mod` a `m_szCampaignIniFile=XboxCampaign` ; la campagne est `..\Mods\XboxCampaign\Maps\XboxCampaign.ini` (`missions=Alcatraz`, équipiers de la campagne PC ; copie `tools\xbox\XboxCampaign_campagne.ini`). Nom du mod « Campagne Xbox » dans `R6Mod.frt` (system **et** `vf\`) et `R6Mod.int` (ANSI, pas UTF-16). En jeu : Options → Mods → Campagne Xbox, puis Campagne → **Nouvelle campagne** (vérifié par l'utilisateur : mission 1 = Alcatraz). Une sauvegarde de campagne (`Save\campaigns\*.cmp`) garde le nom de sa campagne (`RavenShieldCampaign`…) et la recharge quel que soit le mod. Le jeu 1.60 démarre **toujours** sur RavenShield (ni `CurrentMod` de l'ini ni `MOD=` ne sont lus ; aucun code natif n'appelle `SetCurrentMod`). **Corrigé le 29/12** : la console `RS3RSConsole` (`tools\console\RS3RSConsole.uc`, mon code, compilée par `compile_console.ps1` dans l'environnement du SDK) remplace `PlayerConsole` et, à la première image du menu, active le mod de `[RS3RSConsole.RS3RSConsole] StartMod` comme le bouton « Activer » (`SetCurrentMod` puis `CleanAndChangeMod`). Le lanceur copie le paquet dans `system` et écrit ces deux réglages selon « Mod au lancement » (`ApplyStartMod`, Features.cs). Vérifié : le menu Options → Jeu personnalisé montre Campagne Xbox active dès le démarrage. Original : `system\RavenShield.ini.avant-console`. Image de présélection : `P_Alcatraz` refaite en 230×128 dans le coin haut gauche de la texture 512×128 (`m_RMissionOverview=(X=0,Y=0,W=230,H=128)`), original dans `Mods\XboxCampaign\_avant_fixsmcol\RS3Menus.utx.avant-apercu`. La liste des mods est dans `R6MenuOptionsTab` ; `GetCampaignNameFromParam` des sources FilRip n'existe pas dans les binaires 1.60.
- **Affichage (29/12)** : dgVoodoo force une fenêtre sans bordure à la taille de l'écran (`FullScreenMode=false`, `WindowedAttributes=borderless,fullscreensize`, appliqué par le lanceur). En plein écran exclusif, la touche Windows ou Alt+Tab faisait planter `D3D8.dll` ; en plein écran simulé (`FullscreenAttributes=fake`), Windows redimensionnait la fenêtre au retour et le jeu enchaînait les `SetRes` jusqu'au plantage. Vérifié par l'utilisateur. Alt+Entrée (`ToggleFullscreen`) plante encore : à éviter.
- **Lanceur** : Jouer passe par la DRM Steam, qui fait rouvrir le lanceur par Steam avec le chemin du jeu en argument. Si un lanceur est déjà ouvert, ce second lanceur lance directement le jeu et se ferme (`Main`, R6GoldLauncher.cs). Journal : `launch.log`.
- **Reconstruire la carte** : `tools\xbox\work\Alcatraz.rsm.fixheader` = copie de `Xbox\Alcatraz\Maps\Alcatraz.rsm` passée par `PkgTool fixheader` ; puis `build_alcatraz.ps1` (sortie directe dans `..\Maps`), puis l'éclairage dans UnrealEd (ci-dessus). UnrealEd se pilote à la souris normale ; le jeu, lui, lit la souris en DirectInput : seuls des mouvements relatifs (`mouse_event`) et des touches en scancode (`SendInput`) l'atteignent. Test auto (`run_game.ps1`) : si Steam n'est pas lancé, la DRM ouvre le lanceur au lieu du jeu ; le plantage `Class None` dans `InitGameInfo` est normal (carte chargée, pas de mode de jeu sans le menu). La console (`viewclass`) a fermé le jeu une fois : à éviter pour tester.
- **Script des missions (28/12)** : `R6Gameplay.u` (script Xbox adapté, voir 2.4) est installé dans `..\system` ; la carte garde ses séquences scriptées, déclencheurs et scripts d'événements (plus de `blank` ni de remap des classes R6Gameplay dans `build_alcatraz.ps1` / `alcatraz_rules.txt`). Classes ajoutées pour le PC : `R6MObjWaitForEvent` (objectif validé par un événement : le PC ne prévient pas les objectifs quand le script déclenche un événement, d'où des acteurs `R6XbObjEventListener` portant le nom attendu), `R6XbHostage` (otage posé dans la carte : IA donnée par `FinishInitialization`, son `Event` part quand un Rainbow l'escorte ; Crespo → `R6Hostage_UKX.SuitMesh`), `R6EVENT_ShowMissionObj` (messages « Nouvel objectif / Objectif accompli » via `BroadcastMissionObjMsg`). Mes classes à moi (sans code Ubisoft) sont copiées dans `tools\xbox\R6Gameplay-pc\`. **Vérifié par l'utilisateur** : la mission tourne, les objectifs égouts / douches se valident (résumé de fin). **Pas encore vérifié** : messages d'objectif à l'écran, otages (escorte, fin de mission). Copie de la carte éclairée : `..\Mods\XboxCampaign\Maps\Alcatraz_eclairee_script.rsm`. Manque : voix (banques Xbox `.SB2`/`.SS2`, le PC lit `.SB0` + `.uax`), minuteur d'objectif, flèche vers l'objectif, animations « root motion » (jouées sur place).
- **Voix (28-29/12, chargées sous leur vrai nom ; première réplique entendue)** : `tools\xbox\sons_alcatraz.ps1` (relançable) extrait du disque Xbox les 4 banques `X_Voices_{Script,Clark_Debrief,Hostage1,Hostage2}_M08.SB2` (dossier `fra`), les convertit (`SbTool build` → `..\sounds\int\*.SB0`), convertit les paquets `.uax` (`PkgTool pcsounds` → `..\Mods\XboxCampaign\Sounds`) et inscrit les banques dans `..\sounds\MacArthur.SP0` (original : `MacArthur.SP0.original-pc`). La carte garde ses 32 références de voix (règles `X_Voices_*>Engine` retirées), reconstruite et éclairée (`Alcatraz_eclairee_voix.rsm`). `R6EVENT_Voice` / `R6EventScript` (sources SDK, hors dépôt) demandent les banques (`AddSoundBankName`, `AddAndFindBankInSound`) et écrivent `[XbVoix]` dans le journal.
  - **Formats** : `.uax` = objets Sound : None, FName `DareEvent` (index dans la table des noms : Xbox 0, PC 1 ; sinon le moteur lit un WAV et plante), int identifiant DARE, puis (PC, licence 13) int 0 + octet 0. Banque PC `.SB0` : voir commentaires de `SbTool.cs` (vgmstream `ubi_sb.c`).
  - **MacArthur.SP0** : table des banques à `0x78 + [0x3c]` = 0x2854, taille `[0x38]` (à mettre à jour, sinon plantage `UDareAudioSubsystem::SetViewport`), 256 cases `{int n ; n × (char nom[0x28] ; int localisée)}` ; localisée = 1 → `sounds\int\`. Case = hachage de Pearson du nom **en minuscules**, extension comprise (`SNDDSound3DDLL_ret.dll+0x3750`, table de 256 int à +0x48138 ; vérifié sur les 368 noms). Une banque absente de cette liste n'est jamais chargée.
  - **Code lu dans les DLL** : `DareAudio::AddSoundBank(nom, type)` ne fait que mettre le nom en file ; une boucle (`DareAudio.dll+0x61B0`) appelle `SND_fn_bLoadBank(nom)` (+0x4240 de SNDDSound3D : ajoute « .SB0 », `ResolveFileName`, ouvre le fichier). Le jeu PC charge la banque de Clark (`m_InGameVoiceClarkBankName` de la fiche de mission) et joue `m_PlayMissionIntro` seulement en campagne, au lancement de l'action (`R6Console`, `CreateInGameMenus`).
  - **Ce qui est prouvé** : en copiant notre banque **à la place** de `sounds\int\Voices_Clark_Mission15.SB0` (fiche : `m_InGameVoiceClarkBankName="Voices_Clark_Mission15"`), Clark parle (réplique Xbox `Play_08_Clark_01`, mise en `m_PlayMissionIntro` dans `..\Maps\Alcatraz.ini`, ligne de test à garder ou retirer). Donc banque et `.uax` sont bons.
  - **Cause trouvée (29/12) : le dossier de langue.** Le moteur sonore cherche les banques localisées (voix) dans `sounds\<Language>` (+0x5DB30 de SNDDSound3D, puis `..\Sounds\High\<langue>\` et `..\Sounds\<langue>\`). Avec l'option Français du lanceur, `Language=frt`, or le jeu Steam n'a que `sounds\int` : **aucune voix ne se chargeait**, ni les nôtres ni celles du jeu PC (Clark, équipe, terroristes ; banques bloquées à l'état 0 dans la file de DareAudio). Correction : `sounds\frt` = jonction vers `sounds\int`, créée par le lanceur (`EnsureVoiceFolder`, R6GoldLauncher.cs) quand la langue est le français. Vérifié avec `BankWatch` : `X_Voices_Script_M08` et `X_Voices_Clark_DebriefM08` sont chargées dès le chargement d'Alcatraz.
  - **File de DareAudio** (lue par `BankWatch`) : objet `UDareAudioSubsystem` (vptr = DareAudio.dll+0x8340), TMap nom → banque à +0x40 ; banque : état +0xC (0 à charger, 1 chargée, 2 à décharger), type +0x10 (0 Fix, 1 UC, 2 Map, 3 Gun). `CleanUp` (DareAudio+0x61B0) charge les banques à l'état 0 ; `SetBankInfo` marque à décharger les banques non fixes ; `RegisterSound` ne met en file que les sons `DareGen`.
- **Voix, 29/12 : première réplique de Clark entendue par l'utilisateur** (intro au lancement de l'action). **Pas encore vérifié** : les répliques du script au fil de la mission (`R6EVENT_Voice`, journal `[XbVoix] <son> duree=`). Ligne de test encore dans `..\Maps\Alcatraz.ini` : `m_InGameVoiceClarkBankName="X_Voices_Script_M08"` et `m_PlayMissionIntro=Sound'X_Voices_Script_M08.Play_08_Clark_01'` (intro de Clark au lancement de l'action, peut faire doublon avec le script Xbox).
- **Voix françaises des équipiers (29/12, vérifié par l'utilisateur)** : `tools\xbox\voix_equipe.ps1` (relançable). Le disque Xbox a les voix françaises de Weber, Price et Loiselle (`X_Voices_<nom>.SB2`, sons dans `HD_Stream.LS2`). `SbTool merge` garde chaque banque PC et redirige les répliques qui ont un équivalent Xbox (même nom à l'acteur près, ou table `$alias` du script) : `Voices_3rdPersonRainbow` 33/34 et `Voices_Common_3rd` 4/4 (tirage entre les trois voix), `Voices_1rstPersonRainbow` 38/50 et `Voices_Common_1rst` 4/4 (voix du joueur = Price ; restent en anglais : codes Go, fenêtres, tir de précision, état de l'équipe, `RainbowDown`, `Team_Unknown_Host`) `sounds\frt` devient un vrai dossier : liens physiques vers `sounds\int` sauf les banques françaises (relancer le script après avoir ajouté une banque dans `int`). Pas de banque Xbox pour Chavez (le joueur) : sa voix est celle de Price.
- **Couloir scripté (29/12, vérifié par l'utilisateur : « ils courent »)** : sur Xbox, chaque zone d'apparition (`R6DZonePoint`) a un `m_PawnTag`, l'étiquette donnée au terroriste qu'elle crée ; les séquences (`R6ScriptedSequence.m_PawnTag`) cherchent un pion portant cette étiquette. Le PC ne connaît pas cette propriété (d'où « There is no linked pawn (FirstHallwayRunner_Terro) »). `PkgTool copyname` la recopie dans le `Tag` de la zone (21 zones ; étape de `build_alcatraz.ps1`, ou sur la carte éclairée avec la carte Xbox en 6e argument, car UnrealEd perd `m_PawnTag`), et `R6ScriptedSequence.TagZoneTerrorists` donne ce Tag aux terroristes vivants de la zone au déclenchement. Journal : `[XbSeq] <séquence> declenchee par <acteur> pion=<étiquette>`. Les séquences qui finissent par « go to action spot » (`R6ACTION_GotoActionSpot`) rendent volontairement le terroriste à son IA. Carte avant ce changement : `Mods\XboxCampaign\Maps\Alcatraz_eclairee_avant_pawntag.rsm`.
- **Prochaines étapes, dans l'ordre** : vérifier les otages et la fin de mission ; voix des terroristes (`Voices_Terro_*` encore redirigées vers Engine) ; séquences scriptées sans pion lié (`FirstHallwayRunner_Terro*`, journal : « There is no linked pawn ») ; modèles Xbox manquants (`R6SFX_SM.Other.ChimicalBottle_*`, vitres `R6ActionObjects.Breakable_Glass.*`).

## État précédent (27/12/2026)

- **Alcatraz se charge entièrement dans le jeu PC** (`LoadLevel` passe : tous les objets sont lus). Classes « forcées » dans `actorpad` (`PKG_FORCE`) : `R6IORotatingDoor,R6InteractiveObject,R6ExplodingBarel`, plus `dropprop * m_StateList`.
- Blocage suivant : `InitGameInfo` cherche une classe de jeu vide (`Class None.`). R6 ignore `?Game=` dans l'URL : la classe vient du menu (`R6Console.Master.m_StartGameInfo.m_GameMode`). Il faut donc lancer Alcatraz depuis **Solo → Mission personnalisée**.
- Pour que ce menu liste Alcatraz : `..\Mods\XboxCampaign.mod` (copie de RavenShield.mod, `m_szCampaignDir=XboxCampaign`, `m_aExtraPaths`), `CurrentMod=XboxCampaign` dans `XboxCampaign.ini`, et `..\Mods\XboxCampaign\Maps\Alcatraz.ini` (description de mission copiée d'Oil_Refinery.ini). Le menu lit `..\maps\` puis `..\Mods\<m_szCampaignDir>\maps\` (`R6Console.uc`, ligne ~1850 des sources FilRip). **Pas encore vérifié** que la carte apparaît dans le menu.
- La carte Xbox d'origine passée par `fixheader` est à régénérer depuis l'image disque (`PkgTool extract` + `fixheader`) dans `tools\xbox\work\`.
- Dépôt GitHub cible : github.com/xxvincent14xx/RS3RS-Ultimate-Edition (public). Git for Windows installé le 28/12/2026 ; le dépôt local est ce dossier.
