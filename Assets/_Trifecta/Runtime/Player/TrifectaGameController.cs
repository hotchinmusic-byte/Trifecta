using System.Collections;
using Trifecta.Core.Data;
using Trifecta.Core.Simulation;
using Trifecta.Runtime.AI;
using Trifecta.Runtime.Vehicles;
using Trifecta.Runtime.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Trifecta.Runtime.Player
{
    public enum ActiveControlMode
    {
        Scavenger,
        Mech,
        RtsOverview
    }

    /// <summary>
    /// Unified single-player controller switching seamlessly between:
    /// - Scavenger (FPS/TPS with carry weight, salvage looting, demolition charges)
    /// - Mech Pilot (Armored Core-style quick-boost, hover, autocannon, bunker-buster)
    /// - RTS Overhead Command Camera (Tab toggle)
    /// </summary>
    public class TrifectaGameController : MonoBehaviour
    {
        [Header("Scene References (auto-assigned by builder)")]
        public GameObject ScavengerRoot;
        public CharacterController ScavengerController;
        public Transform ScavengerCameraAnchor;
        public GameObject ScavengerMesh;
        public TrifectaInventory Inventory;
        public MechRig ActiveMech;
        public Camera MainCamera;

        [Header("Scavenger Tuning")]
        public float WalkSpeed = 7.5f;
        public float SprintSpeed = 12f;
        public float JumpForce = 8.5f;
        public float Gravity = 22f;
        public float MouseSensitivity = 0.14f;
        public float InteractRange = 7f;

        [Header("RTS Camera Tuning")]
        public float RtsPanSpeed = 45f;
        public float RtsZoomSpeed = 12f;
        public float RtsHeight = 52f;
        public float RtsYaw = 0f;

        private ActiveControlMode _mode = ActiveControlMode.Scavenger;
        private ActiveControlMode _modeBeforeRts = ActiveControlMode.Scavenger;
        private bool _thirdPerson = true;
        private bool _showControls = true;

        private float _yaw;
        private float _pitch;
        private float _scavengerVerticalVel;
        private float _fireCooldown;
        private float _altFireCooldown;
        private float _hotwireProgress;
        private bool _isHotwiring;
        private string _statusMessage = "Press E near SCRAP-STRIDER to hotwire. Tab = RTS View.";
        private float _statusTimer = 8f;

        private Vector3 _rtsFocusPoint;
        private float _baseFov = 68f;
        private string _aimReadout = string.Empty;

        private void Start()
        {
            if (MainCamera == null) MainCamera = Camera.main;
            if (ScavengerRoot == null) ScavengerRoot = GameObject.Find("PlayerScavenger");
            if (ScavengerRoot != null)
            {
                if (ScavengerController == null) ScavengerController = ScavengerRoot.GetComponent<CharacterController>();
                if (Inventory == null) Inventory = ScavengerRoot.GetComponent<TrifectaInventory>();
                if (ScavengerCameraAnchor == null) ScavengerCameraAnchor = ScavengerRoot.transform.Find("HeadAnchor");
                Transform mesh = ScavengerRoot.transform.Find("BodyMesh");
                if (mesh != null) ScavengerMesh = mesh.gameObject;
                _yaw = ScavengerRoot.transform.eulerAngles.y;
                _rtsFocusPoint = ScavengerRoot.transform.position;
            }
            if (ActiveMech == null) ActiveMech = Object.FindFirstObjectByType<MechRig>();
            if (MainCamera != null) _baseFov = MainCamera.fieldOfView;

            LockCursor(true);
            ApplyViewVisibility();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (kb == null || mouse == null) return;

            if (_statusTimer > 0f) _statusTimer -= dt;
            if (_fireCooldown > 0f) _fireCooldown -= dt;
            if (_altFireCooldown > 0f) _altFireCooldown -= dt;

            if (kb.hKey.wasPressedThisFrame) _showControls = !_showControls;

            // Cursor lock / unlock handling
            if (kb.escapeKey.wasPressedThisFrame)
            {
                LockCursor(false);
            }
            else if (_mode != ActiveControlMode.RtsOverview && mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
            {
                LockCursor(true);
                return;
            }

            // Tab toggles RTS overhead view from anywhere.
            if (kb.tabKey.wasPressedThisFrame)
            {
                ToggleRtsView();
            }

            // V toggles First-Person <-> Third-Person in Scavenger or Mech modes.
            if (kb.vKey.wasPressedThisFrame && _mode != ActiveControlMode.RtsOverview)
            {
                _thirdPerson = !_thirdPerson;
                ApplyViewVisibility();
                SetStatus(_thirdPerson ? "Camera: Third-Person" : "Camera: First-Person", 2f);
            }

            // Keep idle mech grounded and regenerating energy while on foot.
            if (_mode != ActiveControlMode.Mech && ActiveMech != null)
            {
                ActiveMech.TickIdle(dt);
            }

            if (_mode == ActiveControlMode.Scavenger)
            {
                UpdateScavenger(kb, mouse, dt);
            }
            else if (_mode == ActiveControlMode.Mech)
            {
                UpdateMech(kb, mouse, dt);
            }
            else
            {
                UpdateRtsCamera(kb, mouse, dt);
            }

            UpdateAimReadout();
        }

        private void UpdateScavenger(Keyboard kb, Mouse mouse, float dt)
        {
            if (ScavengerRoot == null || ScavengerController == null) return;

            if (Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 look = mouse.delta.ReadValue();
                _yaw += look.x * MouseSensitivity;
                _pitch = Mathf.Clamp(_pitch - look.y * MouseSensitivity, -75f, 80f);
                ScavengerRoot.transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            }

            Vector2 move = ReadMoveInput(kb);
            bool sprinting = kb.leftShiftKey.isPressed;
            Vector3 moveDir = (ScavengerRoot.transform.forward * move.y + ScavengerRoot.transform.right * move.x);
            if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();

            if (ScavengerController.isGrounded && _scavengerVerticalVel < 0f)
            {
                _scavengerVerticalVel = -2f;
                if (kb.spaceKey.wasPressedThisFrame)
                {
                    _scavengerVerticalVel = JumpForce;
                }
            }
            else
            {
                _scavengerVerticalVel -= Gravity * dt;
            }

            float speed = sprinting ? SprintSpeed : WalkSpeed;
            ScavengerController.Move((moveDir * speed + Vector3.up * _scavengerVerticalVel) * dt);

            // Auto-pickup salvage crates when walking close.
            TryPickupNearbySalvage(false, 2.2f);
            if (kb.fKey.wasPressedThisFrame)
            {
                TryPickupNearbySalvage(false, 5f);
            }

            // Hotwire / enter nearby Mech.
            UpdateMechEntry(kb, dt);

            // Firing (salvage rifle + demolition charge)
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                if (mouse.leftButton.isPressed && _fireCooldown <= 0f)
                {
                    _fireCooldown = 0.16f;
                    FireShot(18f, DamageKind.Ballistic, 0f, 1.0f, new Color(1f, 0.85f, 0.35f), 0.06f);
                }
                else if (mouse.rightButton.wasPressedThisFrame && _altFireCooldown <= 0f)
                {
                    _altFireCooldown = 1.1f;
                    FireShot(75f, DamageKind.MiningDemolition, 5.5f, 1.3f, new Color(1f, 0.45f, 0.15f), 0.14f);
                }
            }

            PositionScavengerCamera();
        }

        private void UpdateMechEntry(Keyboard kb, float dt)
        {
            if (ActiveMech == null) return;
            float dist = Vector3.Distance(ScavengerRoot.transform.position, ActiveMech.transform.position);
            if (dist > InteractRange)
            {
                _isHotwiring = false;
                _hotwireProgress = 0f;
                return;
            }

            if (ActiveMech.IsHotwired)
            {
                if (kb.eKey.wasPressedThisFrame)
                {
                    EnterMech();
                }
            }
            else
            {
                if (kb.eKey.isPressed)
                {
                    _isHotwiring = true;
                    _hotwireProgress += dt / Mathf.Max(0.2f, ActiveMech.HotwireDurationSeconds);
                    if (_hotwireProgress >= 1f)
                    {
                        _isHotwiring = false;
                        _hotwireProgress = 0f;
                        ActiveMech.IsHotwired = true;
                        SetStatus("SCRAP-STRIDER hotwired! Systems online.", 4f);
                        EnterMech();
                    }
                }
                else
                {
                    _isHotwiring = false;
                    _hotwireProgress = Mathf.Max(0f, _hotwireProgress - dt * 2f);
                }
            }
        }

        private void EnterMech()
        {
            _mode = ActiveControlMode.Mech;
            _yaw = ActiveMech.transform.eulerAngles.y;
            _pitch = 0f;
            ScavengerRoot.SetActive(false);
            ApplyViewVisibility();
            SetStatus("Piloting " + ActiveMech.Callsign + " — Shift: Quick-Boost | Space: Hover | RMB: Bunker-Buster", 5f);
        }

        private void ExitMech()
        {
            Vector3 exitPos = ActiveMech.transform.position - ActiveMech.transform.right * 4.5f + Vector3.up * 0.6f;
            ScavengerRoot.transform.position = exitPos;
            ScavengerRoot.SetActive(true);
            _mode = ActiveControlMode.Scavenger;
            _scavengerVerticalVel = 0f;
            ApplyViewVisibility();
            SetStatus("Disembarked on foot.", 2.5f);
        }

        private void UpdateMech(Keyboard kb, Mouse mouse, float dt)
        {
            if (ActiveMech == null) return;

            if (Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 look = mouse.delta.ReadValue();
                _yaw += look.x * MouseSensitivity;
                _pitch = Mathf.Clamp(_pitch - look.y * MouseSensitivity, -55f, 65f);
                ActiveMech.transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            }

            Vector2 move = ReadMoveInput(kb);
            bool hover = kb.spaceKey.isPressed;
            bool quickBoost = kb.leftShiftKey.wasPressedThisFrame;
            ActiveMech.Drive(move, hover, quickBoost, dt);

            // Auto-scoop salvage right around the mech (uses mech bay capacity).
            TryPickupNearbySalvageFrom(ActiveMech.transform.position, true, 5.2f);

            if (kb.eKey.wasPressedThisFrame)
            {
                ExitMech();
                return;
            }

            if (Cursor.lockState == CursorLockMode.Locked)
            {
                if (mouse.leftButton.isPressed && _fireCooldown <= 0f)
                {
                    _fireCooldown = ActiveMech.AutocannonCooldown;
                    FireShot(28f, DamageKind.Ballistic, 0f, 1.0f, new Color(0.45f, 0.92f, 1f), 0.08f);
                }
                else if (mouse.rightButton.wasPressedThisFrame && _altFireCooldown <= 0f)
                {
                    _altFireCooldown = ActiveMech.BunkerBusterCooldown;
                    FireShot(130f, DamageKind.BunkerBuster, 8.5f, 1.4f, new Color(1f, 0.55f, 0.12f), 0.22f);
                }
            }

            PositionMechCamera(dt);
        }

        private void ToggleRtsView()
        {
            if (_mode != ActiveControlMode.RtsOverview)
            {
                _modeBeforeRts = _mode;
                Transform anchor = _mode == ActiveControlMode.Mech && ActiveMech != null
                    ? ActiveMech.transform
                    : ScavengerRoot.transform;
                _rtsFocusPoint = anchor.position;
                _mode = ActiveControlMode.RtsOverview;
                LockCursor(false);
                SetStatus("RTS Overhead Command View — WASD: Pan | Scroll: Zoom | Q/E: Rotate | Tab: Return", 4f);
            }
            else
            {
                _mode = _modeBeforeRts;
                LockCursor(true);
                ApplyViewVisibility();
            }
        }

        private void UpdateRtsCamera(Keyboard kb, Mouse mouse, float dt)
        {
            if (MainCamera == null) return;

            if (kb.qKey.isPressed) RtsYaw -= 60f * dt;
            if (kb.eKey.isPressed) RtsYaw += 60f * dt;

            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                RtsHeight = Mathf.Clamp(RtsHeight - scroll * 0.05f * RtsZoomSpeed, 18f, 140f);
            }

            Vector2 move = ReadMoveInput(kb);
            Quaternion yawRot = Quaternion.Euler(0f, RtsYaw, 0f);
            Vector3 pan = (yawRot * new Vector3(move.x, 0f, move.y)) * (RtsPanSpeed * (RtsHeight / 50f) * dt);
            _rtsFocusPoint += pan;

            Vector3 camOffset = yawRot * new Vector3(0f, RtsHeight, -RtsHeight * 0.72f);
            Vector3 targetPos = _rtsFocusPoint + camOffset;
            MainCamera.transform.position = Vector3.Lerp(MainCamera.transform.position, targetPos, dt * 8f);
            MainCamera.transform.LookAt(_rtsFocusPoint);
            MainCamera.fieldOfView = Mathf.Lerp(MainCamera.fieldOfView, 58f, dt * 6f);
        }

        private void PositionScavengerCamera()
        {
            if (MainCamera == null || ScavengerRoot == null) return;
            Vector3 head = ScavengerCameraAnchor != null
                ? ScavengerCameraAnchor.position
                : ScavengerRoot.transform.position + Vector3.up * 1.65f;
            Quaternion lookRot = Quaternion.Euler(_pitch, _yaw, 0f);

            if (_thirdPerson)
            {
                Vector3 offset = head + lookRot * new Vector3(0.65f, 0.35f, -4.4f) - head;
                Vector3 desired = head + offset;
                if (RaycastIgnoreSelf(new Ray(head, offset.normalized), offset.magnitude, out RaycastHit hit))
                {
                    desired = hit.point + hit.normal * 0.25f;
                }
                MainCamera.transform.position = desired;
                MainCamera.transform.rotation = lookRot;
            }
            else
            {
                MainCamera.transform.position = head;
                MainCamera.transform.rotation = lookRot;
            }
            MainCamera.fieldOfView = Mathf.Lerp(MainCamera.fieldOfView, _baseFov, Time.deltaTime * 10f);
        }

        private void PositionMechCamera(float dt)
        {
            if (MainCamera == null || ActiveMech == null) return;
            Vector3 anchor = ActiveMech.CockpitAnchor != null
                ? ActiveMech.CockpitAnchor.position
                : ActiveMech.transform.position + Vector3.up * 4.4f;
            Quaternion lookRot = Quaternion.Euler(_pitch, _yaw, 0f);

            if (_thirdPerson)
            {
                Vector3 offset = anchor + lookRot * new Vector3(2.4f, 1.35f, -11.5f) - anchor;
                Vector3 desired = anchor + offset;
                if (RaycastIgnoreSelf(new Ray(anchor, offset.normalized), offset.magnitude, out RaycastHit hit))
                {
                    desired = hit.point + hit.normal * 0.4f;
                }
                MainCamera.transform.position = Vector3.Lerp(MainCamera.transform.position, desired, dt * 16f);
                MainCamera.transform.rotation = lookRot;
            }
            else
            {
                MainCamera.transform.position = anchor + lookRot * new Vector3(0f, 0.1f, 0.6f);
                MainCamera.transform.rotation = lookRot;
            }

            float targetFov = ActiveMech.IsQuickBoosting ? _baseFov + 14f : _baseFov + 4f;
            MainCamera.fieldOfView = Mathf.Lerp(MainCamera.fieldOfView, targetFov, dt * 10f);
        }

        private void FireShot(float damage, DamageKind kind, float splashRadius, float demoBonus, Color tracerColor, float tracerWidth)
        {
            if (MainCamera == null) return;
            Ray ray = new Ray(MainCamera.transform.position, MainCamera.transform.forward);
            Vector3 start = ray.origin + MainCamera.transform.right * (_mode == ActiveControlMode.Mech ? 1.1f : 0.35f) - MainCamera.transform.up * 0.3f;
            Vector3 end = ray.origin + ray.direction * 140f;

            if (RaycastIgnoreSelf(ray, 140f, out RaycastHit hit))
            {
                end = hit.point;
                if (splashRadius > 0f)
                {
                    ApplyExplosiveSplash(hit.point, damage, kind, splashRadius, demoBonus, tracerColor);
                }
                else
                {
                    ApplySingleHit(hit.collider, hit.point, ray.direction, damage, kind, demoBonus);
                }
            }

            StartCoroutine(SpawnTracer(start, end, tracerColor, tracerWidth, 0.08f));
        }

        private bool RaycastIgnoreSelf(Ray ray, float maxDistance, out RaycastHit bestHit)
        {
            bestHit = default;
            RaycastHit[] hits = Physics.RaycastAll(ray, maxDistance);
            float closest = float.MaxValue;
            bool found = false;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null || col.isTrigger) continue;
                if (IsSelfCollider(col)) continue;
                if (hits[i].distance < closest)
                {
                    closest = hits[i].distance;
                    bestHit = hits[i];
                    found = true;
                }
            }
            return found;
        }

        private bool IsSelfCollider(Collider col)
        {
            if (_mode == ActiveControlMode.Scavenger && ScavengerRoot != null && col.transform.IsChildOf(ScavengerRoot.transform))
                return true;
            if (_mode == ActiveControlMode.Mech && ActiveMech != null && col.transform.IsChildOf(ActiveMech.transform))
                return true;
            return false;
        }

        private void ApplySingleHit(Collider col, Vector3 hitPoint, Vector3 dir, float damage, DamageKind kind, float demoBonus)
        {
            DestructibleTarget dt = col.GetComponentInParent<DestructibleTarget>();
            if (dt != null)
            {
                dt.ApplyHit(damage, kind, hitPoint, dir, demoBonus);
                return;
            }

            HostileDummyUnit enemy = col.GetComponentInParent<HostileDummyUnit>();
            if (enemy != null)
            {
                enemy.ApplyHit(damage, dir);
            }
        }

        private void ApplyExplosiveSplash(Vector3 center, float damage, DamageKind kind, float radius, float demoBonus, Color color)
        {
            StartCoroutine(SpawnExplosionFlash(center, radius * 0.65f, color, 0.24f));

            Collider[] hits = Physics.OverlapSphere(center, radius);
            var hitSegments = new System.Collections.Generic.HashSet<DestructibleTarget>();
            var hitEnemies = new System.Collections.Generic.HashSet<HostileDummyUnit>();

            for (int i = 0; i < hits.Length; i++)
            {
                DestructibleTarget dt = hits[i].GetComponentInParent<DestructibleTarget>();
                if (dt != null && hitSegments.Add(dt))
                {
                    Vector3 dir = (dt.transform.position - center).normalized;
                    dt.ApplyHit(damage, kind, center, dir, demoBonus);
                }

                HostileDummyUnit enemy = hits[i].GetComponentInParent<HostileDummyUnit>();
                if (enemy != null && hitEnemies.Add(enemy))
                {
                    enemy.ApplyHit(damage * 0.9f, (enemy.transform.position - center).normalized);
                }
            }
        }

        private void TryPickupNearbySalvage(bool ignoreLimit, float range)
        {
            if (ScavengerRoot == null) return;
            TryPickupNearbySalvageFrom(ScavengerRoot.transform.position, ignoreLimit, range);
        }

        private void TryPickupNearbySalvageFrom(Vector3 origin, bool ignoreLimit, float range)
        {
            if (Inventory == null) return;
            SalvagePickup[] pickups = Object.FindObjectsByType<SalvagePickup>(FindObjectsSortMode.None);
            for (int i = 0; i < pickups.Length; i++)
            {
                if (pickups[i] != null && Vector3.Distance(origin, pickups[i].transform.position) <= range)
                {
                    ResourceType type = pickups[i].ResourceType;
                    int amt = pickups[i].Amount;
                    if (pickups[i].TryCollect(Inventory, ignoreLimit))
                    {
                        SetStatus("+" + amt + " " + type, 2f);
                    }
                    else
                    {
                        SetStatus("Carry weight FULL! Return to camp or use Mech bay.", 2.5f);
                    }
                }
            }
        }

        private void UpdateAimReadout()
        {
            _aimReadout = string.Empty;
            if (_mode == ActiveControlMode.RtsOverview || MainCamera == null) return;

            Ray ray = new Ray(MainCamera.transform.position, MainCamera.transform.forward);
            if (RaycastIgnoreSelf(ray, 120f, out RaycastHit hit))
            {
                DestructibleTarget dt = hit.collider.GetComponentInParent<DestructibleTarget>();
                if (dt != null && dt.Segment != null)
                {
                    int pct = Mathf.RoundToInt((dt.Segment.CurrentHp / dt.Segment.MaxHp) * 100f);
                    string coverText = dt.IsTunnelSeal
                        ? (dt.Segment.TunnelIsOpen ? "BREACHED" : "SEALED (use RMB)")
                        : (dt.Segment.ProvidesCover ? "COVER: YES" : "COVER: LOST");
                    _aimReadout = dt.DisplayLabel + "  |  " + pct + "% HP  |  " + dt.Segment.State + "  |  " + coverText;
                    return;
                }

                HostileDummyUnit enemy = hit.collider.GetComponentInParent<HostileDummyUnit>();
                if (enemy != null)
                {
                    int pct = Mathf.RoundToInt((enemy.CurrentHp / enemy.MaxHp) * 100f);
                    _aimReadout = enemy.UnitLabel + "  |  " + pct + "% HP";
                }
            }
        }

        private void ApplyViewVisibility()
        {
            if (ScavengerMesh != null)
            {
                ScavengerMesh.SetActive(_mode == ActiveControlMode.Scavenger && _thirdPerson);
            }
        }

        private static Vector2 ReadMoveInput(Keyboard kb)
        {
            float x = 0f;
            float y = 0f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) x += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) x -= 1f;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) y += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) y -= 1f;
            return new Vector2(x, y);
        }

        private static void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void SetStatus(string msg, float duration)
        {
            _statusMessage = msg;
            _statusTimer = duration;
        }

        private IEnumerator SpawnTracer(Vector3 start, Vector3 end, Color color, float width, float duration)
        {
            GameObject go = new GameObject("Tracer");
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.SetPosition(0, start);
            lr.SetPosition(1, end);
            lr.startWidth = width;
            lr.endWidth = width * 0.4f;
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            Material mat = new Material(shader);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            lr.material = mat;
            yield return new WaitForSeconds(duration);
            Destroy(go);
        }

        private IEnumerator SpawnExplosionFlash(Vector3 pos, float radius, Color color, float duration)
        {
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "ExplosionFlash";
            Collider col = sphere.GetComponent<Collider>();
            if (col != null) Destroy(col);
            sphere.transform.position = pos;
            sphere.transform.localScale = Vector3.one * 0.5f;

            Renderer r = sphere.GetComponent<Renderer>();
            if (r != null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                Material mat = new Material(shader);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
                r.material = mat;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / duration;
                sphere.transform.localScale = Vector3.one * Mathf.Lerp(0.5f, radius * 2f, t);
                yield return null;
            }
            Destroy(sphere);
        }

        private void OnGUI()
        {
            GUIStyle boxStyle = new GUIStyle(GUI.skin.box);
            boxStyle.alignment = TextAnchor.UpperLeft;
            boxStyle.fontSize = 13;
            boxStyle.normal.textColor = Color.white;

            // Top-left Mode & Resources Panel
            string modeLabel = _mode == ActiveControlMode.Mech
                ? "MODE: MECH (" + (ActiveMech != null ? ActiveMech.Callsign : "N/A") + ") [" + (_thirdPerson ? "TPS" : "FPS") + "]"
                : (_mode == ActiveControlMode.RtsOverview ? "MODE: RTS OVERHEAD" : "MODE: SCAVENGER [" + (_thirdPerson ? "TPS" : "FPS") + "]");

            string stats = modeLabel
                + "\nScrap: " + (Inventory != null ? Inventory.GetAmount(ResourceType.ScrapMetal) : 0)
                + "   Alloy: " + (Inventory != null ? Inventory.GetAmount(ResourceType.Alloy) : 0)
                + "   Tech: " + (Inventory != null ? Inventory.GetAmount(ResourceType.FirstWaveTech) : 0);

            if (Inventory != null)
            {
                stats += "\nCarry Weight: " + Inventory.CurrentCarryWeightKg.ToString("0.0") + " / " + Inventory.MaxCarryWeightKg.ToString("0") + " kg";
            }

            if (_mode == ActiveControlMode.Mech && ActiveMech != null)
            {
                stats += "\nAP: " + Mathf.RoundToInt(ActiveMech.CurrentAp) + " / " + Mathf.RoundToInt(ActiveMech.MaxAp)
                    + "   EN: " + Mathf.RoundToInt(ActiveMech.CurrentEnergy) + " / " + Mathf.RoundToInt(ActiveMech.MaxEnergy)
                    + "   QB: " + (ActiveMech.QuickBoostReady ? "READY" : "COOL");
            }

            GUI.Box(new Rect(14, 14, 340, _mode == ActiveControlMode.Mech ? 94 : 74), stats, boxStyle);

            // Top-right controls card
            if (_showControls)
            {
                string controls = "CONTROLS [H hide]\n"
                    + "WASD: Move / Pan\n"
                    + "Mouse: Look (Esc unlocks)\n"
                    + "V: Toggle FPS / TPS\n"
                    + "E: Hotwire / Enter / Exit Mech\n"
                    + "Space: Jump / Mech Hover\n"
                    + "Shift: Sprint / Mech Quick-Boost\n"
                    + "LMB: Rifle / Autocannon\n"
                    + "RMB: Demo Charge / Bunker-Buster\n"
                    + "Tab: RTS Overhead View";
                GUI.Box(new Rect(Screen.width - 254, 14, 240, 185), controls, boxStyle);
            }

            // Crosshair & Target Readout
            if (_mode != ActiveControlMode.RtsOverview)
            {
                float cx = Screen.width * 0.5f;
                float cy = Screen.height * 0.5f;
                GUI.Box(new Rect(cx - 3, cy - 3, 6, 6), string.Empty);

                if (!string.IsNullOrEmpty(_aimReadout))
                {
                    GUI.Box(new Rect(cx - 210, cy + 20, 420, 28), _aimReadout, boxStyle);
                }
            }

            // Mech entry / hotwire prompt
            if (_mode == ActiveControlMode.Scavenger && ActiveMech != null && ScavengerRoot != null)
            {
                float d = Vector3.Distance(ScavengerRoot.transform.position, ActiveMech.transform.position);
                if (d <= InteractRange)
                {
                    string prompt = ActiveMech.IsHotwired
                        ? "[E] Enter " + ActiveMech.Callsign
                        : (_isHotwiring
                            ? "Hotwiring " + ActiveMech.Callsign + "... " + Mathf.RoundToInt(_hotwireProgress * 100f) + "%"
                            : "[Hold E] Hotwire " + ActiveMech.Callsign);
                    GUI.Box(new Rect(Screen.width * 0.5f - 140, Screen.height - 96, 280, 32), prompt, boxStyle);
                }
            }

            // Transient status toast
            if (_statusTimer > 0f && !string.IsNullOrEmpty(_statusMessage))
            {
                GUI.Box(new Rect(Screen.width * 0.5f - 250, Screen.height - 52, 500, 30), _statusMessage, boxStyle);
            }
        }
    }
}
