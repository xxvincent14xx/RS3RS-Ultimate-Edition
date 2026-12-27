# Convertit la carte Xbox Alcatraz pour le jeu PC. Entree : work\Alcatraz.rsm.fixheader (PkgTool extract + fixheader depuis l'image disque).
$here = Split-Path -Parent $MyInvocation.MyCommand.Path; $tools = Split-Path -Parent $here; $root = Split-Path -Parent (Split-Path -Parent $tools)
$env:PKG_FORCE = "R6IORotatingDoor,R6InteractiveObject,R6ExplodingBarel"; $env:PKG_BLANK = ""; $env:PKG_UNLIT = "1"
$s="$here\work"; $m="$root\Mods\XboxCampaign"; $g="$root\system"; $t="$tools\pkgtool\PkgTool.exe"
Copy-Item "$s\Alcatraz.rsm.fixheader" "$m\Maps\Alcatraz.rsm" -Force
& $t fixmodels "$m\Maps\Alcatraz.rsm"
& $t blank "$m\Maps\Alcatraz.rsm" "R6ACTION_GotoActionSpot,R6ACTION_SetMouvementPace,R6EVENT_Voice,R6ACTION_ShootTarget,R6SBPatch,R6EVENT_ShowMissionObj,R6EVENT_DoorAction,R6ACTION_TurnTowardPoint,R6ACTION_WaitForAnimEnd,R6ACTION_PlayAnim,R6EVENT_TriggerEvent,R6ACTION_MoveToPoint,R6SBChain,R6ACTION_MoveToPlayer,R6ACTION_ThrowGrenade,R6ACTION_WaitForTimer,R6EVENT_PlayerTeamAction,$env:PKG_BLANK"
& $t actorpad "$m\Maps\Alcatraz.rsm" "R6ACTION_GotoActionSpot,R6ACTION_SetMouvementPace,R6EVENT_Voice,R6ACTION_ShootTarget,R6SBPatch,R6EVENT_ShowMissionObj,R6EVENT_DoorAction,R6ACTION_TurnTowardPoint,R6ACTION_WaitForAnimEnd,R6ACTION_PlayAnim,R6EVENT_TriggerEvent,R6ACTION_MoveToPoint,R6SBChain,R6ACTION_MoveToPlayer,R6ACTION_ThrowGrenade,R6ACTION_WaitForTimer,R6EVENT_PlayerTeamAction,ReachSpec,SpriteEmitter,MeshEmitter,BeamEmitter,SparkEmitter,LevelSummary,KarmaParamsSkel,KarmaParamsCollision,KarmaParams,R6MObjWaitForEvent,Level,StaticMeshInstance,Model,Polys,R6InteractiveObjectActionGoto,R6InteractiveObjectActionLoopAnim,R6InteractiveObjectActionLoopRandomAnim" $env:PKG_FORCE
& $t dropprop "$m\Maps\Alcatraz.rsm" "*" "m_StateList,Base,Attached"
& $t remap "$m\Maps\Alcatraz.rsm" "$here\alcatraz_rules.txt"
& $t levelfix "$m\Maps\Alcatraz.rsm"
& $t fixframes "$m\Maps\Alcatraz.rsm"
& $t addpv "$m\Maps\Alcatraz.rsm"
& $t dropprop "$m\Maps\Alcatraz.rsm" "StaticMeshActor" "bCollideActors,bBlockActors,bBlockPlayers"
& $t setbool "$m\Maps\Alcatraz.rsm" "StaticMeshActor" "bCollideActors,bBlockActors,bBlockPlayers" 0
& $t setbool "$m\Maps\Alcatraz.rsm" "StaticMeshActor" "bUnlit" 1
Move-Item "$m\Maps\Alcatraz.rsm" "$m\..\..\Maps\Alcatraz.rsm" -Force
