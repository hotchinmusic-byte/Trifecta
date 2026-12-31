using UnityEngine;
using Trifecta.Core.Data;
using Trifecta.World;

namespace Trifecta.Gameplay
{
    /// <summary>
    /// Home base proximity resupply zone & prisoner holding pad.
    /// Slowly restores health and ammo for friendly NPCs and the possessed settler
    /// as long as base provisions (FoodRations, MedicalSupplies, Ammo) remain in stock.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BaseResupplyZone : MonoBehaviour
    {
        public static BaseResupplyZone Instance { get; private set; }

        public float resupplyRadius = 18f;
        public float tickInterval = 1.5f;
        public int healPerTick = 10;
        public int ammoPerTick = 3;
        public Vector3 prisonLocalOffset = new Vector3(-9f, 0f, -6f);

        private float _tickTimer;
        private bool _warnedEmptyMeds;
        private bool _warnedEmptyRations;
        private bool _warnedEmptyAmmo;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            BuildBasePerimeterVisuals();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public Vector3 GetPrisonWorldPosition()
        {
            Vector3 p = transform.position + prisonLocalOffset;
            SectorHeightmapFoundation world = FindFirstObjectByType<SectorHeightmapFoundation>();
            if (world != null)
                p.y = world.SampleHeightAtWorld(p);
            return p;
        }

        private void Update()
        {
            _tickTimer -= Time.deltaTime;
            if (_tickTimer > 0f) return;
            _tickTimer = tickInterval;

            SettlementEconomyManager econ = SettlementEconomyManager.Instance;
            if (econ == null || econ.Inventory == null) return;

            var inv = econ.Inventory;
            var all = NpcSquadAgent.AllAgents;
            for (int i = 0; i < all.Count; i++)
            {
                NpcSquadAgent npc = all[i];
                if (npc == null || !npc.isFriendlyToPlayer || npc.IsDefeated || npc.IsPrisoner)
                    continue;

                if (Vector3.Distance(transform.position, npc.transform.position) > resupplyRadius)
                    continue;

                if (npc.carriedAmount > 0)
                    npc.UnloadInventoryToBase();

                // Restore health using MedicalSupplies + FoodRations
                if (npc.currentHp < npc.maxHp - 0.1f)
                {
                    bool hasMeds = inv.GetAmount(ResourceType.MedicalSupplies) > 0;
                    bool hasRations = inv.GetAmount(ResourceType.FoodRations) > 0;
                    if (hasMeds && hasRations)
                    {
                        inv.Add(ResourceType.MedicalSupplies, -1);
                        inv.Add(ResourceType.FoodRations, -1);
                        npc.currentHp = Mathf.Min(npc.maxHp, npc.currentHp + healPerTick);
                        _warnedEmptyMeds = false;
                        _warnedEmptyRations = false;
                    }
                    else
                    {
                        if (!hasMeds && !_warnedEmptyMeds)
                        {
                            _warnedEmptyMeds = true;
                            econ.Notify("Base out of Medical Supplies — healing paused.", new Color(1f, 0.45f, 0.35f));
                        }
                        if (!hasRations && !_warnedEmptyRations)
                        {
                            _warnedEmptyRations = true;
                            econ.Notify("Base out of Food Rations — recovery paused.", new Color(1f, 0.52f, 0.32f));
                        }
                    }
                }

                // Restore ammo using Ammo stockpile
                if (npc.currentAmmo < npc.maxAmmo)
                {
                    int need = Mathf.Min(ammoPerTick, npc.maxAmmo - npc.currentAmmo);
                    int have = inv.GetAmount(ResourceType.Ammo);
                    if (have > 0)
                    {
                        int give = Mathf.Min(need, have);
                        inv.Add(ResourceType.Ammo, -give);
                        npc.currentAmmo += give;
                        _warnedEmptyAmmo = false;
                    }
                    else if (!_warnedEmptyAmmo)
                    {
                        _warnedEmptyAmmo = true;
                        econ.Notify("Base out of Ammo — resupply paused.", new Color(1f, 0.45f, 0.35f));
                    }
                }
            }

            // Resupply possessed / idle player commander
            SettlerController settler = FindFirstObjectByType<SettlerController>();
            if (settler != null && Vector3.Distance(transform.position, settler.transform.position) <= resupplyRadius)
            {
                if (settler.currentHp < settler.maxHp - 0.1f &&
                    inv.GetAmount(ResourceType.MedicalSupplies) > 0 &&
                    inv.GetAmount(ResourceType.FoodRations) > 0)
                {
                    inv.Add(ResourceType.MedicalSupplies, -1);
                    inv.Add(ResourceType.FoodRations, -1);
                    settler.currentHp = Mathf.Min(settler.maxHp, settler.currentHp + healPerTick);
                }

                if (settler.currentAmmo < settler.maxAmmo && inv.GetAmount(ResourceType.Ammo) > 0)
                {
                    int give = Mathf.Min(ammoPerTick, Mathf.Min(settler.maxAmmo - settler.currentAmmo, inv.GetAmount(ResourceType.Ammo)));
                    inv.Add(ResourceType.Ammo, -give);
                    settler.currentAmmo += give;
                }
            }
        }

        private void BuildBasePerimeterVisuals()
        {
            Shader s = Shader.Find("Sprites/Default");
            Material mat = new Material(s != null ? s : Shader.Find("Universal Render Pipeline/Unlit"));

            // Resupply perimeter ring
            GameObject ringObj = new GameObject("BaseResupplyRing");
            ringObj.transform.SetParent(transform, false);
            ringObj.transform.localPosition = new Vector3(0f, 0.35f, 0f);
            LineRenderer lr = ringObj.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            const int segs = 48;
            lr.positionCount = segs;
            lr.startWidth = 0.22f;
            lr.endWidth = 0.22f;
            lr.sharedMaterial = mat;
            lr.startColor = new Color(0.28f, 0.85f, 1f, 0.65f);
            lr.endColor = new Color(0.28f, 0.85f, 1f, 0.65f);
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * resupplyRadius, 0f, Mathf.Sin(a) * resupplyRadius));
            }

            // Base Prison holding square
            GameObject prisonObj = new GameObject("BasePrisonPad");
            prisonObj.transform.SetParent(transform, false);
            prisonObj.transform.localPosition = prisonLocalOffset + Vector3.up * 0.35f;
            LineRenderer pr = prisonObj.AddComponent<LineRenderer>();
            pr.useWorldSpace = false;
            pr.loop = true;
            pr.positionCount = 4;
            pr.startWidth = 0.25f;
            pr.endWidth = 0.25f;
            pr.sharedMaterial = mat;
            pr.startColor = new Color(1f, 0.68f, 0.22f, 0.85f);
            pr.endColor = new Color(1f, 0.68f, 0.22f, 0.85f);
            pr.SetPosition(0, new Vector3(-3.2f, 0f, -3.2f));
            pr.SetPosition(1, new Vector3(3.2f, 0f, -3.2f));
            pr.SetPosition(2, new Vector3(3.2f, 0f, 3.2f));
            pr.SetPosition(3, new Vector3(-3.2f, 0f, 3.2f));
        }
    }
}

