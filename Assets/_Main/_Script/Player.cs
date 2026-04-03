using UnityEngine;
using UnityEngine.UI;

public class Player : MonoBehaviour
{
    [SerializeField] private float moveSpeed = 5f;

    [Header("Movement")]
    [Tooltip("If true, WASD movement uses the camera rotation (so up/down view affects movement direction).")]
    [SerializeField] private bool moveUsesCameraRotation = true;
    [Tooltip("If true, movement will be flattened to the XZ plane (ignores camera pitch for movement).")]
    [SerializeField] private bool flattenMovementToXZ = true;

    private bool lockAndHideCursor = true;

    [Tooltip("Assign the camera Transform (it should be a child of this player).")]
    [SerializeField] private Transform cameraTransform;
    private float mouseSensitivity = 2f;
    private float minPitch = -80f;
    private float maxPitch = 80f;
    private bool invertY = false;

    private float yaw;   // degrees
    private float pitch; // degrees

    // Preserve original transforms so startup doesn't override the designer's camera/player rotation.
    private Quaternion playerBaseRotation;
    private float playerBaseYaw;
    private float cameraBaseYaw;
    private float cameraBaseRoll;

    [Header("Pickup")]
    [Tooltip("UI Image in the centre of the screen used as the pickup sprite.")]
    [SerializeField] private Image pickupSprite;
    [Tooltip("Maximum distance at which the ball can be picked up.")]
    private float pickupRange = 3f;
    [Tooltip("Where to hold the picked-up ball relative to the camera (x/y/z in camera local space).")]
    [SerializeField] private Vector3 ballCameraOffset = new Vector3(0f, -0.1f, 1.5f);

    private Vector3 pickupSpriteDefaultScale = Vector3.one;
    private Transform lookedAtBall;
    private Transform heldBall;
    private bool canPickup;

    private float pickupLerpDuration = 0.25f;

    private bool isLerpingBall;
    private float ballLerpElapsed;
    private Vector3 ballLerpStartLocalPos;
    private Quaternion ballLerpStartLocalRot;

    private float shootCooldown = 0.15f;

    [Header("Basket Aim")]
    [Tooltip("Target to shoot at (put an empty at the centre of the hoop).")]
    [SerializeField] private Transform hoopTarget;

    [Header("Trajectory Preview")]
    [Tooltip("LineRenderer used to preview the throw trajectory while holding Mouse 2.")]
    [SerializeField] private LineRenderer trajectoryLineRenderer;
    [SerializeField] private int trajectoryPoints = 30;
    [SerializeField] private float trajectoryTimeStep = 0.06f;

    [Header("Apex Range")]
    [Tooltip("Randomize the ballistic shot apex height each time you shoot.")]
    [SerializeField] private bool randomizeShotApexHeight = true;
    [Tooltip("Minimum arc height (above the ball start position) for the ballistic shot.")]
    [SerializeField] private float shotApexHeightMinAboveStart = 1.5f;
    [Tooltip("Maximum arc height (above the ball start position) for the ballistic shot.")]
    [SerializeField] private float shotApexHeightMaxAboveStart = 3.5f;
    private bool pendingShoot;
    private float lastShootTime = -999f;
    private bool pendingHasPlannedShot;
    private Vector3 pendingPlannedShotVelocity;
    private bool pendingPlannedShotPerfect;

    [Header("Scoring / Audio")]
    [SerializeField] private ScoreManager scoreManager;

    private bool lastShotWasPerfect;
    private Rigidbody currentShotRigidbody;
    private BallShotState currentShotState;
    [SerializeField] private string groundTagForFail = "ground";

    [Header("Ballistic Tuning")]
    [Tooltip("When solving the ballistic arc, prefer the solution where the ball reaches the target after the apex (descending into the hoop).")]
    [SerializeField] private bool preferDescentToTarget = true;
    [Tooltip("Max angle (in degrees) between view direction and hoop direction to get a 'perfect' shot.")]
    [SerializeField] private float allowedAimAngleDegrees = 5f;
    [Tooltip("How strongly to distort shot power when aim is off. Higher = bigger miss for the same angle.")]
    [SerializeField] private float missStrengthPerDegree = 0.02f;

    private bool drawHoopAimGizmos = true;
    private float gizmoSphereRadius = 0.1f;
    private Vector3 lastShotBallWorldPos;
    private bool hasLastShotBallWorldPos;

    // Cached input values so we can apply movement in FixedUpdate.
    private float moveX; // A/D
    private float moveZ; // W/S
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        ApplyCursorLock();

        playerBaseRotation = transform.rotation;
        playerBaseYaw = transform.eulerAngles.y;

        yaw = transform.eulerAngles.y;
        if (cameraTransform != null)
        {
            // Convert from [0..360] to [-180..180] so clamp behaves as expected.
            Vector3 camEulers = cameraTransform.localEulerAngles;
            cameraBaseYaw = camEulers.y;
            cameraBaseRoll = camEulers.z;

            pitch = camEulers.x;
            if (pitch > 180f) pitch -= 360f;
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
            ApplyCameraRotation();
        }

        if (pickupSprite != null)
        {
            pickupSpriteDefaultScale = pickupSprite.rectTransform.localScale;
        }
    }

    // Update is called once per frame
    void Update()
    {
        if (lockAndHideCursor && Input.GetKeyDown(KeyCode.Escape))
        {
            // Allow the player to regain the cursor.
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        UpdateMouseLook();
        UpdatePickupRaycast();
        UpdatePickupInput();
        UpdateShootingInput();

        moveX = 0f;
        if (Input.GetKey(KeyCode.D)) moveX += 1f;
        if (Input.GetKey(KeyCode.A)) moveX -= 1f;

        moveZ = 0f;
        if (Input.GetKey(KeyCode.W)) moveZ += 1f;
        if (Input.GetKey(KeyCode.S)) moveZ -= 1f;
    }

    private void UpdateShootingInput()
    {
        // Hold Mouse 2 (right click) to preview trajectory instead of throwing.
        if (heldBall == null)
        {
            HideTrajectoryPreview();
            return;
        }

        if (Input.GetMouseButton(1))
        {
            bool hasPlannedShot = ShowTrajectoryPreview();

            // While holding Mouse 2, left-click to throw using the currently previewed trajectory.
            if (hasPlannedShot && Input.GetMouseButtonDown(0) && Time.time >= lastShootTime + shootCooldown)
            {
                pendingHasPlannedShot = true;
                pendingShoot = true;
                HideTrajectoryPreview();
            }
        }
        else
        {
            HideTrajectoryPreview();
        }
    }

    private bool ShowTrajectoryPreview()
    {
        if (trajectoryLineRenderer == null) return false;
        if (heldBall == null || hoopTarget == null || cameraTransform == null) return false;

        Vector3 start = heldBall.position;
        if (!TryGetPlannedShotVelocity(start, out Vector3 shotVelocity, out bool isPerfect))
        {
            HideTrajectoryPreview();
            return false;
        }

        trajectoryLineRenderer.enabled = true;
        int points = Mathf.Max(2, trajectoryPoints);
        trajectoryLineRenderer.positionCount = points;

        float step = Mathf.Max(0.01f, trajectoryTimeStep);
        Vector3 gravity = Physics.gravity;

        for (int i = 0; i < points; i++)
        {
            float t = i * step;
            Vector3 point = start + shotVelocity * t + 0.5f * gravity * t * t;
            trajectoryLineRenderer.SetPosition(i, point);
        }

        pendingPlannedShotVelocity = shotVelocity;
        pendingPlannedShotPerfect = isPerfect;
        return true;
    }

    private void HideTrajectoryPreview()
    {
        if (trajectoryLineRenderer == null) return;
        trajectoryLineRenderer.enabled = false;
        trajectoryLineRenderer.positionCount = 0;
    }

    private bool TryGetPlannedShotVelocity(Vector3 start, out Vector3 shotVelocity, out bool isPerfect)
    {
        shotVelocity = Vector3.zero;
        isPerfect = false;
        if (hoopTarget == null || cameraTransform == null) return false;

        // Stable preview: use midpoint of apex range instead of random per frame.
        float minApex = Mathf.Min(shotApexHeightMinAboveStart, shotApexHeightMaxAboveStart);
        float maxApex = Mathf.Max(shotApexHeightMinAboveStart, shotApexHeightMaxAboveStart);
        float chosenApexHeight = randomizeShotApexHeight ? (minApex + maxApex) * 0.5f : shotApexHeightMinAboveStart;

        Vector3 toHoop = (hoopTarget.position - start).normalized;
        Vector3 viewDir = cameraTransform.forward;
        float aimAngle = Vector3.Angle(viewDir, toHoop);
        isPerfect = aimAngle <= allowedAimAngleDegrees;

        if (!TryGetBallisticVelocity(start, hoopTarget.position, chosenApexHeight, out shotVelocity))
            return false;

        if (!isPerfect)
        {
            float extraAngle = aimAngle - allowedAimAngleDegrees;
            float missFactor = 1f - extraAngle * missStrengthPerDegree;
            missFactor = Mathf.Clamp(missFactor, 0.2f, 1f);
            shotVelocity *= missFactor;
        }

        return true;
    }

    private void UpdatePickupRaycast()
    {
        lookedAtBall = null;
        canPickup = false;

        if (cameraTransform == null || pickupRange <= 0f)
        {
            UpdatePickupSpriteScale();
            return;
        }

        if (heldBall != null)
        {
            // Already holding a ball; no pickup available.
            UpdatePickupSpriteScale();
            return;
        }

        Ray ray = new Ray(cameraTransform.position, cameraTransform.forward);
        if (Physics.Raycast(ray, out RaycastHit hitInfo, pickupRange))
        {
            if (hitInfo.collider != null && hitInfo.collider.CompareTag("basketball"))
            {
                lookedAtBall = hitInfo.collider.transform;
                canPickup = true;
            }
        }

        UpdatePickupSpriteScale();
    }

    private void UpdatePickupSpriteScale()
    {
        if (pickupSprite == null) return;

        // Hide the pickup indicator while holding a ball.
        if (heldBall != null)
        {
            pickupSprite.enabled = false;
            return;
        }
        pickupSprite.enabled = true;

        float scaleFactor = (canPickup && heldBall == null) ? 1.25f : 1f;
        pickupSprite.rectTransform.localScale = pickupSpriteDefaultScale * scaleFactor;
        pickupSprite.color = canPickup && heldBall == null ? Color.green : Color.white;
    }

    private void UpdatePickupInput()
    {
        if (!canPickup || lookedAtBall == null) return;
        if (heldBall != null) return;

        // Use mouse button 1 (left click) to pick up the ball.
        if (Input.GetMouseButtonDown(0))
        {
            PickupBall(lookedAtBall);
        }
    }

    private void PickupBall(Transform ballTransform)
    {
        heldBall = ballTransform;

        // Optional: disable physics while held.
        Rigidbody rb = heldBall.GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.isKinematic = true;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        if (cameraTransform == null) return;

        // Parent to the camera so the ball stays in front of the player.
        // Then smoothly lerp to the hold offset in FixedUpdate.
        heldBall.SetParent(cameraTransform, true);

        isLerpingBall = true;
        ballLerpElapsed = 0f;
        ballLerpStartLocalPos = heldBall.localPosition;
        ballLerpStartLocalRot = heldBall.localRotation;
    }

    private bool TryGetBallisticVelocity(Vector3 start, Vector3 target, float apexHeightAboveStart, out Vector3 velocity)
    {
        velocity = Vector3.zero;
        apexHeightAboveStart = Mathf.Max(0f, apexHeightAboveStart);

        float gravityY = Physics.gravity.y;
        if (Mathf.Abs(gravityY) < 0.0001f) return false; // no gravity -> can't solve

        // We assume gravity is primarily vertical (Unity's default).
        float apexY = start.y + apexHeightAboveStart;
        apexY = Mathf.Max(apexY, start.y, target.y);

        // Initial vertical speed required to reach apexY under gravity.
        float vY = Mathf.Sqrt(2f * -gravityY * (apexY - start.y));

        // Solve for time when Y(t) == target.y.
        // start.y + vY * t + 0.5 * g * t^2 = target.y
        float a = 0.5f * gravityY;
        float b = vY;
        float c = start.y - target.y;

        float disc = b * b - 4f * a * c;
        if (disc < 0f) return false;

        float sqrtDisc = Mathf.Sqrt(disc);
        float t1 = (-b + sqrtDisc) / (2f * a);
        float t2 = (-b - sqrtDisc) / (2f * a);

        // Choose which time root to use.
        // Two positive roots exist when the target height is below the apex:
        // - one on the way up (ascending into the target height)
        // - one on the way down (descending into the target height)
        // If you want a proper "throw from above", prefer the descending root.
        float tApex = -vY / gravityY; // time when vertical velocity becomes 0 (apex)

        float tChosen = float.PositiveInfinity;

        if (preferDescentToTarget)
        {
            // Pick the earliest root that is after the apex.
            if (t1 > tApex) tChosen = t1;
            if (t2 > tApex) tChosen = Mathf.Min(tChosen, t2);
        }

        if (!float.IsFinite(tChosen) || tChosen == float.PositiveInfinity || tChosen <= 0f)
        {
            // Fallback: pick earliest positive root.
            if (t1 > 0f) tChosen = t1;
            if (t2 > 0f) tChosen = Mathf.Min(tChosen, t2);
        }

        if (!float.IsFinite(tChosen) || tChosen <= 0f) return false;

        Vector3 displacement = target - start;
        displacement.y = 0f;
        Vector3 vXZ = displacement / tChosen;

        velocity = new Vector3(vXZ.x, vY, vXZ.z);
        return true;
    }

    private void UpdateMouseLook()
    {
        if (cameraTransform == null) return;
        if (lockAndHideCursor && Cursor.lockState != CursorLockMode.Locked) return;

        float mouseX = Input.GetAxis("Mouse X") * mouseSensitivity;
        float mouseY = Input.GetAxis("Mouse Y") * mouseSensitivity;

        yaw += mouseX;
        pitch += invertY ? mouseY : -mouseY;
        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);

        // Yaw rotates the whole player around the world up axis, preserving the base pitch/roll.
        float yawDelta = yaw - playerBaseYaw;
        transform.rotation = Quaternion.AngleAxis(yawDelta, Vector3.up) * playerBaseRotation;
        ApplyCameraRotation();
    }

    private void ApplyCameraRotation()
    {
        if (cameraTransform == null) return;
        // Apply only pitch while preserving the camera's original local yaw/roll.
        cameraTransform.localRotation = Quaternion.Euler(pitch, cameraBaseYaw, cameraBaseRoll);
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!lockAndHideCursor) return;

        if (hasFocus)
        {
            ApplyCursorLock();
        }
        else
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private void OnDisable()
    {
        // Restore cursor so we don't leave the editor/player stuck.
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        HideTrajectoryPreview();
    }

    private void ApplyCursorLock()
    {
        if (!lockAndHideCursor) return;

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void FixedUpdate()
    {
        if (pendingShoot)
        {
            pendingShoot = false;
            lastShootTime = Time.time;

            if (heldBall != null && cameraTransform != null)
            {
                Rigidbody rb = heldBall.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    // Stop being controlled by the camera and enable physics.
                    isLerpingBall = false;

                    heldBall.SetParent(null, true);

                    rb.isKinematic = false;
                     rb.useGravity = true;
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;

                    hasLastShotBallWorldPos = true;
                    lastShotBallWorldPos = heldBall.position;

                    Vector3 start = heldBall.position;

                    // Start tracking this shot so we can play fail sounds if it misses.
                    currentShotRigidbody = rb;
                    currentShotState = rb.GetComponent<BallShotState>();
                    if (currentShotState == null)
                    {
                        currentShotState = rb.gameObject.AddComponent<BallShotState>();
                    }
                    currentShotState.StartNewFlight();
                    lastShotWasPerfect = false;
                    
                    if (pendingHasPlannedShot)
                    {
                        rb.linearVelocity = pendingPlannedShotVelocity;
                        lastShotWasPerfect = pendingPlannedShotPerfect;
                        pendingHasPlannedShot = false;
                    }
                    else if (hoopTarget != null)
                    {
                        // Fallback if shot was triggered without preview.
                        if (TryGetPlannedShotVelocity(start, out Vector3 shotVelocity, out bool isPerfect))
                        {
                            rb.linearVelocity = shotVelocity;
                            lastShotWasPerfect = isPerfect;
                        }
                    }
                }

                heldBall = null;
            }
        }

        // Update held-ball position in physics ticks.
        if (heldBall != null && cameraTransform != null)
        {
            Vector3 targetLocalPos = ballCameraOffset;
            Quaternion targetLocalRot = Quaternion.identity;

            if (isLerpingBall)
            {
                ballLerpElapsed += Time.fixedDeltaTime;
                float t = Mathf.Clamp01(pickupLerpDuration <= 0f ? 1f : ballLerpElapsed / pickupLerpDuration);

                heldBall.localPosition = Vector3.Lerp(ballLerpStartLocalPos, targetLocalPos, t);
                heldBall.localRotation = Quaternion.Slerp(ballLerpStartLocalRot, targetLocalRot, t);

                if (t >= 1f)
                {
                    heldBall.localPosition = targetLocalPos;
                    heldBall.localRotation = targetLocalRot;
                    isLerpingBall = false;
                }
            }
            else
            {
                // Keep the ball pinned to the camera hold offset.
                heldBall.localPosition = targetLocalPos;
                heldBall.localRotation = targetLocalRot;
            }
        }

        // Fail when the shot ball touches ground.
        if (currentShotRigidbody != null && currentShotState != null &&
            currentShotState.InFlight && !currentShotState.FailHandledThisFlight && !currentShotState.ScoredThisFlight)
        {
            if (IsShotBallTouchingGround(currentShotRigidbody))
            {
                OnShotBallHitGround();
            }
        }

        Vector3 input = new Vector3(moveX, 0f, moveZ);
        if (input.sqrMagnitude > 0f)
        {
            // Optional: normalize so diagonals don't move faster.
            if (input.sqrMagnitude > 1f) input.Normalize();

            Transform dirTransform = (moveUsesCameraRotation && cameraTransform != null) ? cameraTransform : transform;
            Vector3 forwardDir = dirTransform.forward;
            Vector3 rightDir = dirTransform.right;

            // Prevent noclip-style flying by removing vertical movement.
            // Uses world up (Y), so movement stays on the ground plane.
            if (flattenMovementToXZ)
            {
                forwardDir = Vector3.ProjectOnPlane(forwardDir, Vector3.up).normalized;
                rightDir = Vector3.ProjectOnPlane(rightDir, Vector3.up).normalized;
            }

            Vector3 move = (rightDir * input.x + forwardDir * input.z) * moveSpeed * Time.fixedDeltaTime;
            transform.Translate(move, Space.World);
        }
    }

    private void OnDrawGizmos()
    {
        if (!drawHoopAimGizmos) return;
        if (hoopTarget == null) return;

        bool hasStart = false;
        Vector3 startPos = Vector3.zero;

        if (Application.isPlaying)
        {
            if (heldBall != null)
            {
                hasStart = true;
                startPos = heldBall.position;
            }
            else if (hasLastShotBallWorldPos)
            {
                hasStart = true;
                startPos = lastShotBallWorldPos;
            }
        }
        else
        {
            if (hasLastShotBallWorldPos)
            {
                hasStart = true;
                startPos = lastShotBallWorldPos;
            }
        }

        if (!hasStart) return;

        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(startPos, hoopTarget.position);

        Gizmos.color = Color.yellow;
        Gizmos.DrawSphere(startPos, gizmoSphereRadius);

        Gizmos.color = Color.magenta;
        Gizmos.DrawSphere(hoopTarget.position, gizmoSphereRadius);
    }

    // Called by BasketScoreTrigger when the ball successfully scores.
    public void OnBallScored(BallShotState scoredState = null)
    {
        BallShotState stateToMark = scoredState != null ? scoredState : currentShotState;
        if (stateToMark != null)
        {
            stateToMark.MarkScored();
        }

        // Clear current runtime references only if this is the same shot ball.
        if (scoredState == null || scoredState == currentShotState)
        {
            currentShotRigidbody = null;
            currentShotState = null;
        }

        if (scoreManager != null && lastShotWasPerfect)
        {
            scoreManager.PlayRandomSuccess();
        }
    }

    public void OnShotBallHitGround()
    {
        if (currentShotState == null) return;
        if (!currentShotState.InFlight || currentShotState.FailHandledThisFlight || currentShotState.ScoredThisFlight) return;

        currentShotState.MarkFailHandled();
        currentShotRigidbody = null;
        currentShotState = null;

        if (scoreManager != null)
        {
            scoreManager.PlayRandomFail();
        }
    }

    private bool IsShotBallTouchingGround(Rigidbody shotRb)
    {
        Collider ballCollider = shotRb.GetComponent<Collider>();
        if (ballCollider == null) return false;

        Bounds b = ballCollider.bounds;
        Vector3 checkCenter = b.center + Vector3.down * (b.extents.y + 0.02f);
        float checkRadius = Mathf.Max(0.03f, Mathf.Min(b.extents.x, b.extents.z) * 0.8f);

        Collider[] hits = Physics.OverlapSphere(checkCenter, checkRadius, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider hit = hits[i];
            if (hit == null) continue;
            if (hit.attachedRigidbody == shotRb) continue;
            if (hit.transform.root == shotRb.transform.root) continue;

            if (string.IsNullOrEmpty(groundTagForFail) || hit.CompareTag(groundTagForFail))
            {
                return true;
            }
        }

        return false;
    }
}

