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

        public float baseHipsY = 0.92f;
        public bool isGathering;
        public bool isAiming;
        public bool isHandsUp;
        public bool isIntimidating;

        private Vector3 _lastPos;
        private float _walkPhase;
        private float _idlePhase;

        private void Awake()
        {
            _lastPos = transform.position;
            _idlePhase = Random.Range(0f, Mathf.PI * 2f);
        }

        private void LateUpdate()
        {
            Vector3 delta = transform.position - _lastPos;
            delta.y = 0f;
            float dt = Mathf.Max(0.0001f, Time.deltaTime);
            float speed = delta.magnitude / dt;
            _lastPos = transform.position;

            float moveFactor = Mathf.Clamp01(speed / 5.5f);
            _idlePhase += dt * 2.1f;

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
                    torsoPivot.localRotation = Quaternion.Euler(6f * moveFactor, Mathf.Sin(_walkPhase) * 3.5f * moveFactor, 0f);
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

            // Hips / Pelvis pivot
            GameObject hips = new GameObject("Hips");
            hips.transform.SetParent(rigRoot.transform, false);
            hips.transform.localPosition = new Vector3(0f, 0.92f, 0f);
            AddPart(hips.transform, PrimitiveType.Cube, "Pelvis", new Vector3(0f, 0f, 0f), new Vector3(0.36f, 0.16f, 0.22f), _matDark);

            // Torso pivot
            GameObject torso = new GameObject("Torso");
            torso.transform.SetParent(hips.transform, false);
            torso.transform.localPosition = new Vector3(0f, 0.08f, 0f);

            // Lower abdomen & upper armored chest vest
            AddPart(torso.transform, PrimitiveType.Cube, "Waist", new Vector3(0f, 0.14f, 0f), new Vector3(0.32f, 0.24f, 0.20f), _matMid);
            AddPart(torso.transform, PrimitiveType.Cube, "ChestArmor", new Vector3(0f, 0.36f, 0.01f), new Vector3(0.42f, 0.30f, 0.26f), _matLight);
            AddPart(torso.transform, PrimitiveType.Cube, "Backpack", new Vector3(0f, 0.31f, -0.18f), new Vector3(0.28f, 0.36f, 0.14f), _matDark);
            AddPart(torso.transform, PrimitiveType.Cube, "ShoulderL", new Vector3(-0.27f, 0.44f, 0f), new Vector3(0.16f, 0.14f, 0.22f), _matLight);
            AddPart(torso.transform, PrimitiveType.Cube, "ShoulderR", new Vector3(0.27f, 0.44f, 0f), new Vector3(0.16f, 0.14f, 0.22f), _matLight);

            // Subtle faction / commander chevron strip on shoulders & backpack
            Material bandMat = isFriendly ? _matFriendlyBand : _matHostileBand;
            AddPart(torso.transform, PrimitiveType.Cube, "ArmbandL", new Vector3(-0.30f, 0.42f, 0f), new Vector3(0.13f, 0.06f, 0.18f), bandMat);
            if (isPlayerCommander)
                AddPart(torso.transform, PrimitiveType.Cube, "CommanderFin", new Vector3(0f, 0.56f, -0.20f), new Vector3(0.06f, 0.20f, 0.12f), bandMat);

            // Neck & Head + Helmet + Visor
            AddPart(torso.transform, PrimitiveType.Cylinder, "Neck", new Vector3(0f, 0.54f, 0f), new Vector3(0.12f, 0.06f, 0.12f), _matDark);
            AddPart(torso.transform, PrimitiveType.Sphere, "Head", new Vector3(0f, 0.70f, 0.01f), new Vector3(0.24f, 0.27f, 0.24f), _matSkinGray);
            AddPart(torso.transform, PrimitiveType.Cube, "HelmetCap", new Vector3(0f, 0.77f, -0.01f), new Vector3(0.27f, 0.14f, 0.28f), _matLight);
            AddPart(torso.transform, PrimitiveType.Cube, "Visor", new Vector3(0f, 0.71f, 0.12f), new Vector3(0.20f, 0.06f, 0.05f), _matVisor);

            // Left Arm
            GameObject leftArm = new GameObject("LeftArm");
            leftArm.transform.SetParent(torso.transform, false);
            leftArm.transform.localPosition = new Vector3(-0.29f, 0.41f, 0f);
            AddPart(leftArm.transform, PrimitiveType.Cube, "UpperArmL", new Vector3(0f, -0.16f, 0f), new Vector3(0.11f, 0.30f, 0.12f), _matMid);
            AddPart(leftArm.transform, PrimitiveType.Cube, "ForeArmL", new Vector3(0f, -0.40f, 0.02f), new Vector3(0.09f, 0.24f, 0.10f), _matDark);
            AddPart(leftArm.transform, PrimitiveType.Cube, "HandL", new Vector3(0f, -0.54f, 0.02f), new Vector3(0.08f, 0.09f, 0.08f), _matSkinGray);

            // Right Arm + minimalist carbine/salvage tool silhouette
            GameObject rightArm = new GameObject("RightArm");
            rightArm.transform.SetParent(torso.transform, false);
            rightArm.transform.localPosition = new Vector3(0.29f, 0.41f, 0f);
            AddPart(rightArm.transform, PrimitiveType.Cube, "UpperArmR", new Vector3(0f, -0.16f, 0f), new Vector3(0.11f, 0.30f, 0.12f), _matMid);
            AddPart(rightArm.transform, PrimitiveType.Cube, "ForeArmR", new Vector3(0f, -0.40f, 0.02f), new Vector3(0.09f, 0.24f, 0.10f), _matDark);
            AddPart(rightArm.transform, PrimitiveType.Cube, "HandR", new Vector3(0f, -0.54f, 0.02f), new Vector3(0.08f, 0.09f, 0.08f), _matSkinGray);
            AddPart(rightArm.transform, PrimitiveType.Cube, "ToolCarbine", new Vector3(0.02f, -0.50f, 0.22f), new Vector3(0.06f, 0.09f, 0.52f), _matDark);

            // Left Leg
            GameObject leftLeg = new GameObject("LeftLeg");
            leftLeg.transform.SetParent(hips.transform, false);
            leftLeg.transform.localPosition = new Vector3(-0.11f, -0.05f, 0f);
            AddPart(leftLeg.transform, PrimitiveType.Cube, "ThighL", new Vector3(0f, -0.22f, 0f), new Vector3(0.14f, 0.42f, 0.15f), _matMid);
            AddPart(leftLeg.transform, PrimitiveType.Cube, "ShinL", new Vector3(0f, -0.56f, 0f), new Vector3(0.12f, 0.34f, 0.13f), _matLight);
            AddPart(leftLeg.transform, PrimitiveType.Cube, "BootL", new Vector3(0f, -0.78f, 0.04f), new Vector3(0.13f, 0.12f, 0.24f), _matDark);

            // Right Leg
            GameObject rightLeg = new GameObject("RightLeg");
            rightLeg.transform.SetParent(hips.transform, false);
            rightLeg.transform.localPosition = new Vector3(0.11f, -0.05f, 0f);
            AddPart(rightLeg.transform, PrimitiveType.Cube, "ThighR", new Vector3(0f, -0.22f, 0f), new Vector3(0.14f, 0.42f, 0.15f), _matMid);
            AddPart(rightLeg.transform, PrimitiveType.Cube, "ShinR", new Vector3(0f, -0.56f, 0f), new Vector3(0.12f, 0.34f, 0.13f), _matLight);
            AddPart(rightLeg.transform, PrimitiveType.Cube, "BootR", new Vector3(0f, -0.78f, 0.04f), new Vector3(0.13f, 0.12f, 0.24f), _matDark);

            HumanoidAnimatorLite anim = host.GetComponent<HumanoidAnimatorLite>();
            if (anim == null) anim = host.AddComponent<HumanoidAnimatorLite>();
            anim.hipsPivot = hips.transform;
            anim.torsoPivot = torso.transform;
            anim.leftArmPivot = leftArm.transform;
            anim.rightArmPivot = rightArm.transform;
            anim.leftLegPivot = leftLeg.transform;
            anim.rightLegPivot = rightLeg.transform;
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

        private static void AddPart(Transform parent, PrimitiveType type, string name, Vector3 localPos, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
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

