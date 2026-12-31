using Trifecta.Core.Data;
using UnityEngine;

namespace Trifecta.Runtime.Vehicles
{
    /// <summary>
    /// Armored Core-style mech rig backed by Trifecta.Core.Data.MechLoadout.
    /// Supports hotwiring, ground stride, jump-jet hover, directional quick-boost dashes,
    /// energy recovery, and AP damage absorption.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class MechRig : MonoBehaviour
    {
        [Header("Mech Identity")]
        public string Callsign = "SCRAP-STRIDER";
        public bool IsHotwired;
        public float HotwireDurationSeconds = 1.4f;

        [Header("Movement & Quick-Boost Tuning")]
        public float BaseMoveSpeed = 12f;
        public float HoverThrust = 17f;
        public float QuickBoostSpeed = 34f;
        public float QuickBoostDuration = 0.22f;
        public float QuickBoostEnergyCost = 28f;
        public float QuickBoostCooldown = 0.55f;
        public float Gravity = 24f;

        [Header("Runtime Stats")]
        public float CurrentAp;
        public float MaxAp;
        public float CurrentEnergy;
        public float MaxEnergy = 100f;
        public float AutocannonCooldown = 0.11f;
        public float BunkerBusterCooldown = 0.85f;

        [Header("Camera Anchors")]
        public Transform CockpitAnchor;
        public Transform ThirdPersonPivot;

        public MechLoadout Loadout { get; private set; }
        public CharacterController Controller { get; private set; }
        public bool IsQuickBoosting { get { return _quickBoostTimer > 0f; } }
        public bool QuickBoostReady { get { return _quickBoostCooldownTimer <= 0f && CurrentEnergy >= QuickBoostEnergyCost; } }

        private Vector3 _quickBoostDir;
        private float _quickBoostTimer;
        private float _quickBoostCooldownTimer;
        private float _verticalVelocity;
        private Renderer[] _thrusterGlows;

        private void Awake()
        {
            Controller = GetComponent<CharacterController>();
            BuildDefaultScrapStriderLoadout();

            MaxAp = Loadout.GetTotalArmorPoints();
            CurrentAp = MaxAp;
            CurrentEnergy = MaxEnergy;

            FindThrusterRenderers();
        }

        private void BuildDefaultScrapStriderLoadout()
        {
            Loadout = new MechLoadout
            {
                MechId = "mech-scrap-01",
                Callsign = Callsign,
                BaseTier = TechTier.Tier1_BronzeSalvage,
                MaxLoadCapacityTons = 105f,
                GeneratorOutput = 1050f,
                BaseBoostThrust = 260f,
                Core = new MechPartSpec
                {
                    PartId = "core-salvage-1",
                    Name = "Riveted Excavator Core",
                    Tier = TechTier.Tier1_BronzeSalvage,
                    WeightTons = 38f,
                    EnergyDrain = 260f,
                    ArmorPoints = 1900f
                },
                Legs = new MechPartSpec
                {
                    PartId = "legs-biped-1",
                    Name = "Industrial Biped Frame",
                    Tier = TechTier.Tier1_BronzeSalvage,
                    WeightTons = 26f,
                    EnergyDrain = 180f,
                    ArmorPoints = 1300f
                },
                LeftArmWeapon = new MechPartSpec
                {
                    PartId = "arm-autocannon-1",
                    Name = "Salvaged 30mm Autocannon",
                    Tier = TechTier.Tier1_BronzeSalvage,
                    WeightTons = 14f,
                    EnergyDrain = 130f,
                    DamagePerHit = 24f,
                    DemolitionMultiplier = 1.0f,
                    DamageKind = DamageKind.Ballistic
                },
                RightArmWeapon = new MechPartSpec
                {
                    PartId = "arm-bunkerbuster-1",
                    Name = "Demolition Bunker-Buster",
                    Tier = TechTier.Tier2_Industrial,
                    WeightTons = 18f,
                    EnergyDrain = 210f,
                    DamagePerHit = 115f,
                    DemolitionMultiplier = 1.4f,
                    DamageKind = DamageKind.BunkerBuster
                }
            };
        }

        private void FindThrusterRenderers()
        {
            Transform thrusterRoot = transform.Find("Thrusters");
            if (thrusterRoot != null)
            {
                _thrusterGlows = thrusterRoot.GetComponentsInChildren<Renderer>();
            }
        }

        public void TickIdle(float dt)
        {
            // Apply gravity when unoccupied and recharge EN.
            if (!Controller.isGrounded)
            {
                _verticalVelocity -= Gravity * dt;
            }
            else
            {
                _verticalVelocity = -2f;
            }
            Controller.Move(new Vector3(0f, _verticalVelocity, 0f) * dt);
            RechargeEnergy(dt);
            SetThrusterIntensity(0.25f);
        }

        public void Drive(Vector2 moveInput, bool holdHover, bool triggerQuickBoost, float dt)
        {
            float mobility = Loadout != null ? Loadout.GetMobilityFactor() : 1f;
            Vector3 flatForward = transform.forward;
            flatForward.y = 0f;
            flatForward.Normalize();
            Vector3 flatRight = transform.right;
            flatRight.y = 0f;
            flatRight.Normalize();

            Vector3 desiredDir = (flatForward * moveInput.y + flatRight * moveInput.x);
            if (desiredDir.sqrMagnitude > 1f) desiredDir.Normalize();

            if (_quickBoostCooldownTimer > 0f) _quickBoostCooldownTimer -= dt;
            if (_quickBoostTimer > 0f) _quickBoostTimer -= dt;

            if (triggerQuickBoost && QuickBoostReady)
            {
                _quickBoostDir = desiredDir.sqrMagnitude > 0.01f ? desiredDir : flatForward;
                _quickBoostTimer = QuickBoostDuration;
                _quickBoostCooldownTimer = QuickBoostCooldown;
                CurrentEnergy = Mathf.Max(0f, CurrentEnergy - QuickBoostEnergyCost);
            }

            Vector3 horizontalVel = _quickBoostTimer > 0f
                ? _quickBoostDir * (QuickBoostSpeed * Mathf.Clamp(mobility, 0.55f, 1.3f))
                : desiredDir * (BaseMoveSpeed * mobility);

            bool hovering = holdHover && CurrentEnergy > 1f;
            if (hovering)
            {
                _verticalVelocity = Mathf.Lerp(_verticalVelocity, HoverThrust * mobility, dt * 6f);
                CurrentEnergy = Mathf.Max(0f, CurrentEnergy - (22f * dt));
            }
            else
            {
                if (Controller.isGrounded && _verticalVelocity < 0f)
                {
                    _verticalVelocity = -2f;
                }
                else
                {
                    _verticalVelocity -= Gravity * dt;
                }

                if (_quickBoostTimer <= 0f)
                {
                    RechargeEnergy(dt);
                }
            }

            Controller.Move((horizontalVel + Vector3.up * _verticalVelocity) * dt);

            float thrustGlow = _quickBoostTimer > 0f ? 2.5f : (hovering ? 1.5f : (desiredDir.sqrMagnitude > 0.1f ? 0.8f : 0.3f));
            SetThrusterIntensity(thrustGlow);
        }

        public void ApplyIncomingDamage(float damage)
        {
            CurrentAp = Mathf.Max(0f, CurrentAp - damage);
        }

        private void RechargeEnergy(float dt)
        {
            float regen = Loadout != null ? Loadout.GetEnergyRecoveryRate() : 16f;
            CurrentEnergy = Mathf.Min(MaxEnergy, CurrentEnergy + regen * dt);
        }

        private void SetThrusterIntensity(float intensity)
        {
            if (_thrusterGlows == null) return;
            Color c = new Color(0.18f, 0.78f, 1.0f) * intensity;
            for (int i = 0; i < _thrusterGlows.Length; i++)
            {
                if (_thrusterGlows[i] != null && _thrusterGlows[i].material.HasProperty("_EmissionColor"))
                {
                    _thrusterGlows[i].material.SetColor("_EmissionColor", c);
                }
            }
        }
    }
}
