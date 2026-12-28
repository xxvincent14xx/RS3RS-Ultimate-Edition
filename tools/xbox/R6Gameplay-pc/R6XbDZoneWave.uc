// Vague de renforts des cartes Xbox (R6DZoneWave, gere en natif sur Xbox, absent du PC).
// Les terroristes de depart sont ceux des zones m_aStartingPoint ; quand il en reste au plus m_RemainingTrigger
// de vivants, m_NumberInWave renforts apparaissent sur une zone de m_aSpawningPoint (FirstInit de la zone PC)
// et partent a la chasse, jusqu'a m_iMinTerrorist..m_iMaxTerrorist terroristes en tout.
// Trigger arrete la vague. m_bTriggerWhenLastTerroristDies : Event quand le dernier meurt.
class R6XbDZoneWave extends Info
	placeable;

struct IntRange
{
	var() int Min;
	var() int Max;
};

var() array<R6DZonePoint> m_aSpawningPoint;
var() array<R6DZonePoint> m_aStartingPoint;
var() IntRange m_NumberInWave;
var() IntRange m_RemainingTrigger;
var() int m_iMinTerrorist;
var() int m_iMaxTerrorist;
var() int m_NbToAddInVeteran;
var() int m_NbToAddInElite;
var() bool m_bTriggerWhenLastTerroristDies;
var() R6DeploymentZone.STTemplate m_Template[5];

var bool m_bStarted;
var bool m_bStopped;
var bool m_bDone;
var int m_iTotal;
var int m_iNbSpawned;
var int m_iNextTrigger;
var float m_fWaited;

function int RandIn(IntRange R)
{
	if(R.Max <= R.Min) return R.Min;
	return R.Min + Rand(R.Max - R.Min + 1);
}

function PostBeginPlay()
{
	Super.PostBeginPlay();
	SetTimer(1.0, true);
}

event Trigger(Actor Other, Pawn EventInstigator)
{
	m_bStopped = true;
	Log("[XbVague] " $ string(Name) $ " arretee par " $ string(Other));
}

function int CountZone(R6DZonePoint Z, bool bAlive)
{
	local int i, n;

	if(Z == none) return 0;
	for(i = 0; i < Z.m_aTerrorist.Length; i++)
	{
		if(Z.m_aTerrorist[i] != none && (!bAlive || Z.m_aTerrorist[i].IsAlive())) n++;
	}
	return n;
}

function int CountAll(bool bAlive)
{
	local int i, n;

	for(i = 0; i < m_aStartingPoint.Length; i++) n += CountZone(m_aStartingPoint[i], bAlive);
	for(i = 0; i < m_aSpawningPoint.Length; i++) n += CountZone(m_aSpawningPoint[i], bAlive);
	return n;
}

function int SpawnOne(R6DZonePoint Z)
{
	local int i, before;
	local R6Terrorist T;
	local R6GameInfo G;

	if(Z == none) return 0;
	before = Z.m_aTerrorist.Length;
	if(Z.m_Template[0].m_szName == "")
	{
		for(i = 0; i < 5; i++) Z.m_Template[i] = m_Template[i];
	}
	Z.m_iMinTerrorist = 1;
	Z.m_iMaxTerrorist = 1;
	Z.m_bAlreadyInitialized = false;
	Z.FirstInit();
	G = R6GameInfo(Level.Game);
	for(i = before; i < Z.m_aTerrorist.Length; i++)
	{
		T = Z.m_aTerrorist[i];
		if(T == none) continue;
		T.m_eStrategy = STRATEGY_Hunt;
		if(G != none) G.m_listAllTerrorists[G.m_listAllTerrorists.Length] = T;
	}
	return Z.m_aTerrorist.Length - before;
}

event Timer()
{
	local int alive, n, i, got;

	if(m_bDone) return;
	if(!m_bStarted)
	{
		// attendre que le jeu ait cree les terroristes de depart (R6GameInfo.SpawnAI)
		m_fWaited += 1.0;
		if(CountAll(false) == 0 && m_fWaited < 10.0) return;
		m_bStarted = true;
		if(m_iMaxTerrorist < m_iMinTerrorist) m_iMaxTerrorist = m_iMinTerrorist;
		m_iTotal = m_iMinTerrorist + Rand(m_iMaxTerrorist - m_iMinTerrorist + 1);
		m_iNbSpawned = CountAll(false);
		m_iNextTrigger = RandIn(m_RemainingTrigger);
		Log("[XbVague] " $ string(Name) $ " depart=" $ string(m_iNbSpawned) $ " total=" $ string(m_iTotal) $ " renfort a " $ string(m_iNextTrigger) $ " vivants");
	}
	alive = CountAll(true);
	if(!m_bStopped && m_iNbSpawned < m_iTotal && alive <= m_iNextTrigger && m_aSpawningPoint.Length > 0)
	{
		n = Min(Max(RandIn(m_NumberInWave), 1), m_iTotal - m_iNbSpawned);
		for(i = 0; i < n; i++)
		{
			got = SpawnOne(m_aSpawningPoint[Rand(m_aSpawningPoint.Length)]);
			m_iNbSpawned += Max(got, 1);
			alive += got;
		}
		m_iNextTrigger = RandIn(m_RemainingTrigger);
		Log("[XbVague] " $ string(Name) $ " renfort de " $ string(n) $ " (" $ string(m_iNbSpawned) $ "/" $ string(m_iTotal) $ ")");
	}
	if((m_bStopped || m_iNbSpawned >= m_iTotal) && alive == 0)
	{
		m_bDone = true;
		SetTimer(0, false);
		Log("[XbVague] " $ string(Name) $ " terminee");
		if(m_bTriggerWhenLastTerroristDies) TriggerEvent(Event, self, none);
	}
}

defaultproperties
{
	m_NumberInWave=(Min=1,Max=2)
	m_RemainingTrigger=(Min=1,Max=1)
	m_iMinTerrorist=4
	m_iMaxTerrorist=4
}
