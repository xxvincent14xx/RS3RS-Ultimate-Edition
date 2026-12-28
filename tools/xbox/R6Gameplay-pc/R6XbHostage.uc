// Otage pose dans une carte Xbox (R6Engine.R6Hostage y est concret ; sur PC il est abstrait et les otages
// sont crees par les zones de deploiement). La carte est redirigee vers cette classe.
//  - donne son IA a l'otage (sur PC, la zone de deploiement appelle FinishInitialization apres l'avoir cree) ;
//  - Xbox : un otage "securise" declenchait son Event (m_bTriggerActionWhenSecured). PC : on declenche
//    l'Event des qu'un membre de Rainbow l'escorte.
class R6XbHostage extends R6HostagePawn;

var() bool m_bCanBeSecured;
var() bool m_bTriggerActionWhenSecured;
var bool m_bXbSecuredSent;
var float m_fXbCheck;

simulated event Tick(float DeltaTime)
{
	super.Tick(DeltaTime);
	if(Role < ROLE_Authority)
	{
		return;
	}
	m_fXbCheck += DeltaTime;
	if(m_fXbCheck < 0.5)
	{
		return;
	}
	m_fXbCheck = 0.0;
	if(m_controller == none && IsAlive())
	{
		FinishInitialization();
	}
	if(!m_bXbSecuredSent && m_escortedByRainbow != none && IsAlive())
	{
		m_bXbSecuredSent = true;
		Log("R6XbHostage " $ string(self) $ " escorte : evenement " $ string(Event));
		if(Event != 'None')
		{
			TriggerEvent(Event, self, m_escortedByRainbow);
		}
	}
}

defaultproperties
{
	m_bCanBeSecured=true
	m_bTriggerActionWhenSecured=true
}
