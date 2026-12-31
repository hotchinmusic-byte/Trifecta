using UnityEngine;

namespace Trifecta.Gameplay
{
    /// <summary>
    /// Lightweight procedural animation driver for GrayscaleHumanoidBuilder rigs.
    /// Drives leg/arm swing, body bob, idle breathing, and gather/aim poses from
    /// world-space velocity with zero Animator asset dependencies.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HumanoidAnimatorLite : MonoBehaviour
    {
        public Transform hipsPivot;
        public Transform torsoPivot;
        public Transform leftArmPivot;
        public Transform rightArmPivot;
        public Transform leftLegPivot;
        public Transform rightLegPivot;
        public Transform selectionRing;

        public Transform capePivot;
        public float baseHipsY = 0.92f;
        public bool isGathering;
        public bool isAiming;
        public bool isHandsUp;
        public bool isIntimidating;
        public bool isRagdolled { get; private set; }

        private Vector3 _lastVel;
        private Vector2 _physicsLean;
        private Vector2 _physicsLeanVel;
        private float _recoilKick;

        public void TriggerRagdoll(Vector3 impulse)
        {
            if (isRagdolled) return;
            isRagdolled = true;

            CharacterController cc = GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            UnityEngine.AI.NavMeshAgent nav = GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (nav != null) nav.enabled = false;

            Rigidbody hipsRb = SetupRagdollPart(hipsPivot, new Vector3(0.36f, 0.22f, 0.22f), 18f, null);
            SetupRagdollPart(torsoPivot, new Vector3(0.40f, 0.48f, 0.26f), 22f, hipsRb);
            SetupRagdollPart(leftArmPivot, new Vector3(0.11f, 0.50f, 0.11f), 5f, hipsRb);
            SetupRagdollPart(rightArmPivot, new Vector3(0.11f, 0.50f, 0.11f), 5f, hipsRb);
            SetupRagdollPart(leftLegPivot, new Vector3(0.14f, 0.72f, 0.15f), 8f, hipsRb);
            SetupRagdollPart(rightLegPivot, new Vector3(0.14f, 0.72f, 0.15f), 8f, hipsRb);

            if (hipsRb != null)
                hipsRb.AddForce(impulse + Vector3.up * 1.5f, ForceMode.Impulse);
        }

        private static Rigidbody SetupRagdollPart(Transform part, Vector3 boxSize, float mass, Rigidbody connectedBody)
        {
            if (part == null) return null;
            BoxCollider col = part.GetComponent<BoxCollider>();
            if (col == null)
            {
                col = part.gameObject.AddComponent<BoxCollider>();
                col.size = boxSize;
            }
            Rigidbody rb = part.GetComponent<Rigidbody>();
            if (rb == null) rb = part.gameObject.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.linearDamping = 0.4f;
            rb.angularDamping = 0.6f;

            if (connectedBody != null)
            {
                CharacterJoint joint = part.GetComponent<CharacterJoint>();
                if (joint == null) joint = part.gameObject.AddComponent<CharacterJoint>();
                joint.connectedBody = connectedBody;
            }
            return rb;
        }

        private Vector3 _lastPos;
        private float _walkPhase;
        private float _idlePhase;

        private void Awake()
        {
            _lastPos = transform.position;
            _idlePhase = Random.Range(0f, Mathf.PI * 2f);
        }

        public void ApplyRecoil(float amount = 14f)
        {
            _recoilKick = Mathf.Min(28f, _recoilKick + amount);
        }

        private void LateUpdate()
        {
            if (isRagdolled) return;
            Vector3 delta = transform.position - _lastPos;
            delta.y = 0f;
            float dt = Mathf.Max(0.0001f, Time.deltaTime);
            Vector3 worldVel = delta / dt;
            float speed = worldVel.magnitude;
            _lastPos = transform.position;

            // TABS-style spring physics lean from acceleration & momentum
            Vector3 accel = (worldVel - _lastVel) / dt;
            _lastVel = worldVel;
            Vector3 localAccel = transform.InverseTransformDirection(accel);
            Vector2 targetLean = new Vector2(
                Mathf.Clamp(-localAccel.z * 0.45f, -18f, 18f),
                Mathf.Clamp(localAccel.x * 0.45f, -16f, 16f));
            _physicsLean = Vector2.SmoothDamp(_physicsLean, targetLean, ref _physicsLeanVel, 0.14f, 180f, dt);
            _recoilKick = Mathf.Lerp(_recoilKick, 0f, 12f * dt);

            float moveFactor = Mathf.Clamp01(speed / 5.5f);
            _idlePhase += dt * 2.1f;

            if (capePivot != null)
            {
                float capeFlutter = Mathf.Sin(_idlePhase * 3.8f) * (3f + 7f * moveFactor);
                capePivot.localRotation = Quaternion.Euler(10f + moveFactor * 26f + capeFlutter, 0f, 0f);
            }

            if (moveFactor > 0.08f)
            {
                _walkPhase += dt * Mathf.Lerp(5.5f, 11.5f, moveFactor);
                float swing = Mathf.Sin(_walkPhase) * 32f * moveFactor;
                float bob = Mathf.Abs(Mathf.Sin(_walkPhase)) * 0.055f * moveFactor;

                SetLocalRotX(leftLegPivot, swing);
                SetLocalRotX(rightLegPivot, -swing);

                if (isHandsUp)
                {
                    SetLocalRotX(leftArmPivot, -158f);
                    SetLocalRotX(rightArmPivot, -158f);
                }
                else if (isIntimidating)
                {
                    SetLocalRotX(leftArmPivot, -42f);
                    SetLocalRotX(rightArmPivot, -86f);
                }
                else if (isAiming)
                {
                    SetLocalRotX(leftArmPivot, -swing * 0.35f);
                    SetLocalRotX(rightArmPivot, -72f);
                }
                else
                {
                    SetLocalRotX(leftArmPivot, -swing * 0.85f);
                    SetLocalRotX(rightArmPivot, swing * 0.85f);
                }

                if (hipsPivot != null)
                    hipsPivot.localPosition = new Vector3(0f, baseHipsY + bob, 0f);
                if (torsoPivot != null)
                    torsoPivot.localRotation = Quaternion.Euler(8f * moveFactor + _physicsLean.x - _recoilKick, Mathf.Sin(_walkPhase) * 4.5f * moveFactor, _physicsLean.y);
            }
            else
            {
                float breath = Mathf.Sin(_idlePhase) * 0.016f;
                LerpLocalRotX(leftLegPivot, 0f, 10f * dt);
                LerpLocalRotX(rightLegPivot, 0f, 10f * dt);

                if (isHandsUp)
                {
                    float tremble = Mathf.Sin(_idlePhase * 7f) * 3.5f;
                    LerpLocalRotX(leftArmPivot, -160f + tremble, 10f * dt);
                    LerpLocalRotX(rightArmPivot, -160f - tremble, 10f * dt);
                    if (torsoPivot != null)
                        torsoPivot.localRotation = Quaternion.Slerp(torsoPivot.localRotation, Quaternion.Euler(-4f, 0f, 0f), 8f * dt);
                }
                else if (isIntimidating)
                {
                    LerpLocalRotX(rightArmPivot, -88f, 12f * dt);
                    LerpLocalRotX(leftArmPivot, -48f, 12f * dt);
                    if (torsoPivot != null)
                        torsoPivot.localRotation = Quaternion.Slerp(torsoPivot.localRotation, Quaternion.Euler(10f, -6f, 0f), 8f * dt);
                }
                else if (isGathering)
                {
                    float chop = Mathf.Sin(_idlePhase * 3.2f) * 28f - 45f;
                    SetLocalRotX(rightArmPivot, chop);
                    SetLocalRotX(leftArmPivot, -25f);
                    if (torsoPivot != null)
                        torsoPivot.localRotation = Quaternion.Euler(14f, 0f, 0f);
                }
                else if (isAiming)
                {
                    LerpLocalRotX(rightArmPivot, -75f, 12f * dt);
                    LerpLocalRotX(leftArmPivot, -18f, 12f * dt);
                    if (torsoPivot != null)
                        torsoPivot.localRotation = Quaternion.Slerp(torsoPivot.localRotation, Quaternion.identity, 10f * dt);
                }
                else
                {
                    LerpLocalRotX(leftArmPivot, 0f, 10f * dt);
                    LerpLocalRotX(rightArmPivot, 0f, 10f * dt);
                    if (torsoPivot != null)
                        torsoPivot.localRotation = Quaternion.Slerp(torsoPivot.localRotation, Quaternion.identity, 8f * dt);
                }

                if (hipsPivot != null)
                    hipsPivot.localPosition = new Vector3(0f, baseHipsY + breath, 0f);
            }
        }

        public void SetSelectedVisual(bool selected)
        {
            if (selectionRing != null)
                selectionRing.gameObject.SetActive(selected);
        }

        private static void SetLocalRotX(Transform t, float xDeg)
        {
            if (t == null) return;
            t.localRotation = Quaternion.Euler(xDeg, 0f, 0f);
        }

        private static void LerpLocalRotX(Transform t, float targetXDeg, float alpha)
        {
            if (t == null) return;
            t.localRotation = Quaternion.Slerp(t.localRotation, Quaternion.Euler(targetXDeg, 0f, 0f), alpha);
        }
    }

    /// <summary>
    /// Builds a clean, proportioned, matte-grayscale 3D humanoid settler rig from primitives
    /// to replace placeholder capsules. Adds subtle visor/shoulder accents and a ground
    /// selection ring while keeping existing CharacterController physics untouched.
    /// </summary>
    public static class GrayscaleHumanoidBuilder
    {
        public const string VisualRootName = "GrayscaleHumanoid_Rig";

        private static Material _matDark;
        private static Material _matMid;
        private static Material _matLight;
        private static Material _matSkinGray;
        private static Material _matVisor;
        private static Material _matFriendlyBand;
        private static Material _matHostileBand;
        private static Material _matSelectRing;

        public static HumanoidAnimatorLite EnsureHumanoidVisual(GameObject host, bool isFriendly, bool isPlayerCommander = false)
        {
            if (host == null) return null;

            Transform existing = host.transform.Find(VisualRootName);
            if (existing != null)
            {
                HumanoidAnimatorLite existingAnim = host.GetComponent<HumanoidAnimatorLite>();
                if (existingAnim != null)
                    return existingAnim;
            }

            // Hide bare capsule placeholder renderer while keeping colliders/controllers
            MeshRenderer rootMr = host.GetComponent<MeshRenderer>();
            if (rootMr != null)
                rootMr.enabled = false;

            EnsureMaterials();

            // Detect CharacterController offset so feet always plant neatly on the ground
            float feetOffsetY = -1.0f;
            CharacterController cc = host.GetComponent<CharacterController>();
            if (cc != null)
                feetOffsetY = cc.center.y - (cc.height * 0.5f);

            GameObject rigRoot = new GameObject(VisualRootName);
            rigRoot.transform.SetParent(host.transform, false);
            rigRoot.transform.localPosition = new Vector3(0f, feetOffsetY, 0f);
            rigRoot.transform.localRotation = Quaternion.identity;

            // Ground selection ring
            Transform ring = BuildSelectionRing(rigRoot.transform);

            // Hips / Pelvis pivot (TABS + Helldivers smooth capsule anatomy, no blocky cubes)
            GameObject hips = new GameObject("Hips");
            hips.transform.SetParent(rigRoot.transform, false);
            hips.transform.localPosition = new Vector3(0f, 0.92f, 0f);
            AddPart(hips.transform, PrimitiveType.Capsule, "Pelvis", new Vector3(0f, 0f, 0f), new Vector3(0.32f, 0.12f, 0.24f), _matDark, new Vector3(0f, 0f, 90f));

            // Torso pivot
            GameObject torso = new GameObject("Torso");
            torso.transform.SetParent(hips.transform, false);
            torso.transform.localPosition = new Vector3(0f, 0.08f, 0f);

            // Tapered tactical torso, armored chest rig, rounded pauldrons & backpack
            AddPart(torso.transform, PrimitiveType.Capsule, "TorsoCore", new Vector3(0f, 0.26f, 0f), new Vector3(0.34f, 0.26f, 0.24f), _matMid);
            AddPart(torso.transform, PrimitiveType.Sphere, "ChestRig", new Vector3(0f, 0.36f, 0.03f), new Vector3(0.38f, 0.28f, 0.26f), _matLight);
            AddPart(torso.transform, PrimitiveType.Capsule, "Backpack", new Vector3(0f, 0.32f, -0.17f), new Vector3(0.24f, 0.18f, 0.14f), _matDark);
            AddPart(torso.transform, PrimitiveType.Sphere, "PauldronL", new Vector3(-0.24f, 0.44f, 0f), new Vector3(0.18f, 0.16f, 0.18f), _matLight);
            AddPart(torso.transform, PrimitiveType.Sphere, "PauldronR", new Vector3(0.24f, 0.44f, 0f), new Vector3(0.18f, 0.16f, 0.18f), _matLight);

            // Helldiver-style flowing cape on Commander & tactical shoulder stripe on units
            Material bandMat = isFriendly ? _matFriendlyBand : _matHostileBand;
            AddPart(torso.transform, PrimitiveType.Cylinder, "ArmbandL", new Vector3(-0.26f, 0.42f, 0f), new Vector3(0.14f, 0.025f, 0.14f), bandMat);
            Transform capePivot = null;
            if (isPlayerCommander || isFriendly)
            {
                GameObject cape = new GameObject("CapePivot");
                cape.transform.SetParent(torso.transform, false);
                cape.transform.localPosition = new Vector3(0f, 0.48f, -0.14f);
                AddPart(cape.transform, PrimitiveType.Cube, "TacticalCape", new Vector3(0f, -0.36f, -0.05f), new Vector3(0.36f, 0.72f, 0.025f), isPlayerCommander ? _matDark : _matMid, new Vector3(8f, 0f, 0f));
                capePivot = cape.transform;
            }

            // Neck, Helldiver-style rounded helmet & curved visor
            AddPart(torso.transform, PrimitiveType.Cylinder, "Neck", new Vector3(0f, 0.54f, 0f), new Vector3(0.11f, 0.06f, 0.11f), _matDark);
            AddPart(torso.transform, PrimitiveType.Sphere, "Head", new Vector3(0f, 0.70f, 0.01f), new Vector3(0.25f, 0.27f, 0.26f), _matLight);
            AddPart(torso.transform, PrimitiveType.Sphere, "HelmetDome", new Vector3(0f, 0.74f, -0.01f), new Vector3(0.27f, 0.22f, 0.28f), _matDark);
            AddPart(torso.transform, PrimitiveType.Sphere, "Visor", new Vector3(0f, 0.70f, 0.10f), new Vector3(0.21f, 0.08f, 0.12f), _matVisor);

            // Left Arm (rounded capsule limbs + elbow joint)
            GameObject leftArm = new GameObject("LeftArm");
            leftArm.transform.SetParent(torso.transform, false);
            leftArm.transform.localPosition = new Vector3(-0.27f, 0.41f, 0f);
            AddPart(leftArm.transform, PrimitiveType.Capsule, "UpperArmL", new Vector3(0f, -0.15f, 0f), new Vector3(0.10f, 0.16f, 0.10f), _matMid);
            AddPart(leftArm.transform, PrimitiveType.Sphere, "ElbowL", new Vector3(0f, -0.29f, 0f), new Vector3(0.10f, 0.10f, 0.10f), _matDark);
            AddPart(leftArm.transform, PrimitiveType.Capsule, "ForeArmL", new Vector3(0f, -0.41f, 0.03f), new Vector3(0.085f, 0.14f, 0.085f), _matDark);
            AddPart(leftArm.transform, PrimitiveType.Sphere, "HandL", new Vector3(0f, -0.54f, 0.04f), new Vector3(0.08f, 0.08f, 0.08f), _matSkinGray);

            // Right Arm + 3D ballistic assault rifle silhouette
            GameObject rightArm = new GameObject("RightArm");
            rightArm.transform.SetParent(torso.transform, false);
            rightArm.transform.localPosition = new Vector3(0.27f, 0.41f, 0f);
            AddPart(rightArm.transform, PrimitiveType.Capsule, "UpperArmR", new Vector3(0f, -0.15f, 0f), new Vector3(0.10f, 0.16f, 0.10f), _matMid);
            AddPart(rightArm.transform, PrimitiveType.Sphere, "ElbowR", new Vector3(0f, -0.29f, 0f), new Vector3(0.10f, 0.10f, 0.10f), _matDark);
            AddPart(rightArm.transform, PrimitiveType.Capsule, "ForeArmR", new Vector3(0f, -0.41f, 0.03f), new Vector3(0.085f, 0.14f, 0.085f), _matDark);
            AddPart(rightArm.transform, PrimitiveType.Sphere, "HandR", new Vector3(0f, -0.54f, 0.04f), new Vector3(0.08f, 0.08f, 0.08f), _matSkinGray);
            AddPart(rightArm.transform, PrimitiveType.Cube, "RifleReceiver", new Vector3(0.02f, -0.50f, 0.20f), new Vector3(0.055f, 0.085f, 0.38f), _matDark);
            AddPart(rightArm.transform, PrimitiveType.Cube, "RifleStock", new Vector3(0.02f, -0.51f, -0.02f), new Vector3(0.045f, 0.075f, 0.18f), _matMid);
            AddPart(rightArm.transform, PrimitiveType.Cylinder, "RifleBarrel", new Vector3(0.02f, -0.48f, 0.48f), new Vector3(0.024f, 0.18f, 0.024f), _matLight, new Vector3(90f, 0f, 0f));
            AddPart(rightArm.transform, PrimitiveType.Cube, "RifleMag", new Vector3(0.02f, -0.59f, 0.24f), new Vector3(0.032f, 0.12f, 0.065f), _matDark, new Vector3(12f, 0f, 0f));
            AddPart(rightArm.transform, PrimitiveType.Cube, "RifleOptic", new Vector3(0.02f, -0.43f, 0.18f), new Vector3(0.038f, 0.038f, 0.11f), _matVisor);

            // Left Leg (rounded capsule limbs + knee joint)
            GameObject leftLeg = new GameObject("LeftLeg");
            leftLeg.transform.SetParent(hips.transform, false);
            leftLeg.transform.localPosition = new Vector3(-0.11f, -0.05f, 0f);
            AddPart(leftLeg.transform, PrimitiveType.Capsule, "ThighL", new Vector3(0f, -0.22f, 0f), new Vector3(0.14f, 0.22f, 0.14f), _matMid);
            AddPart(leftLeg.transform, PrimitiveType.Sphere, "KneeL", new Vector3(0f, -0.42f, 0f), new Vector3(0.12f, 0.12f, 0.12f), _matDark);
            AddPart(leftLeg.transform, PrimitiveType.Capsule, "ShinL", new Vector3(0f, -0.58f, 0f), new Vector3(0.12f, 0.20f, 0.12f), _matLight);
            AddPart(leftLeg.transform, PrimitiveType.Capsule, "BootL", new Vector3(0f, -0.78f, 0.04f), new Vector3(0.13f, 0.12f, 0.16f), _matDark, new Vector3(90f, 0f, 0f));

            // Right Leg (rounded capsule limbs + knee joint)
            GameObject rightLeg = new GameObject("RightLeg");
            rightLeg.transform.SetParent(hips.transform, false);
            rightLeg.transform.localPosition = new Vector3(0.11f, -0.05f, 0f);
            AddPart(rightLeg.transform, PrimitiveType.Capsule, "ThighR", new Vector3(0f, -0.22f, 0f), new Vector3(0.14f, 0.22f, 0.14f), _matMid);
            AddPart(rightLeg.transform, PrimitiveType.Sphere, "KneeR", new Vector3(0f, -0.42f, 0f), new Vector3(0.12f, 0.12f, 0.12f), _matDark);
            AddPart(rightLeg.transform, PrimitiveType.Capsule, "ShinR", new Vector3(0f, -0.58f, 0f), new Vector3(0.12f, 0.20f, 0.12f), _matLight);
            AddPart(rightLeg.transform, PrimitiveType.Capsule, "BootR", new Vector3(0f, -0.78f, 0.04f), new Vector3(0.13f, 0.12f, 0.16f), _matDark, new Vector3(90f, 0f, 0f));

            HumanoidAnimatorLite anim = host.GetComponent<HumanoidAnimatorLite>();
            if (anim == null) anim = host.AddComponent<HumanoidAnimatorLite>();
            anim.hipsPivot = hips.transform;
            anim.torsoPivot = torso.transform;
            anim.leftArmPivot = leftArm.transform;
            anim.rightArmPivot = rightArm.transform;
            anim.leftLegPivot = leftLeg.transform;
            anim.rightLegPivot = rightLeg.transform;
            anim.capePivot = capePivot;
            anim.selectionRing = ring;
            anim.baseHipsY = 0.92f;
            anim.SetSelectedVisual(false);

            return anim;
        }

        public static void UpdateFactionAccent(GameObject host, bool isFriendly)
        {
            if (host == null) return;
            EnsureMaterials();
            Transform rig = host.transform.Find(VisualRootName);
            if (rig == null) return;

            Transform armband = rig.Find("Hips/Torso/ArmbandL");
            if (armband != null)
            {
                Renderer r = armband.GetComponent<Renderer>();
                if (r != null) r.sharedMaterial = isFriendly ? _matFriendlyBand : _matHostileBand;
            }
        }

        private static Transform BuildSelectionRing(Transform parent)
        {
            GameObject ringObj = new GameObject("SelectionRing");
            ringObj.transform.SetParent(parent, false);
            ringObj.transform.localPosition = new Vector3(0f, 0.08f, 0f);

            LineRenderer lr = ringObj.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            const int segs = 24;
            lr.positionCount = segs;
            lr.startWidth = 0.09f;
            lr.endWidth = 0.09f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.sharedMaterial = _matSelectRing;
            lr.startColor = new Color(0.28f, 0.96f, 0.56f, 0.95f);
            lr.endColor = new Color(0.28f, 0.96f, 0.56f, 0.95f);

            const float radius = 0.85f;
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
            }

            ringObj.SetActive(false);
            return ringObj.transform;
        }

        private static void AddPart(Transform parent, PrimitiveType type, string name, Vector3 localPos, Vector3 localScale, Material mat, Vector3 euler = default)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = localScale;

            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Object.Destroy(col);
                else Object.DestroyImmediate(col);
            }

            Renderer r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
        }

        private static void EnsureMaterials()
        {
            if (_matMid != null) return;

            _matDark = MakeMat("Gray_Dark", new Color(0.20f, 0.21f, 0.22f), 0.14f, 0.12f);
            _matMid = MakeMat("Gray_Mid", new Color(0.42f, 0.43f, 0.44f), 0.08f, 0.04f);
            _matLight = MakeMat("Gray_Light", new Color(0.68f, 0.69f, 0.70f), 0.18f, 0.08f);
            _matSkinGray = MakeMat("Gray_Mannequin", new Color(0.56f, 0.56f, 0.57f), 0.10f, 0.0f);
            _matVisor = MakeMat("Gray_Visor", new Color(0.10f, 0.13f, 0.16f), 0.85f, 0.65f);
            _matFriendlyBand = MakeMat("Accent_Friendly", new Color(0.24f, 0.82f, 0.48f), 0.3f, 0.1f);
            _matHostileBand = MakeMat("Accent_Hostile", new Color(0.92f, 0.30f, 0.24f), 0.3f, 0.1f);

            Shader ringShader = Shader.Find("Sprites/Default");
            _matSelectRing = new Material(ringShader != null ? ringShader : Shader.Find("Universal Render Pipeline/Unlit"));
            _matSelectRing.name = "SelectionRing_Mat";
        }

        private static Material MakeMat(string name, Color color, float smoothness, float metallic)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) s = Shader.Find("Standard");

            Material mat = new Material(s);
            mat.name = name;
            mat.color = color;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            return mat;
        }
    }
}

