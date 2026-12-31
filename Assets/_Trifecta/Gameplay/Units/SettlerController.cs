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
        public Vector3 thirdPersonOffset = new Vector3(0.7f, 0.4f, -4.5f);
        public float cameraFollowSmoothing = 14f;

        [Header("Movement & Feel")]
        public float walkSpeed = 4.2f;
        public float sprintSpeed = 6.8f;
        public float lookSensitivity = 0.14f;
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

        public Transform RootTransform => transform;
        public bool IsPossessed { get; private set; }
        public bool IsSelected { get; private set; }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (worldFoundation == null)
                worldFoundation = FindAnyObjectByType<SectorHeightmapFoundation>();

            if (useGrayscaleHumanoidRig)
                _humanoidAnim = GrayscaleHumanoidBuilder.EnsureHumanoidVisual(gameObject, true, isPlayerCommander: true);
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

            Vector2 mouseDelta = mouse != null ? mouse.delta.ReadValue() : Vector2.zero;
            float mouseX = mouseDelta.x * lookSensitivity;
            float mouseY = mouseDelta.y * lookSensitivity;

            transform.Rotate(Vector3.up * mouseX);

            _pitch = Mathf.Clamp(_pitch - mouseY, -80f, 80f);
            if (cameraPivot != null)
                cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);

            float moveX = 0f;
            float moveZ = 0f;
            bool jumpPressed = false;
            bool sprintHeld = false;

            if (kb != null)
            {
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) moveX -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) moveX += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) moveZ -= 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) moveZ += 1f;

                jumpPressed = kb.spaceKey.wasPressedThisFrame;
                sprintHeld = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            }

            Vector3 moveDir = transform.right * moveX + transform.forward * moveZ;
            if (moveDir.sqrMagnitude > 1f)
                moveDir.Normalize();

            float speed = sprintHeld ? sprintSpeed : walkSpeed;

            if (_controller.isGrounded)
            {
                if (_verticalVelocity < 0f)
                    _verticalVelocity = -2f;

                if (jumpPressed)
                    _verticalVelocity = jumpSpeed;
            }
            else
            {
                _verticalVelocity += gravity * Time.deltaTime;
            }

            Vector3 velocity = moveDir * speed + Vector3.up * _verticalVelocity;
            _controller.Move(velocity * Time.deltaTime);
        }

        private void UpdateCameraPosition()
        {
            if (viewMode == CameraViewMode.FirstPerson)
            {
                _activeCamera.transform.position = cameraPivot.position;
                _activeCamera.transform.rotation = cameraPivot.rotation;
            }
            else
            {
                Vector3 desiredPos = cameraPivot.TransformPoint(thirdPersonOffset);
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