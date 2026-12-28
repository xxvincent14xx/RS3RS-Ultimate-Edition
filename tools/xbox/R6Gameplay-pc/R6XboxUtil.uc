class R6XboxUtil extends Object;


// Remplace la fonction native Xbox Actor.GetLocalPlayerController()
static function PlayerController GetLocalPC(Actor A)
{
	local Controller C;

	if(A == none)
	{
		return none;
	}
	for(C = A.Level.ControllerList; C != none; C = C.nextController)
	{
		if(PlayerController(C) != none && PlayerController(C).Player != none)
		{
			return PlayerController(C);
		}
	}
	return none;
}

// Xbox : R6RainbowTeam.GetRainbow(iOperativeID) (absent du PC)
static function R6Rainbow GetRainbow(R6RainbowTeam T, int iOperativeID)
{
	local int i;

	if(T == none)
	{
		return none;
	}
	for(i = 1; i < T.m_iMemberCount; i++)
	{
		if(T.m_Team[i] != none && T.m_Team[i].m_iOperativeID == iOperativeID)
		{
			return T.m_Team[i];
		}
	}
	return none;
}

// R6Pawn.eMovementPace : numerotation Xbox (None, CrouchWalk, CrouchRun, Walk, Run) -> PC (None, Prone, CrouchWalk, CrouchRun, Walk, Run)
static function R6Pawn.eMovementPace PCPace(byte XboxPace)
{
	switch(XboxPace)
	{
		case 1: return PACE_CrouchWalk;
		case 2: return PACE_CrouchRun;
		case 3: return PACE_Walk;
		case 4: return PACE_Run;
	}
	return PACE_None;
}

// Xbox : LevelInfo.m_playerList (absent du PC) ; on parcourt Level.ControllerList
static function int NumPlayers(Actor A)
{
	local Controller C;
	local int n;

	for(C = A.Level.ControllerList; C != none; C = C.nextController)
	{
		if(PlayerController(C) != none)
		{
			n++;
		}
	}
	return n;
}

static function PlayerController GetPlayer(Actor A, int i)
{
	local Controller C;
	local int n;

	for(C = A.Level.ControllerList; C != none; C = C.nextController)
	{
		if(PlayerController(C) != none)
		{
			if(n == i)
			{
				return PlayerController(C);
			}
			n++;
		}
	}
	return none;
}

// Xbox : R6Pawn.m_szSpecialAnimName ; sur PC il n'existe que dans R6Terrorist
static function SetSpecialAnimName(Pawn P, name N)
{
	if(R6Terrorist(P) != none)
	{
		R6Terrorist(P).m_szSpecialAnimName = N;
	}
}

// Xbox : R6RainbowTeam.TeamInvincible (absent du PC)
static function TeamInvincible(R6RainbowTeam T)
{
	local int i;

	if(T == none)
	{
		return;
	}
	for(i = 1; i < T.m_iMemberCount; i++)
	{
		if(T.m_Team[i] != none && T.m_Team[i].Controller != none)
		{
			T.m_Team[i].Controller.bGodMode = true;
		}
	}
}

// Xbox : R6PlayerController.ClarkVoiceCommunication (absent du PC)
static function ClarkVoice(PlayerController P, Sound S, optional bool bStop)
{
	local R6Pawn SoundPawn;

	if(P == none || S == none)
	{
		return;
	}
	if(bStop)
	{
		P.StopSound(S);
		return;
	}
	if(P.bOnlySpectator)
	{
		SoundPawn = R6Pawn(P.ViewTarget);
	}
	else
	{
		SoundPawn = R6Pawn(P.Pawn);
	}
	if(SoundPawn != none)
	{
		SoundPawn.PlayVoices(S, SLOT_Speak, 4);
	}
}
