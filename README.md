# RS3RS Ultimate Edition

Launcher pour **Tom Clancy's Rainbow Six 3 Gold** (Raven Shield 1.60, version Steam), et essai de portage de la campagne de la version Xbox dans le moteur PC.

## Le launcher

Interface plein écran ou fenêtrée, utilisable au clavier, à la souris et à la manette :

- réglages du jeu (résolution, détails, champ de vision) et de dgVoodoo2 ;
- traducteur manette → clavier/souris, avec les ordres d'équipe ;
- mods, packs de cartes de la communauté, ReShade, DSOAL (son EAX), OpenRVS (multijoueur) ;
- galerie de captures, progression de la campagne et succès, Discord Rich Presence ;
- onglet Xbox : lance ton image du jeu Xbox dans l'émulateur xemu.

### Installation

1. Copier ce dossier dans le dossier du jeu : `...\steamapps\common\Rainbow Six 3 Gold\R6GoldLauncher`.
2. Lancer `R6GoldLauncher.exe`. Dans l'onglet Système, « Lancer depuis Steam » remplace le bouton Jouer de Steam par ce launcher.

dgVoodoo2, ReShade, DSOAL et OpenRVS ne sont pas fournis : le launcher indique où les télécharger.

### Compiler

Avec le compilateur C# de .NET Framework 4, depuis ce dossier :

```powershell
& "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /codepage:65001 /optimize+ "/win32icon:..\RavenShield.ico" /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /out:R6GoldLauncher.exe R6GoldLauncher.cs LauncherUi.cs Features.cs Discord.cs PadMapper.cs Audio.cs Updates.cs
```

## Campagne Xbox (expérimental)

Le but : jouer les cartes de Rainbow Six 3 Xbox dans le jeu PC, à partir de **ta propre** image disque. Aucun fichier du jeu ni du disque n'est fourni ici.

### État au 28/12/2026

La carte **Alcatraz** de la version Xbox se joue dans le jeu PC (Solo → Mission personnalisée → Alcatraz) :

| Fonctionne | Manque encore |
|---|---|
| Géométrie, textures et objets 3D | Portes et objets interactifs (remplacés par des repères invisibles) |
| Collision du décor | Images de planification du briefing |
| Éclairage recalculé dans UnrealEd (211 lumières) | Scénario Xbox : terroristes scriptés, objectifs, dialogues |
| Apparition des terroristes (fiches approximatives) | Sons de la version Xbox |

### Comment c'est fait

1. Extraire la carte et ses paquets de ton image disque Xbox (`PkgTool extract`).
2. Convertir les paquets au format PC : en-tête (`fixheader`), géométrie BSP (`fixmodels`), arbres de collision des objets 3D (`fixsmcol`).
3. Convertir la carte avec `tools/xbox/build_alcatraz.ps1` : remplacement des classes absentes du PC, correction des acteurs et du niveau.
4. Ouvrir la carte dans UnrealEd (fourni avec le jeu), **Build → Rebuild Lighting Only**, enregistrer.

Les différences de format Xbox → PC découvertes en chemin, la procédure complète et la suite sont dans [CLAUDE.md](CLAUDE.md).

Outils (`tools/`) :

| Dossier | Rôle |
|---|---|
| `pkgtool` | conversion des paquets Unreal 2 Xbox vers le format PC (commandes décrites en tête de `PkgTool.cs`) |
| `xbox` | script de conversion d'Alcatraz, règles de remplacement des classes, tests en jeu |
| `uetool` | décompilation des scripts avec [UELib](https://github.com/EliotVU/Unreal-Library) (licence MIT) |
| `dbg` | mini débogueur pour localiser les plantages du jeu |
| `ue-explorer` | [UE Explorer](https://github.com/UE-Explorer/UE-Explorer) 1.6.2 portable (voir `license.html`) |
| `vgmstream` | [vgmstream](https://github.com/vgmstream/vgmstream), extraction de la musique du jeu (voir `COPYING`) |

## Avertissement

Projet de fan, sans lien avec Ubisoft. Rainbow Six est une marque d'Ubisoft Entertainment. Il faut posséder le jeu PC et, pour la partie Xbox, son propre disque.
