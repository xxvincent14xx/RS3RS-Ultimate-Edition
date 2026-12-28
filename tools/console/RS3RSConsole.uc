//=============================================================================
// RS3RSConsole : console du jeu (PlayerConsole) qui active au demarrage le mod choisi dans le lanceur.
// Raven Shield 1.60 demarre toujours sur RavenShield : CurrentMod de RavenShield.ini n'est pas lu. Le lanceur ecrit
// le mot-cle du mod dans [RS3RSConsole.RS3RSConsole] StartMod ; a la premiere image du menu, on fait la meme chose
// que le bouton « Activer » de Options > Jeu personnalise (SetCurrentMod puis CleanAndChangeMod).
// Code du projet RS3RS Ultimate Edition (pas de code Ubisoft).
//=============================================================================
class RS3RSConsole extends R6Console
	config;

var config string StartMod;
var bool m_bStartModDone;

state UWindow
{
	function PostRender(Canvas Canvas)
	{
		super.PostRender(Canvas);
		if(!m_bStartModDone && Root != none)
		{
			m_bStartModDone = true;
			ActivateStartMod();
		}
	}
}

function ActivateStartMod()
{
	local R6ModMgr M;
	local array<UWindowRootWindow.eGameWidgetID> L;
	local int i;
	local bool bFound;

	M = class'Actor'.static.GetModMgr();
	if(StartMod == "" || M == none || M.m_pCurrentMod == none || M.m_pCurrentMod.m_szKeyWord ~= StartMod)
		return;
	for(i = 0; i < M.m_aMods.Length; i++)
		if(M.m_aMods[i].m_szKeyWord ~= StartMod)
			bFound = true;
	if(!bFound || ViewportOwner == none || ViewportOwner.Actor == none)
	{
		Log("RS3RSConsole : mod introuvable " $ StartMod);
		return;
	}
	Log("RS3RSConsole : activation du mod " $ StartMod);
	M.m_szPendingModName = StartMod;
	M.SetCurrentMod(StartMod, ViewportOwner.Actor.Level, true, self, ViewportOwner.Actor.XLevel);
	L[0] = MainMenuWidgetID;
	CleanAndChangeMod(L);
}
