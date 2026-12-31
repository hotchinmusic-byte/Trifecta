using UnityEngine;
using UnityEngine.InputSystem;
using Trifecta.World;

namespace Trifecta.Gameplay
{
    public enum CameraViewMode
    {
        FirstPerson,
        ThirdPerson
    }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    public sealed class SettlerController : MonoBehaviour, IPossessable
    {
        [Header("References")]
        public SectorHeightmapFoundation worldFoundation;
        public Transform cameraPivot;

        [Header("Start & Camera Mode")]
        public bool autoPossessOnStart = false;
        public CameraViewMode viewMode = CameraViewMode.FirstPerson;
        public Vector3 thirdPersonOffset = new Vector3(0.75f, 0.35f, -4.2f);
        public Vector3 thirdPersonAdsOffset = new Vector3(0.85f, 0.26f, -2.1f);
        public float normalFov = 65f;
        public float firstPersonAdsFov = 46f;
        public float thirdPersonAdsFov = 50f;
        public float cameraFollowSmoothing = 14f;
        public float cameraCollisionRadius = 0.22f;

        [Header("Movement & Feel")]
        public float walkSpeed = 4.5f;
        public float sprintSpeed = 7.4f;
        public float crouchSpeed = 2.6f;
        public float diveSpeed = 11.5f;
        public float diveCooldown = 0.85f;
        public float lookSensitivity = 0.14f;
        public float adsLookMultiplier = 0.6f;
        public float gravity = -22f;
        public float jumpSpeed = 7.0f;
        public float orderArriveDistance = 1.4f;

        [Header("Health & Ammo (Restored At Home Base)")]
        public float maxHp = 120f;
        public float currentHp = 120f;
        public int maxAmmo = 18;
        public int currentAmmo = 18;

        [Header("Visuals")]
        public bool useGrayscaleHumanoidRig = true;

        [Header("RTS Order Queue")]
        public bool hasMoveOrder;
        public Vector3 currentOrderTarget;
        public ResourceDepositNode targetDeposit;
        public float harvestInterval = 2.6f;

        private CharacterController _controller;
        private HumanoidAnimatorLite _humanoidAnim;
        private Camera _activeCamera;
        private float _verticalVelocity;
        private float _pitch;
        private float _harvestTimer;
        private bool _isCrouching;
        private bool _isAiming;
        private float _diveTimer;
        private float _diveCooldownTimer;
        private Vector3 _diveVelocity;
        private const float StandingPivotY = 0.72f;
        private const float CrouchPivotY = 0.25f;

        public Transform RootTransform => transform;
        public bool IsPossessed { get; private set; }
        public bool IsSelected { get; private set; }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (worldFoundation == null)
                worldFoundation = FindAnyObjectByType<SectorHeightmapFoundation>();

            if (cameraPivot == null)
            {
                Transform existingPivot = transform.Find("CameraPivot");
                if (existingPivot != null)
                {
                    cameraPivot = existingPivot;
                }
                else
                {
                    GameObject pivotObj = new GameObject("CameraPivot");
                    pivotObj.transform.SetParent(transform, false);
                    pivotObj.transform.localPosition = new Vector3(0f, StandingPivotY, 0f);
                    cameraPivot = pivotObj.transform;
                }
            }

            if (useGrayscaleHumanoidRig)
                _humanoidAnim = GrayscaleHumanoidBuilder.EnsureHumanoidVisual(gameObject, true, isPlayerCommander: true);

            if (GetComponent<PlayerSquadCommander>() == null)
                gameObject.AddComponent<PlayerSquadCommander>();

            EnsureCommanderBeacon();
        }

        public void TakeDamage(float amount, Transform attacker = null)
        {
            if (amount <= 0f || currentHp <= 0f)
                return;

            currentHp = Mathf.Max(0f, currentHp - amount);
            if (currentHp <= 0f)
            {
                if (_humanoidAnim != null)
                    _humanoidAnim.TriggerRagdoll(attacker != null ? (transform.position - attacker.position).normalized * 4f : Vector3.back * 3f);
            }
        }

        private void EnsureCommanderBeacon()
        {
            if (transform.Find("CommanderBeacon") != null)
                return;

            GameObject beacon = new GameObject("CommanderBeacon");
            beacon.transform.SetParent(transform, false);
            beacon.transform.localPosition = new Vector3(0f, 3.6f, 0f);

            Material beaconMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            beaconMat.color = new Color(0.18f, 0.92f, 1f);
            beaconMat.SetColor("_EmissionColor", new Color(0.15f, 0.85f, 1f) * 1.8f);
            beaconMat.EnableKeyword("_EMISSION");

            // Large overhead diamond icon visible from high RTS camera
            GameObject diamond = GameObject.CreatePrimitive(PrimitiveType.Cube);
            diamond.name = "CommanderDiamond";
            diamond.transform.SetParent(beacon.transform, false);
            diamond.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);
            diamond.transform.localScale = new Vector3(1.6f, 1.6f, 1.6f);
            diamond.GetComponent<Renderer>().sharedMaterial = beaconMat;

            // Ground ring around commander for easy spotting & clicking
            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "CommanderGroundRing";
            ring.transform.SetParent(beacon.transform, false);
            ring.transform.localPosition = new Vector3(0f, -4.45f, 0f);
            ring.transform.localScale = new Vector3(3.4f, 0.04f, 3.4f);
            ring.GetComponent<Renderer>().sharedMaterial = beaconMat;
        }

        public void SetSelected(bool selected)
        {
            IsSelected = selected;
            if (_humanoidAnim != null)
                _humanoidAnim.SetSelectedVisual(selected);
        }

        public void IssueGatherOrder(ResourceDepositNode deposit)
        {
            targetDeposit = deposit;
            if (deposit == null) return;
            IssueMoveTo(deposit.transform.position, false);
            targetDeposit = deposit;
            _harvestTimer = 0.25f;
        }

        private void Start()
        {
            SnapToTerrainIfNeeded();

            if (autoPossessOnStart)
            {
                Camera cam = Camera.main;
                if (cam != null)
                    SetPossessed(true, cam);
            }
        }

        public void SetPossessed(bool possessed, Camera activeCamera)
        {
            IsPossessed = possessed;
            _activeCamera = possessed ? activeCamera : null;

            if (possessed)
            {
                hasMoveOrder = false;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                SnapCameraImmediate();
            }
            else
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        public void IssueMoveTo(Vector3 worldPoint, bool queue = false)
        {
            targetDeposit = null;
            float groundY = worldFoundation != null
                ? worldFoundation.SampleHeightAtWorld(worldPoint)
                : worldPoint.y;

            currentOrderTarget = new Vector3(worldPoint.x, groundY, worldPoint.z);
            hasMoveOrder = true;
        }

        private void Update()
        {
            if (IsPossessed)
            {
                Keyboard kb = Keyboard.current;
                if (kb != null && kb.vKey.wasPressedThisFrame)
                {
                    viewMode = viewMode == CameraViewMode.FirstPerson
                        ? CameraViewMode.ThirdPerson
                        : CameraViewMode.FirstPerson;
                }

                UpdatePossessedMovement();
            }
            else
            {
                UpdateOrderMovement();
            }
        }

        private void LateUpdate()
        {
            if (IsPossessed && _activeCamera != null && cameraPivot != null)
                UpdateCameraPosition();
        }

        private void UpdatePossessedMovement()
        {
            Mouse mouse = Mouse.current;
            Keyboard kb = Keyboard.current;

            _isAiming = mouse != null && mouse.rightButton.isPressed;
            float sens = lookSensitivity * (_isAiming ? adsLookMultiplier : 1f);

            Vector2 mouseDelta = mouse != null ? mouse.delta.ReadValue() : Vector2.zero;
            float mouseX = mouseDelta.x * sens;
            float mouseY = mouseDelta.y * sens;

            transform.Rotate(Vector3.up * mouseX);

            _pitch = Mathf.Clamp(_pitch - mouseY, -80f, 80f);
            if (cameraPivot != null)
            {
                cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
                float targetPivotY = _isCrouching ? CrouchPivotY : StandingPivotY;
                Vector3 lp = cameraPivot.localPosition;
                lp.y = Mathf.Lerp(lp.y, targetPivotY, 1f - Mathf.Exp(-12f * Time.deltaTime));
                cameraPivot.localPosition = lp;
            }

            float moveX = 0f;
            float moveZ = 0f;
            bool jumpPressed = false;
            bool sprintHeld = false;
            bool divePressed = false;

            if (kb != null)
            {
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) moveX -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) moveX += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) moveZ -= 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) moveZ += 1f;

                if (kb.leftCtrlKey.wasPressedThisFrame || kb.cKey.wasPressedThisFrame)
                    _isCrouching = !_isCrouching;

                jumpPressed = kb.spaceKey.wasPressedThisFrame;
                sprintHeld = (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed) && !_isAiming;
                divePressed = kb.leftAltKey.wasPressedThisFrame;

                if (sprintHeld && _isCrouching)
                    _isCrouching = false;
            }

            Vector3 moveDir = transform.right * moveX + transform.forward * moveZ;
            if (moveDir.sqrMagnitude > 1f)
                moveDir.Normalize();

            if (_diveCooldownTimer > 0f)
                _diveCooldownTimer -= Time.deltaTime;

            if (divePressed && _diveCooldownTimer <= 0f && _controller.isGrounded && moveDir.sqrMagnitude > 0.05f)
            {
                _diveTimer = 0.28f;
                _diveCooldownTimer = diveCooldown;
                _diveVelocity = moveDir * diveSpeed;
                _verticalVelocity = 3.2f;
                _isCrouching = true;
            }

            float speed = _isCrouching ? crouchSpeed : (sprintHeld ? sprintSpeed : walkSpeed);
            if (_isAiming && !_isCrouching)
                speed *= 0.72f;

            if (_controller.isGrounded)
            {
                if (_verticalVelocity < 0f)
                    _verticalVelocity = -2f;

                if (jumpPressed && _diveTimer <= 0f)
                {
                    _isCrouching = false;
                    _verticalVelocity = jumpSpeed;
                }
            }
            else
            {
                _verticalVelocity += gravity * Time.deltaTime;
            }

            Vector3 horizVel = _diveTimer > 0f ? _diveVelocity : moveDir * speed;
            if (_diveTimer > 0f)
                _diveTimer -= Time.deltaTime;

            Vector3 velocity = horizVel + Vector3.up * _verticalVelocity;
            _controller.Move(velocity * Time.deltaTime);
        }

        private void UpdateCameraPosition()
        {
            float targetFov = normalFov;
            if (_isAiming)
                targetFov = viewMode == CameraViewMode.FirstPerson ? firstPersonAdsFov : thirdPersonAdsFov;

            _activeCamera.fieldOfView = Mathf.Lerp(_activeCamera.fieldOfView, targetFov, 1f - Mathf.Exp(-14f * Time.deltaTime));

            if (viewMode == CameraViewMode.FirstPerson)
            {
                _activeCamera.transform.position = cameraPivot.position;
                _activeCamera.transform.rotation = cameraPivot.rotation;
            }
            else
            {
                Vector3 offset = _isAiming ? thirdPersonAdsOffset : thirdPersonOffset;
                Vector3 desiredPos = cameraPivot.TransformPoint(offset);
                Vector3 toCam = desiredPos - cameraPivot.position;
                float dist = toCam.magnitude;
                if (dist > 0.05f && Physics.SphereCast(cameraPivot.position, cameraCollisionRadius, toCam / dist, out RaycastHit hit, dist, ~0, QueryTriggerInteraction.Ignore))
                {
                    desiredPos = cameraPivot.position + (toCam / dist) * Mathf.Max(0.4f, hit.distance - 0.1f);
                }

                _activeCamera.transform.position = Vector3.Lerp(
                    _activeCamera.transform.position,
                    desiredPos,
                    1f - Mathf.Exp(-cameraFollowSmoothing * Time.deltaTime)
                );
                _activeCamera.transform.rotation = cameraPivot.rotation;
            }
        }

        private void SnapCameraImmediate()
        {
            if (_activeCamera == null || cameraPivot == null) return;

            if (viewMode == CameraViewMode.FirstPerson)
                _activeCamera.transform.position = cameraPivot.position;
            else
                _activeCamera.transform.position = cameraPivot.TransformPoint(thirdPersonOffset);

            _activeCamera.transform.rotation = cameraPivot.rotation;
        }

        private void UpdateOrderMovement()
        {
            bool gathering = false;
            if (targetDeposit != null && !targetDeposit.IsDepleted)
            {
                float d = Vector3.Distance(transform.position, targetDeposit.transform.position);
                if (d <= targetDeposit.harvestRadius)
                {
                    hasMoveOrder = false;
                    gathering = true;
                    Vector3 look = targetDeposit.transform.position - transform.position;
                    look.y = 0f;
                    if (look.sqrMagnitude > 0.01f)
                        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look.normalized), 10f * Time.deltaTime);

                    _harvestTimer -= Time.deltaTime;
                    if (_harvestTimer <= 0f)
                    {
                        _harvestTimer = harvestInterval;
                        targetDeposit.Harvest();
                    }
                }
            }
            else if (targetDeposit != null && targetDeposit.IsDepleted)
            {
                targetDeposit = null;
            }

            if (_humanoidAnim != null)
                _humanoidAnim.isGathering = gathering;

            if (!hasMoveOrder)
            {
                ApplyGravityOnly();
                return;
            }

            Vector3 flatDelta = currentOrderTarget - transform.position;
            flatDelta.y = 0f;

            if (flatDelta.magnitude <= orderArriveDistance)
            {
                hasMoveOrder = false;
                ApplyGravityOnly();
                return;
            }

            Vector3 dir = flatDelta.normalized;
            Quaternion targetRot = Quaternion.LookRotation(dir, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 10f * Time.deltaTime);

            ApplyGravityOnly();
            Vector3 step = dir * walkSpeed + Vector3.up * _verticalVelocity;
            _controller.Move(step * Time.deltaTime);
        }

        private void ApplyGravityOnly()
        {
            if (_controller.isGrounded && _verticalVelocity < 0f)
                _verticalVelocity = -2f;
            else
                _verticalVelocity += gravity * Time.deltaTime;

            _controller.Move(Vector3.up * _verticalVelocity * Time.deltaTime);
        }

        private void SnapToTerrainIfNeeded()
        {
            if (worldFoundation == null) return;
            float groundY = worldFoundation.SampleHeightAtWorld(transform.position);
            if (transform.position.y < groundY + 0.25f)
            {
                _controller.enabled = false;
                transform.position = new Vector3(transform.position.x, groundY + 1.2f, transform.position.z);
                _controller.enabled = true;
            }
        }
    }
}