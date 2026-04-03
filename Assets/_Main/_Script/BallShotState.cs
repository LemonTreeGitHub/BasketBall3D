using UnityEngine;

public class BallShotState : MonoBehaviour
{
    public bool InFlight { get; private set; }
    public bool ScoredThisFlight { get; private set; }
    public bool FailHandledThisFlight { get; private set; }

    public void StartNewFlight()
    {
        InFlight = true;
        ScoredThisFlight = false;
        FailHandledThisFlight = false;
    }

    public void MarkScored()
    {
        ScoredThisFlight = true;
        InFlight = false;
    }

    public void MarkFailHandled()
    {
        FailHandledThisFlight = true;
        InFlight = false;
    }
}
