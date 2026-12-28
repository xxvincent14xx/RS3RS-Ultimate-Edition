// Acteur invisible pose par R6MObjWaitForEvent : son Tag est le nom de l'evenement attendu.
class R6XbObjEventListener extends Info;

var R6MObjWaitForEvent m_Objective;
var bool m_bSuccess;

event Trigger(Actor Other, Pawn EventInstigator)
{
	if(m_Objective != none)
	{
		m_Objective.EventTriggered(m_bSuccess);
	}
}
