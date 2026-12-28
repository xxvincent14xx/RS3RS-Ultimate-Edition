// Objectif Xbox R6Game.R6MObjWaitForEvent, refait pour le PC dans R6Gameplay (la carte est redirigee vers cette classe).
// Sur Xbox, Actor.TriggerEvent prevenait le gestionnaire d'objectifs (GameInfo.EventTriggered) ; le PC ne le fait pas.
// Ici, Init() pose deux acteurs invisibles qui portent les noms d'evenement attendus : TriggerEvent les declenche.
class R6MObjWaitForEvent extends R6MissionObjectiveBase
	editinlinenew
	hidecategories(Object);

var() name m_failedTag;
var() name m_succesTag;
var() name m_objLocationTag;   // Xbox : repere de position de l'objectif (fleche du HUD)
var() name m_objTag;           // Xbox : nom de l'objectif (R6EVENT_RemoveObjective)

function Init()
{
	local R6XbObjEventListener L;

	if(m_mgr == none)
	{
		return;
	}
	if(m_succesTag != 'None')
	{
		L = m_mgr.Spawn(class'R6XbObjEventListener', , m_succesTag);
		if(L != none)
		{
			L.m_Objective = self;
			L.m_bSuccess = true;
		}
	}
	if(m_failedTag != 'None')
	{
		L = m_mgr.Spawn(class'R6XbObjEventListener', , m_failedTag);
		if(L != none)
		{
			L.m_Objective = self;
			L.m_bSuccess = false;
		}
	}
	if(m_bShowLog)
	{
		logX("R6MObjWaitForEvent " $ m_szDescriptionInMenu $ " attend " $ string(m_succesTag) $ " / echec " $ string(m_failedTag));
	}
}

function EventTriggered(bool bSuccess)
{
	local R6AbstractGameInfo G;

	if(m_bCompleted || m_bFailed || R6MissionObjectiveMgr(m_mgr) == none)
	{
		return;
	}
	Log("R6MObjWaitForEvent " $ m_szDescriptionInMenu $ " : " $ string(bSuccess));
	R6MissionObjectiveMgr(m_mgr).SetMissionObjCompleted(self, bSuccess, true);
	// le PC ne verifie la fin de mission que sur certains evenements (mort, otage secouru...) : on la verifie ici
	G = R6MissionObjectiveMgr(m_mgr).m_gameInfo;
	if(G != none && G.CheckEndGame(none, ""))
	{
		G.EndGame(none, "");
	}
}

defaultproperties
{
	m_bVisibleInMenu=true
	m_bIfFailedMissionIsAborted=true
	m_szDescription="Wait for event"
}
