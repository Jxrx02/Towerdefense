using System;
using TowerDefense;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LevelSelector
{
    /// <summary>
    /// Ein Inhalt (Waffe, Perk, Mutator) im Baum. Wird zur Laufzeit gebaut, kein Prefab nötig.
    ///
    ///   Owned       grüner Rahmen, Haken
    ///   Available   goldener Rahmen (pulsiert, wenn bezahlbar), Preis darunter
    ///   Locked      abgedunkelt, Schloss, darunter "LV n" bzw. der Grund
    ///   NEW         Abzeichen und Glow, bis der Spieler den Inhalt angesehen hat
    ///   Equipped    kleines Abzeichen (E = Waffe ausgerüstet, A = Perk/Mutator aktiv), Quelle ist das Loadout
    /// </summary>
    public sealed class ProgressionNodeView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private static readonly Color LockedBorder = new Color(0.30f, 0.24f, 0.17f, 1f);
        private static readonly Color AvailableBorder = new Color(0.62f, 0.40f, 0.18f, 1f);
        private static readonly Color PanelDark = new Color(0.14f, 0.11f, 0.09f, 1f);

        public ProgressionNode Node { get; private set; }

        private Image _selectedFrame, _border, _background, _icon, _dim, _checkBack, _newBack, _equipBack;
        private GameObject _lockObject;
        private Text _costText;
        private CanvasGroup _group;

        private UnlockState _state;
        private bool _isNew, _affordable, _selected, _hovered;
        private float _hover;   // 0..1
        private float _pop;     // 1 -> 0

        public static ProgressionNodeView Create(Transform parent, Font font, ProgressionNode node, Action<ProgressionNode> onClick)
        {
            RectTransform rect = UiBuild.MakeRect("Node_" + node.unlock.name, parent);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(ProgressionTree.NodeSize, ProgressionTree.NodeSize);
            rect.anchoredPosition = node.position;

            ProgressionNodeView view = rect.gameObject.AddComponent<ProgressionNodeView>();
            view.Node = node;
            view._group = rect.gameObject.AddComponent<CanvasGroup>();

            view._selectedFrame = UiBuild.MakeImage("Selected", rect, UiColors.Selected);
            UiBuild.Stretch(view._selectedFrame.rectTransform, -6f);
            view._selectedFrame.enabled = false;

            view._border = UiBuild.MakeImage("Border", rect, UiColors.BorderBronze, true);
            UiBuild.Stretch(view._border.rectTransform);

            view._background = UiBuild.MakeImage("Background", rect, UiColors.Category(node.kind));
            UiBuild.Stretch(view._background.rectTransform, 3f);

            view._icon = UiBuild.MakeImage("Icon", rect, Color.white);
            view._icon.preserveAspect = true;
            view._icon.sprite = node.unlock.icon;
            view._icon.enabled = node.unlock.icon != null;
            UiBuild.Stretch(view._icon.rectTransform, 9f);

            view._dim = UiBuild.MakeImage("Dim", rect, new Color(0f, 0f, 0f, 0.55f));
            UiBuild.Stretch(view._dim.rectTransform, 3f);

            view._lockObject = CreatePadlock(rect);

            // Haken unten rechts
            view._checkBack = Badge(rect, font, "Check", "✓", new Vector2(1f, 0f), new Vector2(-2f, 2f), 20f, 20f,
                UiColors.Good, UiColors.Key, 14);

            // NEW oben links
            view._newBack = Badge(rect, font, "New", "NEW", new Vector2(0f, 1f), new Vector2(8f, 2f), 36f, 16f,
                UiColors.Gold, UiColors.Key, 11);

            // Ausgerüstet / aktiv oben rechts
            view._equipBack = Badge(rect, font, "Equipped", node.kind == UnlockKind.Weapon ? "E" : "A",
                new Vector2(1f, 1f), new Vector2(-2f, -2f), 20f, 20f, UiColors.Selected, UiColors.Key, 13);

            // Preis bzw. Grund unter dem Knoten
            view._costText = UiBuild.MakeText("Cost", rect, font, 14, UiColors.Gold, TextAnchor.UpperCenter, FontStyle.Bold);
            RectTransform costRect = view._costText.rectTransform;
            costRect.anchorMin = costRect.anchorMax = new Vector2(0.5f, 0f);
            costRect.pivot = new Vector2(0.5f, 1f);
            costRect.anchoredPosition = new Vector2(0f, -5f);
            costRect.sizeDelta = new Vector2(150f, 18f);

            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = view._border;
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => onClick?.Invoke(node));

            return view;
        }

        // ── Zustand ───────────────────────────────────────────────

        public void Refresh(UnlockState state, bool isNew, bool equipped, string costLabel, bool affordable, bool dimmed)
        {
            _state = state;
            _isNew = isNew;
            _affordable = affordable;

            bool locked = state == UnlockState.Locked;

            _dim.enabled = locked;
            _lockObject.SetActive(locked);
            _icon.color = locked ? new Color(0.6f, 0.6f, 0.6f, 1f) : Color.white;
            _checkBack.gameObject.SetActive(state == UnlockState.Owned);
            _newBack.gameObject.SetActive(isNew);
            _equipBack.gameObject.SetActive(equipped && state == UnlockState.Owned);

            _costText.text = costLabel;
            _costText.color = locked ? UiColors.Dim : (affordable || state == UnlockState.Owned ? UiColors.Gold : UiColors.Bad);

            _group.alpha = dimmed ? 0.22f : 1f;
        }

        public void SetSelected(bool selected)
        {
            _selected = selected;
            _selectedFrame.enabled = selected;
        }

        /// <summary>Kurzes Aufpoppen (Kauf, neu verfügbar).</summary>
        public void Pop() => _pop = 1f;

        public void OnPointerEnter(PointerEventData eventData) => _hovered = true;
        public void OnPointerExit(PointerEventData eventData) => _hovered = false;

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;   // das Hauptmenü kann bei timeScale 0 laufen

            _hover = Mathf.MoveTowards(_hover, _hovered ? 1f : 0f, dt * 8f);
            _pop = Mathf.MoveTowards(_pop, 0f, dt * 2.8f);

            transform.localScale = Vector3.one * (1f + 0.08f * _hover + (_selected ? 0.03f : 0f) + 0.25f * Mathf.Sin(_pop * Mathf.PI));

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3.2f);
            Color border;

            switch (_state)
            {
                case UnlockState.Owned:
                    border = UiColors.Good;
                    break;

                case UnlockState.Purchasable:
                    border = _affordable ? Color.Lerp(AvailableBorder, UiColors.Gold, pulse) : AvailableBorder;
                    break;

                default:
                    border = LockedBorder;
                    break;
            }

            // Neu freigeschaltet: heller Glow, bis der Inhalt angesehen wurde
            if (_isNew)
                border = Color.Lerp(border, Color.white, 0.25f + 0.5f * pulse);

            _border.color = Color.Lerp(border, Color.white, 0.25f * _hover);
        }

        // ── Bausteine ─────────────────────────────────────────────

        private static Image Badge(Transform parent, Font font, string name, string text, Vector2 anchor,
            Vector2 offset, float width, float height, Color fill, Color textColor, int size)
        {
            Image back = UiBuild.MakeImage(name, parent, fill);
            RectTransform rect = back.rectTransform;
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = offset;
            rect.sizeDelta = new Vector2(width, height);

            Text label = UiBuild.MakeText("Label", back.transform, font, size, textColor, TextAnchor.MiddleCenter, FontStyle.Bold);
            UiBuild.Stretch(label.rectTransform);
            label.text = text;
            return back;
        }

        /// <summary>Schloss aus drei Rechtecken (die Pixelschrift hat kein Schloss-Zeichen).</summary>
        private static GameObject CreatePadlock(Transform parent)
        {
            RectTransform root = UiBuild.MakeRect("Lock", parent);
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
            root.sizeDelta = new Vector2(26f, 28f);

            Color metal = new Color(0.86f, 0.80f, 0.68f, 1f);

            Image shackle = UiBuild.MakeImage("Shackle", root, metal);
            shackle.rectTransform.anchorMin = shackle.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            shackle.rectTransform.sizeDelta = new Vector2(16f, 16f);
            shackle.rectTransform.anchoredPosition = new Vector2(0f, 7f);

            Image hole = UiBuild.MakeImage("Hole", shackle.transform, PanelDark);
            hole.rectTransform.anchorMin = hole.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            hole.rectTransform.sizeDelta = new Vector2(8f, 12f);
            hole.rectTransform.anchoredPosition = new Vector2(0f, -2f);

            Image body = UiBuild.MakeImage("Body", root, metal);
            body.rectTransform.anchorMin = body.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            body.rectTransform.sizeDelta = new Vector2(24f, 15f);
            body.rectTransform.anchoredPosition = new Vector2(0f, -6f);

            return root.gameObject;
        }
    }
}