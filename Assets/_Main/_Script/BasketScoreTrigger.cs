using System.Collections.Generic;
using UnityEngine;

public class BasketScoreTrigger : MonoBehaviour
{
    [SerializeField] private string basketballTag = "basketball";
    [SerializeField] private int scoreAmount = 1;

    [Tooltip("Assign your ScoreManager (the script will call AddScore).")]
    [SerializeField] private ScoreManager scoreManager;

    [Tooltip("Assign the Player so we can notify it when a ball scores (for audio).")]
    [SerializeField] private Player player;

    [Header("Scoring Direction")]
    [Tooltip("Only score when the ball crosses the plane while moving downward and the ball is above the trigger surface.")]
    [SerializeField] private bool requireFromAboveAndDescending = true;

    [Tooltip("If true, store balls that already scored to prevent double scoring.")]
    [SerializeField] private bool preventDoubleScoring = true;

    [Tooltip("If true, allow the same ball to score again after it exits the trigger area.")]
    [SerializeField] private bool clearScoreMarkOnTriggerExit = true;

    private readonly HashSet<int> scoredBallRoots = new HashSet<int>();

    private void Reset()
    {
        // Helpful reminder: for OnTriggerEnter to work, your collider must be a trigger.
        // (Unity can't enforce this automatically here.)
        // Add nothing else.
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag(basketballTag)) return;
        if (scoreManager == null) return;

        int ballRootId = other.transform.root.GetInstanceID();
        if (preventDoubleScoring && scoredBallRoots.Contains(ballRootId)) return;

        if (requireFromAboveAndDescending)
        {
            if (!IsBallCrossingFromAboveDescending(other)) return;
        }

        scoreManager.AddScore(scoreAmount);

        BallShotState ballState = null;
        if (other.attachedRigidbody != null)
        {
            ballState = other.attachedRigidbody.GetComponent<BallShotState>();
            if (ballState != null)
            {
                ballState.MarkScored();
            }
        }

        if (player != null)
        {
            player.OnBallScored(ballState);
        }

        if (preventDoubleScoring)
        {
            scoredBallRoots.Add(ballRootId);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (!clearScoreMarkOnTriggerExit) return;
        if (!other.CompareTag(basketballTag)) return;

        if (preventDoubleScoring)
        {
            scoredBallRoots.Remove(other.transform.root.GetInstanceID());
        }
    }

    private bool IsBallCrossingFromAboveDescending(Collider other)
    {
        // Treat this object's local "up" as the hoop/plane normal.
        Vector3 planeNormal = transform.up;

        // Positive means above the plane in direction of planeNormal.
        float signedHeight = Vector3.Dot(other.transform.position - transform.position, planeNormal);
        if (signedHeight <= 0f) return false;

        Rigidbody rb = other.attachedRigidbody;
        if (rb == null) return true; // if no rigidbody, we just rely on above-check.

        // Descending means moving opposite to planeNormal.
        float velocityAlongNormal = Vector3.Dot(rb.linearVelocity, planeNormal);
        return velocityAlongNormal < 0f;
    }
}

