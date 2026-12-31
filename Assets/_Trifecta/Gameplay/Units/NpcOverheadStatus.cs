using UnityEngine;
using UnityEngine.UI;

namespace Trifecta.Gameplay
{
    /// <summary>
    /// Minimal world-space billboard displaying faction name, HP bar, morale bar,
    /// and distress alert badge above an NpcSquadAgent.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NpcSquadAgent))]
    public sealed class NpcOverheadStatus : MonoBehaviour
    {
        public float verticalOffset = 2.45f;
        public float maxVisibleDistance = 90f;

        private NpcSquadAgent _agent;
        private Canvas _canvas;
        private RectTransform _canvasRect;
        private Image _hpFill;
        private Image _moraleFill;
        private Text _label;
        private Text _distressIcon;

        private void Awake()
        {
            _agent = GetComponent<NpcSquadAgent>();
            BuildWorldCanvas();
        }

        private void BuildWorldCanvas()
        {
            GameObject go = new GameObject("OverheadStatusCanvas");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, verticalOffset, 0f);

            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            _canvasRect = go.GetComponent<RectTransform>();
            _canvasRect.sizeDelta = new Vector2(160f, 52f);
            _canvasRect.localScale = Vector3.one * 0.012f;

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // Name label
            GameObject labelObj = CreateUiObject("Name", _canvasRect, new Vector2(0f, 16f), new Vector2(156f, 20f));
            _label = labelObj.AddComponent<Text>();
            _label.font = font;
            _label.fontSize = 14;
            _label.fontStyle = FontStyle.Bold;
            _label.alignment = TextAnchor.MiddleCenter;
            _label.color = Color.white;
            _label.text = _agent.unitName;

            // HP bar
            CreateBar(_canvasRect, new Vector2(0f, -1f), new Vector2(140f, 8f), new Color(0.12f, 0.14f, 0.18f, 0.85f), out _hpFill);
            _hpFill.color = new Color(0.28f, 0.88f, 0.45f, 1f);

            // Morale bar
            CreateBar(_canvasRect, new Vector2(0f, -12f), new Vector2(140f, 6f), new Color(0.12f, 0.14f, 0.18f, 0.85f), out _moraleFill);
            _moraleFill.color = new Color(0.95f, 0.78f, 0.25f, 1f);

            // Distress indicator
            GameObject distressObj = CreateUiObject("Distress", _canvasRect, new Vector2(0f, 34f), new Vector2(120f, 22f));
            _distressIcon = distressObj.AddComponent<Text>();
            _distressIcon.font = font;
            _distressIcon.fontSize = 16;
            _distressIcon.fontStyle = FontStyle.Bold;
            _distressIcon.alignment = TextAnchor.MiddleCenter;
            _distressIcon.color = new Color(1f, 0.3f, 0.25f, 1f);
            _distressIcon.text = "! DISTRESS !";
            _distressIcon.gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            if (_agent == null || _canvas == null) return;

            Camera cam = Camera.main;
            if (cam == null) return;

            float dist = Vector3.Distance(cam.transform.position, transform.position);
            bool visible = dist <= maxVisibleDistance && !_agent.IsDefeated;
            _canvas.enabled = visible;
            if (!visible) return;

            _canvasRect.rotation = Quaternion.LookRotation(_canvasRect.position - cam.transform.position);

            Color teamColor = _agent.isFriendlyToPlayer
                ? new Color(0.35f, 0.9f, 0.55f, 1f)
                : new Color(1f, 0.38f, 0.32f, 1f);

            _label.text = _agent.moraleState == NpcMoraleState.Standoff
                ? $"{_agent.unitName} [STANDOFF {_agent.StandoffRemaining:0}s]"
                : _agent.IsPrisoner
                    ? $"{_agent.unitName} [PRISONER]"
                    : $"{_agent.unitName} ({_agent.currentAmmo}/{_agent.maxAmmo})";
            _label.color = _agent.IsPrisoner ? new Color(1f, 0.76f, 0.25f) : teamColor;

            float hpRatio = _agent.maxHp > 0f ? Mathf.Clamp01(_agent.currentHp / _agent.maxHp) : 0f;
            float moraleRatio = Mathf.Clamp01(_agent.morale / 100f);

            _hpFill.fillAmount = hpRatio;
            _hpFill.color = teamColor;

            _moraleFill.fillAmount = moraleRatio;
            _moraleFill.color = _agent.moraleState == NpcMoraleState.Distressed
                ? new Color(1f, 0.35f, 0.25f, 1f)
                : _agent.moraleState == NpcMoraleState.Intimidated
                    ? new Color(1f, 0.72f, 0.25f, 1f)
                    : new Color(0.35f, 0.75f, 1f, 1f);

            _distressIcon.gameObject.SetActive(_agent.distressCallActive && !_agent.isFriendlyToPlayer);
        }

        private static GameObject CreateUiObject(string name, RectTransform parent, Vector2 anchoredPos, Vector2 size)
        {
            GameObject go = new GameObject(name);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            return go;
        }

        private static void CreateBar(RectTransform parent, Vector2 pos, Vector2 size, Color bgColor, out Image fill)
        {
            GameObject bgObj = CreateUiObject("BarBG", parent, pos, size);
            Image bg = bgObj.AddComponent<Image>();
            bg.color = bgColor;

            GameObject fillObj = CreateUiObject("Fill", bg.rectTransform, Vector2.zero, size);
            fill = fillObj.AddComponent<Image>();
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = 0;
            fill.fillAmount = 1f;
        }
    }
}

