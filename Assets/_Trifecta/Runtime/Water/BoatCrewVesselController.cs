using UnityEngine;
using UnityEngine.InputSystem;

namespace Trifecta.Runtime.Water
{
    /// <summary>
    /// Boat Crew-style PT boat buoyancy, hydrodynamics, and interactive wake generator.
    /// Features:
    /// - Multi-point hull buoyancy sampling both Gerstner swells and dynamic wake/splash waves
    /// - High-speed PT-boat planing lift (bow rises and skips across crests)
    /// - Strong keel lateral drift reduction so the boat carves crisply instead of sliding sideways
    /// - Speed/throttle-dependent rudder with snappy helm-reversal impulse (for dodging shells)
    /// - Wide hull interaction pads that carve persistent Kelvin wakes & foam into BoatCrewOcean
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class BoatCrewVesselController : MonoBehaviour
    {
        [Header("Ocean Reference")]
        [Tooltip("Leave empty to auto-bind to BoatCrewOcean.Instance.")]
        public BoatCrewOcean Ocean;

        [Header("Control Mode")]
        [Tooltip("Enable keyboard controls (W/S throttle, A/D rudder, Q/E sea state, Space test shell splash).")]
        public bool PlayerControlled = true;
        [Tooltip("Show a lightweight on-screen telemetry HUD when PlayerControlled is enabled.")]
        public bool ShowHud = true;

        [Header("Hull Buoyancy")]
        [Tooltip("Local-space buoyancy sample points along the hull. Auto-populated if empty.")]
        public Vector3[] FloatPoints = new Vector3[]
        {
            new Vector3( 0.0f, -0.4f,  6.2f),  // Bow
            new Vector3(-1.8f, -0.5f,  2.2f),  // Port forward chine
            new Vector3( 1.8f, -0.5f,  2.2f),  // Starboard forward chine
            new Vector3(-2.0f, -0.5f, -3.5f),  // Port aft quarter
            new Vector3( 2.0f, -0.5f, -3.5f),  // Starboard aft quarter
            new Vector3( 0.0f, -0.5f, -6.2f)   // Stern transom
        };
        [Tooltip("Submersion depth (meters) at which a float point reaches full buoyancy force.")]
        public float FullSubmersionDepth = 1.6f;
        [Tooltip("Buoyancy force multiplier relative to weight (1.8-2.6 feels snappy and seaworthy).")]
        public float BuoyancyStrength = 2.15f;
        [Tooltip("Vertical water damping per submerged point (prevents endless bouncing).")]
        public float VerticalWaterDrag = 2.8f;
        [Tooltip("Horizontal water drag when hull is submerged.")]
        public float LongitudinalDrag = 0.35f;
        [Tooltip("Strong lateral keel grip that eliminates hovercraft-like sideways drift.")]
        public float KeelAntiDriftStrength = 4.2f;
        [Tooltip("Righting torque keeping the hull upright even in steep storm swells.")]
        public float SelfRightingTorque = 3.2f;
        [Tooltip("Local-space center of mass offset (keep Y negative for keel stability).")]
        public Vector3 CenterOfMassOffset = new Vector3(0f, -0.75f, -0.35f);

        [Header("PT Boat Propulsion & Rudder")]
        [Tooltip("Maximum forward cruise/flank speed in meters/sec (~18 m/s ≈ 35 knots).")]
        public float MaxForwardSpeed = 18f;
        [Tooltip("Maximum reverse speed in meters/sec.")]
        public float MaxReverseSpeed = 6f;
        [Tooltip("Forward engine thrust acceleration (m/s^2).")]
        public float EngineAcceleration = 11f;
        [Tooltip("Rudder yaw torque strength at cruising speed.")]
        public float RudderTurnAuthority = 2.1f;
        [Tooltip("Extra responsive steering impulse when rapidly reversing rudder direction.")]
        public float RudderChangeImpulse = 0.75f;
        [Tooltip("Fraction of forward speed scrubbed while holding a hard turn (Boat Crew turn drag).")]
        [Range(0f, 0.5f)] public float TurnSpeedLossFactor = 0.22f;
        [Tooltip("Bow planing lift applied at high forward speed.")]
        public float PlaningBowLift = 1.15f;
        [Tooltip("Roll banking factor when carving a turn.")]
        public float TurnBankTorque = 1.35f;

        [Header("Wake Generation (Hull Interaction Pads)")]
        [Tooltip("Generate real-time physical Kelvin wakes and foam trails in BoatCrewOcean.")]
        public bool EmitWakes = true;
        [Tooltip("Radius of each hull interaction pad (meters). Wide pads produce Boat Crew-style wakes.")]
        public float WakePadRadius = 2.6f;
        [Tooltip("Wave height disturbance emitted by hull movement.")]
        public float WakeWaveStrength = 0.11f;
        [Tooltip("Foam ribbon intensity stamped behind the stern/propellers.")]
        public float WakeFoamStrength = 0.38f;

        [Header("Runtime Telemetry (Read-Only)")]
        public float CurrentThrottle;
        public float CurrentRudder;
        public float ForwardSpeedKnots;
        public float SubmergedFraction;

        private Rigidbody _rb;
        private float _previousRudderSign;
        private float _rudderImpulseCooldown;
        private float _splashCooldown;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            ConfigureDefaultRigidbody();
        }

        private void Start()
        {
            if (Ocean == null) Ocean = BoatCrewOcean.Instance;
            if (PlayerControlled && Ocean != null && Ocean.FollowTarget == null)
            {
                Ocean.FollowTarget = transform;
            }
        }

        private void Update()
        {
            if (!PlayerControlled) return;

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            // Throttle input (W / S)
            float throttleInput = 0f;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) throttleInput += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) throttleInput -= 1f;

            // Smooth engine telegraph response
            float targetThrottle = throttleInput;
            CurrentThrottle = Mathf.MoveTowards(CurrentThrottle, targetThrottle, Time.deltaTime * 1.8f);

            // Rudder input (A / D)
            float rudderInput = 0f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) rudderInput += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) rudderInput -= 1f;
            CurrentRudder = Mathf.MoveTowards(CurrentRudder, rudderInput, Time.deltaTime * 4.5f);

            // Live Sea State control (Q / E) to test calm lagoon -> heavy storm swells
            if (Ocean != null)
            {
                if (kb.qKey.isPressed) Ocean.SeaState = Mathf.Clamp(Ocean.SeaState - Time.deltaTime * 0.4f, 0f, 1.5f);
                if (kb.eKey.isPressed) Ocean.SeaState = Mathf.Clamp(Ocean.SeaState + Time.deltaTime * 0.4f, 0f, 1.5f);

                // Spacebar: drop a test naval shell splash near the boat to see physical expanding waves
                if (_splashCooldown > 0f) _splashCooldown -= Time.deltaTime;
                if (kb.spaceKey.wasPressedThisFrame && _splashCooldown <= 0f)
                {
                    Vector3 flatFwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                    Vector3 flatRight = Vector3.ProjectOnPlane(transform.right, Vector3.up).normalized;
                    Vector3 splashPos = transform.position + flatFwd * 16f + flatRight * Random.Range(-10f, 10f);
                    Ocean.AddSplashImpulse(splashPos, radius: 5.5f, strength: 1.8f, foamAmount: 1.35f);
                    _splashCooldown = 0.25f;
                }
            }
        }

        private void FixedUpdate()
        {
            if (Ocean == null) Ocean = BoatCrewOcean.Instance;
            if (Ocean == null || _rb == null) return;

            float dt = Time.fixedDeltaTime;
            if (_rudderImpulseCooldown > 0f) _rudderImpulseCooldown -= dt;

            ApplyMultiPointBuoyancy(dt);
            ApplyHydrodynamicsAndPropulsion(dt);
            EmitHullWakes();

            float fwdSpeedMs = Vector3.Dot(_rb.linearVelocity, transform.forward);
            ForwardSpeedKnots = fwdSpeedMs * 1.94384f;
        }

        private void ConfigureDefaultRigidbody()
        {
            // Sensible defaults for a WWII PT boat if still using Unity's default 1kg Rigidbody
            if (_rb.mass < 10f) _rb.mass = 12000f;
            if (_rb.linearDamping < 0.01f) _rb.linearDamping = 0.08f;
            if (_rb.angularDamping < 0.1f) _rb.angularDamping = 1.6f;

            // Lower center of mass below waterline for authentic keel stability
            _rb.centerOfMass = CenterOfMassOffset;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
        }

        private void ApplyMultiPointBuoyancy(float dt)
        {
            if (FloatPoints == null || FloatPoints.Length == 0) return;

            int count = FloatPoints.Length;
            float weightPerPoint = (_rb.mass * Physics.gravity.magnitude) / count;
            int submergedCount = 0;
            float totalSubmersion = 0f;

            for (int i = 0; i < count; i++)
            {
                Vector3 worldPt = transform.TransformPoint(FloatPoints[i]);
                Ocean.SampleWater(worldPt, out float waterY, out Vector3 waterNormal, out _);

                float depth = waterY - worldPt.y;
                if (depth <= 0f) continue;

                submergedCount++;
                float submersion = Mathf.Clamp01(depth / Mathf.Max(0.2f, FullSubmersionDepth));
                totalSubmersion += submersion;

                // Upward buoyancy force slightly aligned with wave slope so cross-waves push & roll the hull
                Vector3 liftDir = Vector3.Slerp(Vector3.up, waterNormal, 0.28f).normalized;
                Vector3 buoyancyForce = liftDir * (weightPerPoint * BuoyancyStrength * submersion);

                // Local velocity at this hull point for vertical wave-slap damping
                Vector3 ptVel = _rb.GetPointVelocity(worldPt);
                Vector3 verticalDamp = -Vector3.up * (ptVel.y * VerticalWaterDrag * (_rb.mass / count) * submersion);

                _rb.AddForceAtPosition(buoyancyForce + verticalDamp, worldPt, ForceMode.Force);
            }

            SubmergedFraction = totalSubmersion / count;

            // Gentle self-righting keel torque so big shell waves rock the boat dramatically without capsizing it
            if (submergedCount > 0)
            {
                Vector3 uprightAxis = Vector3.Cross(transform.up, Vector3.up);
                _rb.AddTorque(uprightAxis * (_rb.mass * SelfRightingTorque * SubmergedFraction), ForceMode.Force);
            }
        }

        private void ApplyHydrodynamicsAndPropulsion(float dt)
        {
            if (SubmergedFraction <= 0.02f) return;

            float waterGrip = Mathf.Clamp01(SubmergedFraction * 1.4f);

            // Project hull basis onto horizontal plane for clean keel/rudder math
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

            Vector3 vel = _rb.linearVelocity;
            float fwdSpeed = Vector3.Dot(vel, fwd);
            float lateralSpeed = Vector3.Dot(vel, right);

            // 1. Sharp keel anti-drift force (guides the hull cleanly through turns like Boat Crew)
            float lateralCancel = -lateralSpeed * KeelAntiDriftStrength * waterGrip;
            _rb.AddForce(right * (lateralCancel * _rb.mass), ForceMode.Force);

            // 2. Longitudinal drag + turn speed scrub
            float turnDrag = Mathf.Abs(CurrentRudder) * TurnSpeedLossFactor * Mathf.Abs(fwdSpeed);
            float longDrag = -(fwdSpeed * LongitudinalDrag + Mathf.Sign(fwdSpeed) * turnDrag) * waterGrip;
            _rb.AddForce(fwd * (longDrag * _rb.mass), ForceMode.Force);

            // 3. Engine propulsion (clamped smoothly near max forward/reverse speeds)
            if (Mathf.Abs(CurrentThrottle) > 0.01f)
            {
                float maxSpeed = CurrentThrottle > 0f ? MaxForwardSpeed : MaxReverseSpeed;
                float speedRatio = Mathf.Abs(fwdSpeed) / Mathf.Max(0.5f, maxSpeed);
                float thrustFactor = Mathf.Clamp01(1.15f - speedRatio);
                Vector3 propPoint = transform.TransformPoint(new Vector3(0f, -0.45f, -5.5f));
                _rb.AddForceAtPosition(fwd * (CurrentThrottle * EngineAcceleration * thrustFactor * _rb.mass * waterGrip), propPoint, ForceMode.Force);
            }

            // 4. Rudder steering: scales with forward flow + prop wash (weak when stationary & idle)
            float flowAuthority = Mathf.Clamp01(Mathf.Abs(fwdSpeed) / 4.5f + Mathf.Abs(CurrentThrottle) * 0.35f);
            float reverseSign = fwdSpeed < -0.5f ? -1f : 1f;
            float yawTorque = CurrentRudder * reverseSign * RudderTurnAuthority * flowAuthority * waterGrip;
            _rb.AddTorque(Vector3.up * (yawTorque * _rb.mass), ForceMode.Force);

            // Responsive rudder-change impulse (Boat Crew signature feel for evading bombardments)
            float rudderSign = Mathf.Abs(CurrentRudder) > 0.25f ? Mathf.Sign(CurrentRudder) : 0f;
            if (rudderSign != 0f && rudderSign != _previousRudderSign && _rudderImpulseCooldown <= 0f && flowAuthority > 0.25f)
            {
                _rb.AddTorque(Vector3.up * (rudderSign * reverseSign * RudderChangeImpulse * flowAuthority * _rb.mass), ForceMode.Impulse);
                _rudderImpulseCooldown = 0.35f;
            }
            if (rudderSign != 0f) _previousRudderSign = rudderSign;

            // 5. PT boat planing lift (raises bow slightly at flank speed) & turn banking
            float planingFactor = Mathf.Clamp01((fwdSpeed - 5f) / Mathf.Max(1f, MaxForwardSpeed - 5f));
            if (planingFactor > 0.01f)
            {
                Vector3 bowPos = transform.TransformPoint(new Vector3(0f, -0.2f, 5.5f));
                _rb.AddForceAtPosition(Vector3.up * (PlaningBowLift * planingFactor * _rb.mass * 0.8f), bowPos, ForceMode.Force);
            }

            float bankTorque = -CurrentRudder * planingFactor * TurnBankTorque * waterGrip;
            _rb.AddTorque(transform.forward * (bankTorque * _rb.mass), ForceMode.Force);
        }

        private void EmitHullWakes()
        {
            if (!EmitWakes || Ocean == null || SubmergedFraction <= 0.05f) return;

            Vector3 vel = _rb.linearVelocity;
            float speed = new Vector2(vel.x, vel.z).magnitude;
            if (speed < 0.6f) return;

            float turnBoost = 1f + Mathf.Abs(CurrentRudder) * 0.45f;

            // Bow displacement pad (creates the leading V-shaped Kelvin wave arms)
            Vector3 bowPad = transform.TransformPoint(new Vector3(0f, 0f, 4.8f));
            Ocean.AddWakeDisturbance(bowPad, vel, WakePadRadius * 0.9f, WakeWaveStrength * 0.85f, WakeFoamStrength * 0.55f);

            // Wide port & starboard stern pads + propeller wash (signature Boat Crew broad white wake)
            Vector3 portStern = transform.TransformPoint(new Vector3(-1.8f, 0f, -4.5f));
            Vector3 stbdStern = transform.TransformPoint(new Vector3( 1.8f, 0f, -4.5f));
            Ocean.AddWakeDisturbance(portStern, vel, WakePadRadius, WakeWaveStrength * turnBoost, WakeFoamStrength * turnBoost);
            Ocean.AddWakeDisturbance(stbdStern, vel, WakePadRadius, WakeWaveStrength * turnBoost, WakeFoamStrength * turnBoost);
        }

        private void OnDrawGizmosSelected()
        {
            if (FloatPoints == null) return;
            Gizmos.color = new Color(0.15f, 0.85f, 1f, 0.85f);
            for (int i = 0; i < FloatPoints.Length; i++)
            {
                Vector3 wp = transform.TransformPoint(FloatPoints[i]);
                Gizmos.DrawWireSphere(wp, 0.45f);
            }
        }

        private void OnGUI()
        {
            if (!PlayerControlled || !ShowHud) return;

            GUI.Box(new Rect(14, 14, 330, 128), "BOAT CREW WATER SYSTEM");
            float sea = Ocean != null ? Ocean.SeaState : 0f;
            string throttleLabel = CurrentThrottle > 0.1f
                ? $"AHEAD {(int)(CurrentThrottle * 100)}%"
                : (CurrentThrottle < -0.1f ? $"ASTERN {(int)(-CurrentThrottle * 100)}%" : "ALL STOP");

            GUI.Label(new Rect(26, 40, 310, 22), $"Speed: {ForwardSpeedKnots:0.0} kts   |   Engine: {throttleLabel}");
            GUI.Label(new Rect(26, 62, 310, 22), $"Rudder: {(CurrentRudder * 35f):+0;-0;0} deg   |   Sea State: {sea:0.00}");
            GUI.Label(new Rect(26, 88, 310, 20), "[W/S] Throttle   [A/D] Rudder   [Q/E] Sea State");
            GUI.Label(new Rect(26, 108, 310, 20), "[Space] Drop Shell Splash Wave");
        }
    }
}
