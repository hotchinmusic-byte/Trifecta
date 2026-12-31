using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Trifecta.Core.Data;
using Trifecta.Core.Economy;

namespace Trifecta.Gameplay
{
    /// <summary>
    /// Zero-asset runtime uGUI tactical HUD for Trifecta_Clean.
    /// Surfaces mode state, resource balances, build picker & ghost validity,
    /// squad/morale/distress alerts, persistence buttons, and weapon mode.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TrifectaHud : MonoBehaviour
    {
        private struct ToastEntry
        {
            public string Message;
            public Color Color;
            public float ExpireTime;
        }

        private TrifectaCommandRig _rig;
        private SettlementEconomyManager _economy;
        private SettlementPersistenceManager _persistence;
        private Font _font;

        private Canvas _canvas;
        private Text _modeText;
        private Text _resourceText;
        private Text _tierText;
        private Text _buildTitleText;
        private Text _buildCostText;
        private Text _buildStatusText;
        private GameObject _buildPanel;
        private GameObject _actionsPanel;
        private GameObject _crosshair;
        private Text _squadText;
        private Text _controlsText;
        private Text _selectedStructureText;
        private Text _toastText;
        private GameObject _distressBanner;
        private Text _distressBannerText;
        private GameObject _selectionPanel;
        private Text _selectionSummaryText;
        private RectTransform _marqueeBox;
        private GameObject _contextMenuObj;
        private RectTransform _contextMenuRect;
        private Text _contextMenuTitle;
        private readonly List<Button> _contextButtons = new List<Button>();

        private readonly List<ToastEntry> _toasts = new List<ToastEntry>();
        private const int MaxToasts = 5;
        private const float ToastDuration = 6.5f;

        private static readonly Color PanelBg = new Color(0.06f, 0.08f, 0.11f, 0.82f);
        private static readonly Color PanelAccent = new Color(0.18f, 0.62f, 0.88f, 0.9f);
        private static readonly Color ButtonBg = new Color(0.13f, 0.17f, 0.23f, 0.92f);
        private static readonly Color TextPrimary = new Color(0.93f, 0.95f, 0.98f, 1f);
        private static readonly Color TextMuted = new Color(0.72f, 0.78f, 0.86f, 1f);

        private void Awake()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            FindReferences();
            BuildHudCanvas();
            SubscribeEvents();
        }

        private void OnDestroy()
        {
            UnsubscribeEvents();
        }

        private void FindReferences()
        {
            if (_rig == null) _rig = FindAnyObjectByType<TrifectaCommandRig>();
            if (_economy == null) _economy = FindAnyObjectByType<SettlementEconomyManager>();
            if (_persistence == null) _persistence = FindAnyObjectByType<SettlementPersistenceManager>();
        }

        private void SubscribeEvents()
        {
            NpcSquadAgent.OnAnyAgentAlert += HandleAgentAlert;
            PlayerSquadCommander.OnCommandFeedback += PushToast;
            TrifectaCommandRig.OnRigNotification += PushToast;
            if (_economy != null) _economy.OnEconomyNotification += PushToast;
            if (_persistence != null) _persistence.OnPersistenceNotification += PushToast;
            if (RtsUnitSelector.Instance != null)
            {
                RtsUnitSelector.Instance.OnOrderFeedback += PushToast;
                RtsUnitSelector.Instance.OnContextMenuChanged += RebuildContextMenu;
            }
            if (SessionIncursionManager.Instance != null) SessionIncursionManager.Instance.OnIncursionAlert += PushToast;
        }

        private void UnsubscribeEvents()
        {
            NpcSquadAgent.OnAnyAgentAlert -= HandleAgentAlert;
            PlayerSquadCommander.OnCommandFeedback -= PushToast;
            TrifectaCommandRig.OnRigNotification -= PushToast;
            if (_economy != null) _economy.OnEconomyNotification -= PushToast;
            if (_persistence != null) _persistence.OnPersistenceNotification -= PushToast;
            if (RtsUnitSelector.Instance != null)
            {
                RtsUnitSelector.Instance.OnOrderFeedback -= PushToast;
                RtsUnitSelector.Instance.OnContextMenuChanged -= RebuildContextMenu;
            }
            if (SessionIncursionManager.Instance != null) SessionIncursionManager.Instance.OnIncursionAlert -= PushToast;
        }

        private void RebuildContextMenu()
        {
            if (_contextMenuObj == null || _contextMenuRect == null) return;
            RtsUnitSelector sel = RtsUnitSelector.Instance;
            if (sel == null || !sel.IsContextMenuOpen || sel.ContextOptions.Count == 0)
            {
                _contextMenuObj.SetActive(false);
                return;
            }

            for (int i = 0; i < _contextButtons.Count; i++)
            {
                if (_contextButtons[i] != null)
                    Destroy(_contextButtons[i].gameObject);
            }
            _contextButtons.Clear();

            int count = sel.ContextOptions.Count;
            float width = 204f;
            float height = 34f + count * 34f + 8f;
            _contextMenuRect.sizeDelta = new Vector2(width, height);

            float scale = _canvas.scaleFactor > 0f ? _canvas.scaleFactor : 1f;
            float px = sel.ContextMenuScreenPos.x / scale;
            float py = sel.ContextMenuScreenPos.y / scale;
            float refW = Screen.width / scale;
            float refH = Screen.height / scale;
            px = Mathf.Clamp(px, 8f, Mathf.Max(8f, refW - width - 8f));
            py = Mathf.Clamp(py, height + 8f, Mathf.Max(height + 8f, refH - 8f));
            _contextMenuRect.anchoredPosition = new Vector2(px, py);

            _contextMenuTitle.text = sel.ContextMenuTitle;

            for (int i = 0; i < count; i++)
            {
                int capturedIdx = i;
                RtsContextOption opt = sel.ContextOptions[i];
                GameObject btnObj = new GameObject("CtxBtn_" + opt.Label);
                RectTransform rt = btnObj.AddComponent<RectTransform>();
                rt.SetParent(_contextMenuRect, false);
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(0.5f, 1f);
                rt.anchoredPosition = new Vector2(0f, -32f - i * 34f);
                rt.sizeDelta = new Vector2(-12f, 29f);

                Image img = btnObj.AddComponent<Image>();
                img.color = ButtonBg;

                Button btn = btnObj.AddComponent<Button>();
                btn.targetGraphic = img;
                btn.onClick.AddListener(() => { if (RtsUnitSelector.Instance != null) RtsUnitSelector.Instance.ExecuteContextOption(capturedIdx); });

                // Color strip on left edge of button
                CreatePanel("Strip", rt,
                    new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                    Vector2.zero, new Vector2(4f, 0f), opt.Accent);

                Text txt = CreateText("Label", rt, 13, FontStyle.Bold, TextAnchor.MiddleLeft,
                    Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(10f, 0f), new Vector2(-16f, 0f), TextPrimary);
                txt.text = opt.Label;

                _contextButtons.Add(btn);
            }

            _contextMenuObj.SetActive(true);
        }

        private void HandleAgentAlert(NpcSquadAgent agent, string msg, Color color)
        {
            PushToast(msg, color);
        }

        public void PushToast(string message, Color color)
        {
            if (string.IsNullOrEmpty(message)) return;
            _toasts.Add(new ToastEntry
            {
                Message = message,
                Color = color,
                ExpireTime = Time.unscaledTime + ToastDuration
            });
            while (_toasts.Count > MaxToasts)
                _toasts.RemoveAt(0);
        }

        private void Update()
        {
            if (_rig == null || _economy == null || _persistence == null)
                FindReferences();

            RefreshTopBar();
            RefreshBuildPanel();
            RefreshSelectionPanelAndMarquee();
            RefreshSquadAndAlerts();
            RefreshSelectedAndControls();
            RefreshToasts();
        }

        private void RefreshSelectionPanelAndMarquee()
        {
            RtsUnitSelector selector = RtsUnitSelector.Instance;
            bool rts = _rig == null || _rig.IsInRtsMode;

            if (_marqueeBox != null)
            {
                bool showMarquee = rts && selector != null && selector.IsBoxSelecting;
                _marqueeBox.gameObject.SetActive(showMarquee);
                if (showMarquee)
                {
                    Rect r = RtsUnitSelector.GetScreenRect(selector.BoxStartScreen, selector.BoxEndScreen);
                    float scale = _canvas.scaleFactor > 0f ? _canvas.scaleFactor : 1f;
                    _marqueeBox.anchoredPosition = new Vector2(r.x / scale, r.y / scale);
                    _marqueeBox.sizeDelta = new Vector2(r.width / scale, r.height / scale);
                }
            }

            if (_selectionPanel != null)
            {
                bool showSel = rts && (_rig == null || !_rig.buildModeEnabled) && selector != null && selector.TotalSelectedCount > 0;
                _selectionPanel.SetActive(showSel);
                if (showSel && _selectionSummaryText != null)
                    _selectionSummaryText.text = selector.GetSelectionSummary();
            }
        }

        private void RefreshTopBar()
        {
            bool rts = _rig == null || _rig.IsInRtsMode;
            string camLabel = rts
                ? "RTS COMMAND"
                : (_rig != null && _rig.activeSettler != null
                    ? $"POSSESSED · {_rig.activeSettler.viewMode.ToString().ToUpperInvariant()}"
                    : "POSSESSED");

            if (CombatProjectileSystem.Instance != null && !rts)
                camLabel += $"  |  {CombatProjectileSystem.Instance.activeDamageKind}";

            _modeText.text = camLabel;
            _modeText.color = rts ? new Color(0.45f, 0.85f, 1f) : new Color(0.45f, 0.95f, 0.6f);

            if (_crosshair != null)
                _crosshair.SetActive(!rts);
            if (_actionsPanel != null)
                _actionsPanel.SetActive(rts);

            if (_economy != null && _economy.Inventory != null)
            {
                var inv = _economy.Inventory;
                _resourceText.text =
                    $"SCRAP {inv.GetAmount(ResourceType.ScrapMetal)}  " +
                    $"MIN {inv.GetAmount(ResourceType.Minerals)}  " +
                    $"WATER {inv.GetAmount(ResourceType.WaterReserves)}  " +
                    $"FUEL {inv.GetAmount(ResourceType.Fuel)}  " +
                    $"FOOD {inv.GetAmount(ResourceType.Food)}  " +
                    $"ELEC {inv.GetAmount(ResourceType.Electronics)}  " +
                    $"PARTS {inv.GetAmount(ResourceType.MechanicalParts)}  " +
                    $"| RATION {inv.GetAmount(ResourceType.FoodRations)}  " +
                    $"MED {inv.GetAmount(ResourceType.MedicalSupplies)}  " +
                    $"AMMO {inv.GetAmount(ResourceType.Ammo)}  " +
                    $"CR {inv.GetAmount(ResourceType.Credits)}";

                string timer = SessionIncursionManager.Instance != null
                    ? SessionIncursionManager.Instance.FormatTimer()
                    : $"{_economy.settlementTier}";
                _tierText.text = $"{timer}  ·  {_economy.settlementTier}";
                _tierText.color = (SessionIncursionManager.Instance != null && SessionIncursionManager.Instance.incursionActive)
                    ? new Color(1f, 0.35f, 0.28f)
                    : TextMuted;
            }
        }

        private void RefreshBuildPanel()
        {
            bool showBuild = _rig != null && _rig.IsInRtsMode && _rig.buildModeEnabled;
            _buildPanel.SetActive(showBuild);
            if (!showBuild) return;

            _buildTitleText.text = $"BUILD: {_rig.structureCategory}  (T{(int)_rig.structureTier})  YAW {_rig.placementYaw:0}°";

            if (_economy != null)
            {
                ResourceCost cost = _economy.GetBuildCost(_rig.structureCategory, _rig.structureTier);
                bool canAfford = _economy.CanAffordBuild(_rig.structureCategory, _rig.structureTier, out _);
                _buildCostText.text = $"Cost: {cost.FormatShort()}";
                _buildCostText.color = canAfford ? new Color(0.5f, 0.95f, 0.65f) : new Color(1f, 0.45f, 0.35f);
            }

            bool valid = _rig.BuildGhostIsValid;
            string status = _rig.BuildStatusMessage;
            _buildStatusText.text = string.IsNullOrEmpty(status) ? "Hover terrain to place" : status;
            _buildStatusText.color = valid ? new Color(0.42f, 0.95f, 0.58f) : new Color(1f, 0.42f, 0.35f);
        }

        private void RefreshSquadAndAlerts()
        {
            var all = NpcSquadAgent.AllAgents;
            int friendlies = 0;
            int hostiles = 0;
            int distressed = 0;
            string distressName = string.Empty;

            for (int i = 0; i < all.Count; i++)
            {
                NpcSquadAgent a = all[i];
                if (a == null || a.IsDefeated) continue;
                if (a.isFriendlyToPlayer)
                {
                    friendlies++;
                }
                else
                {
                    hostiles++;
                    if (a.distressCallActive)
                    {
                        distressed++;
                        distressName = a.unitName;
                    }
                }
            }

            int structCount = _rig != null && _rig.spawner != null ? _rig.spawner.SpawnedStructures.Count : 0;
            _squadText.text = $"SQUAD: {friendlies} Friendly  |  {hostiles} Hostile  |  {structCount} Structures";

            bool showCeasefire = NpcSquadAgent.GlobalCeasefireActive;
            bool showDistress = distressed > 0 || showCeasefire;
            _distressBanner.SetActive(showDistress);
            if (showCeasefire)
                _distressBannerText.text = "CEASEFIRE / ARMED STANDOFF IN PROGRESS";
            else if (distressed > 0)
                _distressBannerText.text = $"! DISTRESS CALL: {distressName} ({distressed} active)";
        }

        private void RefreshSelectedAndControls()
        {
            bool rts = _rig == null || _rig.IsInRtsMode;
            if (rts && _rig != null && _rig.SelectedStructure != null)
            {
                StructureRecord r = _rig.SelectedStructure.Record;
                _selectedStructureText.text =
                    $"SELECTED: {r.StructureId} [{r.Category} T{(int)r.Tier}]\n" +
                    $"HP {r.CurrentHp:0}/{r.MaxHp:0} · {r.DamageState} · {(r.IsDerelict ? "DERELICT" : r.Faction.ToString())}   [R] Repair";
                _selectedStructureText.gameObject.SetActive(true);
            }
            else
            {
                _selectedStructureText.gameObject.SetActive(false);
            }

            _controlsText.text = rts
                ? "Tab Possess · C Circle · M Mine Gnd · N Trench · H Base · P Prison · U Release · RMB Order · B Build · Q/E/RMB-Drag Orbit"
                : "Tab RTS · V 1P/3P · LMB Fire/Splash · X Ammo · M Mine Gnd · N Trench · E Gather · F Standoff · P Prison · U Release";
        }

        private void RefreshToasts()
        {
            float now = Time.unscaledTime;
            for (int i = _toasts.Count - 1; i >= 0; i--)
            {
                if (now >= _toasts[i].ExpireTime)
                    _toasts.RemoveAt(i);
            }

            if (_toasts.Count == 0)
            {
                _toastText.text = string.Empty;
                return;
            }

            var lines = new string[_toasts.Count];
            for (int i = 0; i < _toasts.Count; i++)
            {
                string hex = ColorUtility.ToHtmlStringRGB(_toasts[i].Color);
                lines[i] = $"<color=#{hex}>• {_toasts[i].Message}</color>";
            }
            _toastText.text = string.Join("\n", lines);
        }

        private void BuildHudCanvas()
        {
            GameObject canvasObj = new GameObject("Trifecta_HUD_Canvas");
            canvasObj.transform.SetParent(transform, false);

            _canvas = canvasObj.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 10;

            CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasObj.AddComponent<GraphicRaycaster>();
            RectTransform root = _canvas.GetComponent<RectTransform>();

            // Top bar
            RectTransform topBar = CreatePanel("TopBar", root,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, 0f), new Vector2(0f, 48f), PanelBg);

            CreatePanel("TopAccent", topBar,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                Vector2.zero, new Vector2(0f, 2f), PanelAccent);

            _modeText = CreateText("ModeText", topBar, 17, FontStyle.Bold, TextAnchor.MiddleLeft,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(18f, 0f), new Vector2(360f, 40f), TextPrimary);

            _resourceText = CreateText("ResourceText", topBar, 15, FontStyle.Bold, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f),
                new Vector2(20f, 0f), new Vector2(980f, 40f), TextPrimary);

            _tierText = CreateText("TierText", topBar, 14, FontStyle.Normal, TextAnchor.MiddleRight,
                new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f),
                new Vector2(-18f, 0f), new Vector2(320f, 40f), TextMuted);

            // Distress Banner
            RectTransform distressRt = CreatePanel("DistressBanner", root,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -58f), new Vector2(460f, 34f), new Color(0.62f, 0.12f, 0.12f, 0.92f));
            _distressBanner = distressRt.gameObject;
            _distressBannerText = CreateText("DistressText", distressRt, 15, FontStyle.Bold, TextAnchor.MiddleCenter,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Color.white);
            _distressBanner.SetActive(false);

            // Top-right action buttons (RTS mode)
            RectTransform actionsRt = CreatePanel("ActionsPanel", root,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-14f, -60f), new Vector2(598f, 42f), PanelBg);
            _actionsPanel = actionsRt.gameObject;

            CreateButton(actionsRt, "Build (B)", new Vector2(49f, 0f), new Vector2(86f, 30f), () => { if (_rig != null) _rig.ToggleBuildMode(); });
            CreateButton(actionsRt, "Circle (C)", new Vector2(141f, 0f), new Vector2(86f, 30f), () => { if (RtsUnitSelector.Instance != null) RtsUnitSelector.Instance.SetOrderMode(RtsOrderMode.CircleSelect); });
            CreateButton(actionsRt, "Mine Area", new Vector2(233f, 0f), new Vector2(86f, 30f), () => { if (RtsUnitSelector.Instance != null) RtsUnitSelector.Instance.SetOrderMode(RtsOrderMode.MineArea); });
            CreateButton(actionsRt, "Atk Area", new Vector2(323f, 0f), new Vector2(82f, 30f), () => { if (RtsUnitSelector.Instance != null) RtsUnitSelector.Instance.SetOrderMode(RtsOrderMode.AttackArea); });
            CreateButton(actionsRt, "Save (F5)", new Vector2(411f, 0f), new Vector2(82f, 30f), () => { if (_persistence != null) _persistence.SaveSettlement(out _); });
            CreateButton(actionsRt, "Extract", new Vector2(502f, 0f), new Vector2(84f, 30f), () => { if (SessionIncursionManager.Instance != null) SessionIncursionManager.Instance.ExtractAndAdvanceSession(); });

            // Toast feed (below actions)
            _toastText = CreateText("ToastFeed", root, 14, FontStyle.Normal, TextAnchor.UpperRight,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-18f, -112f), new Vector2(560f, 130f), TextPrimary);
            _toastText.supportRichText = true;

            // Build Panel (Bottom-Left)
            RectTransform buildRt = CreatePanel("BuildPanel", root,
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(14f, 52f), new Vector2(480f, 148f), PanelBg);
            _buildPanel = buildRt.gameObject;

            _buildTitleText = CreateText("BuildTitle", buildRt, 16, FontStyle.Bold, TextAnchor.MiddleLeft,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(14f, -10f), new Vector2(-28f, 26f), TextPrimary);

            _buildCostText = CreateText("BuildCost", buildRt, 14, FontStyle.Bold, TextAnchor.MiddleLeft,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(14f, -38f), new Vector2(-28f, 22f), new Color(0.5f, 0.95f, 0.65f));

            _buildStatusText = CreateText("BuildStatus", buildRt, 13, FontStyle.Normal, TextAnchor.MiddleLeft,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(14f, -62f), new Vector2(-28f, 20f), TextMuted);

            StructureCategory[] row1 =
            {
                StructureCategory.Shelter,
                StructureCategory.DefenseWall,
                StructureCategory.CoverBarrier,
                StructureCategory.Factory
            };
            StructureCategory[] row2 =
            {
                StructureCategory.ResearchLab,
                StructureCategory.SupplyDepot,
                StructureCategory.BunkerTunnelSeal,
                StructureCategory.OrbitalUplink
            };

            for (int i = 0; i < row1.Length; i++)
            {
                StructureCategory cat = row1[i];
                CreateButton(buildRt, ShortCategory(cat), new Vector2(62f + i * 116f, -32f), new Vector2(108f, 26f), () => { if (_rig != null) _rig.SetBuildCategory(cat); }, TextAnchor.MiddleCenter, isBottomLeft: true);
            }
            for (int i = 0; i < row2.Length; i++)
            {
                StructureCategory cat = row2[i];
                CreateButton(buildRt, ShortCategory(cat), new Vector2(62f + i * 116f, -2f), new Vector2(108f, 26f), () => { if (_rig != null) _rig.SetBuildCategory(cat); }, TextAnchor.MiddleCenter, isBottomLeft: true);
            }
            _buildPanel.SetActive(false);

            // Selected structure card
            _selectedStructureText = CreateText("SelectedStructure", root, 14, FontStyle.Normal, TextAnchor.LowerLeft,
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(18f, 208f), new Vector2(480f, 44f), new Color(0.95f, 0.88f, 0.62f));
            _selectedStructureText.gameObject.SetActive(false);

            // Bottom bar (Squad + Controls)
            RectTransform bottomBar = CreatePanel("BottomBar", root,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                Vector2.zero, new Vector2(0f, 38f), PanelBg);

            _squadText = CreateText("SquadText", bottomBar, 14, FontStyle.Bold, TextAnchor.MiddleLeft,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(18f, 0f), new Vector2(440f, 32f), new Color(0.48f, 0.9f, 0.72f));

            _controlsText = CreateText("ControlsText", bottomBar, 13, FontStyle.Normal, TextAnchor.MiddleRight,
                new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f),
                new Vector2(-18f, 0f), new Vector2(1180f, 32f), TextMuted);

            // Center Crosshair (Possession Mode)
            RectTransform ch = CreatePanel("Crosshair", root,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(6f, 6f), new Color(1f, 1f, 1f, 0.88f));
            _crosshair = ch.gameObject;
            _crosshair.SetActive(false);

            // Selected Units Command Panel (Bottom-Left when units selected & not building)
            RectTransform selRt = CreatePanel("SelectionPanel", root,
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(14f, 52f), new Vector2(780f, 84f), PanelBg);
            _selectionPanel = selRt.gameObject;

            _selectionSummaryText = CreateText("SelectionSummary", selRt, 14, FontStyle.Bold, TextAnchor.MiddleLeft,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(14f, -8f), new Vector2(-28f, 24f), new Color(0.52f, 0.96f, 0.68f));

            CreateButton(selRt, "Follow", new Vector2(45f, -24f), new Vector2(76f, 28f), () => { if (RtsUnitSelector.Instance != null) RtsUnitSelector.Instance.IssueSimpleOrder(NpcOrderType.FollowPlayer); }, isBottomLeft: true);
            CreateButton(selRt, "Hold", new Vector2(124f, -24f), new Vector2(68f, 28f), () => { if (RtsUnitSelector.Instance != null) RtsUnitSelector.Instance.IssueSimpleOrder(NpcOrderType.HoldPosition); }, isBottomLeft: true);
            CreateButton(selRt, "Mine Gnd", new Vector2(204f, -24f), new Vector2(82f, 28f), () => { if (RtsUnitSelector.Instance != null) RtsUnitSelector.Instance.OrderMineGroundHere(); }, isBottomLeft: true);
            CreateButton(selRt, "Trench", new Vector2(288f, -24f), new Vector2(76f, 28f), () => { if (RtsUnitSelector.Instance != null) RtsUnitSelector.Instance.OrderDigTrenchHere(); }, isBottomLeft: true);
            CreateButton(selRt, "Base (H)", new Vector2(372f, -24f), new Vector2(80f, 28f), () => { if (RtsUnitSelector.Instance != null) RtsUnitSelector.Instance.OrderReturnToBase(); }, isBottomLeft: true);
            CreateButton(selRt, "Prison (P)", new Vector2(462f, -24f), new Vector2(88f, 28f), () => { if (RtsUnitSelector.Instance != null) RtsUnitSelector.Instance.OrderSendPrisonersToBase(); }, isBottomLeft: true);
            CreateButton(selRt, "Release (U)", new Vector2(560f, -24f), new Vector2(96f, 28f), () => { if (RtsUnitSelector.Instance != null) RtsUnitSelector.Instance.ReleaseSelectedPrisoners(); }, isBottomLeft: true);
            CreateButton(selRt, "All", new Vector2(648f, -24f), new Vector2(64f, 28f), () => { if (RtsUnitSelector.Instance != null) RtsUnitSelector.Instance.SelectAllFriendly(); }, isBottomLeft: true);
            _selectionPanel.SetActive(false);

            // Screen-space Marquee Selection Box
            RectTransform marqueeRt = CreatePanel("MarqueeBox", root,
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                Vector2.zero, Vector2.zero, new Color(0.28f, 0.92f, 0.56f, 0.16f));
            Outline marqueeOutline = marqueeRt.gameObject.AddComponent<Outline>();
            marqueeOutline.effectColor = new Color(0.32f, 0.98f, 0.60f, 0.95f);
            marqueeOutline.effectDistance = new Vector2(2f, -2f);
            marqueeRt.GetComponent<Image>().raycastTarget = false;
            _marqueeBox = marqueeRt;
            _marqueeBox.gameObject.SetActive(false);

            // Right-Click RTS Context Order Popup (unit-to-unit / structure orders)
            RectTransform ctxRt = CreatePanel("ContextOrderMenu", root,
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 1f),
                new Vector2(100f, 200f), new Vector2(204f, 120f), new Color(0.05f, 0.07f, 0.10f, 0.95f));
            Outline ctxOut = ctxRt.gameObject.AddComponent<Outline>();
            ctxOut.effectColor = PanelAccent;
            ctxOut.effectDistance = new Vector2(1.5f, -1.5f);
            _contextMenuRect = ctxRt;
            _contextMenuObj = ctxRt.gameObject;
            _contextMenuTitle = CreateText("CtxTitle", ctxRt, 12, FontStyle.Bold, TextAnchor.MiddleLeft,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(10f, -6f), new Vector2(-16f, 22f), new Color(0.52f, 0.88f, 1f));
            _contextMenuObj.SetActive(false);
        }

        private static string ShortCategory(StructureCategory cat)
        {
            switch (cat)
            {
                case StructureCategory.DefenseWall: return "Wall";
                case StructureCategory.CoverBarrier: return "Cover";
                case StructureCategory.ResearchLab: return "Lab";
                case StructureCategory.SupplyDepot: return "Depot";
                case StructureCategory.BunkerTunnelSeal: return "Bunker Seal";
                case StructureCategory.OrbitalUplink: return "Orbital";
                default: return cat.ToString();
            }
        }

        private RectTransform CreatePanel(
            string name,
            RectTransform parent,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pivot,
            Vector2 anchoredPos,
            Vector2 sizeDelta,
            Color color)
        {
            GameObject go = new GameObject(name);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;

            Image img = go.AddComponent<Image>();
            img.color = color;
            return rt;
        }

        private Text CreateText(
            string name,
            RectTransform parent,
            int fontSize,
            FontStyle style,
            TextAnchor align,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pivot,
            Vector2 anchoredPos,
            Vector2 sizeDelta,
            Color color)
        {
            GameObject go = new GameObject(name);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;

            Text t = go.AddComponent<Text>();
            t.font = _font;
            t.fontSize = fontSize;
            t.fontStyle = style;
            t.alignment = align;
            t.color = color;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        private void CreateButton(
            RectTransform parent,
            string label,
            Vector2 pos,
            Vector2 size,
            UnityEngine.Events.UnityAction onClick,
            TextAnchor align = TextAnchor.MiddleCenter,
            bool isBottomLeft = false)
        {
            GameObject go = new GameObject("Btn_" + label);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            if (isBottomLeft)
            {
                rt.anchorMin = new Vector2(0f, 0f);
                rt.anchorMax = new Vector2(0f, 0f);
                rt.pivot = new Vector2(0.5f, 0f);
                rt.anchoredPosition = new Vector2(pos.x, pos.y + 42f);
            }
            else
            {
                rt.anchorMin = new Vector2(0f, 0.5f);
                rt.anchorMax = new Vector2(0f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = pos;
            }
            rt.sizeDelta = size;

            Image img = go.AddComponent<Image>();
            img.color = ButtonBg;

            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(onClick);

            Text txt = CreateText("Label", rt, 13, FontStyle.Bold, align,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, TextPrimary);
            txt.text = label;
        }
    }
}

