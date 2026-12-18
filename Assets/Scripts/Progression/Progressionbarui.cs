using System.Collections;
using System.Collections.Generic;
using TowerDefense;
using TowerDefense.Research;
using UnityEngine;
using UnityEngine.UI;

namespace LevelSelector
{
    /// <summary>
    /// Progression-Panel am unteren Rand des Hauptmenüs (Klassenname und statische API wie bisher).
    ///
    ///   Kopfzeile     immer sichtbar: Heldenstufe, XP-Balken, nächste Stufe, Forschungspunkte. Klick klappt das Panel auf.
    ///   Tree          Hauptlinie mit Stufen-Hubs, darüber Waffen, darunter Perks und Mutatoren. Verschieben, Zoomen, Filter.
    ///   Detailpanel   rechts: Beschreibung, Stat-Chips, Voraussetzungen, Loadout-Status, Kauf. Auch für gesperrte Inhalte.
    ///
    /// Alle Daten kommen aus PlayerProgress (Definition, Zustände, Käufe) und dem Loadout. Das Panel baut sich zur
    /// Laufzeit selbst auf: im Editor genügt eine leere Hülle mit diesem Skript (der Builder legt sie an).
    /// </summary>
    public class ProgressionBarUI : MonoBehaviour
    {
        public const float PanelHeight = 760f;

        /// <summary>Das Panel ist ausgeklappt. MainMenuUI lässt Esc dann dem Panel (schließt nur es).</summary>
        public static bool IsExpanded { get; private set; }

        /// <summary>Frame, in dem das Panel per Esc eingeklappt wurde (verhindert, dass dasselbe Esc das Menü schließt).</summary>
        public static int LastCollapsedFrame { get; private set; } = -1;

        [SerializeField] private Font font;
        [Tooltip("So viel der Kopfzeile bleibt im eingeklappten Zustand sichtbar (Pixel)")]
        [SerializeField] private float peekHeight = 68f;
        [SerializeField] private float animationTime = 0.4f;
        [Range(0f, 1f)] [SerializeField] private float collapsedAlpha = 0.72f;
        [Range(0f, 1f)] [SerializeField] private float hoverAlpha = 0.95f;

        // Aufbau
        private RectTransform _rect;
        private CanvasGroup _panelGroup, _bodyGroup;
        private GameObject _content;
        private Button _headerButton;
        private RectTransform _chevron, _barFill;
        private Text _txtLevel, _txtNextLevel, _txtXp, _txtPoints, _txtHint, _banner;
        private ProgressionTreeView _treeView;

        // Filter
        private UnlockKind? _category;
        private readonly bool[] _statusOn = new bool[4];   // Owned, Available, Locked, New
        private readonly List<Image> _categoryImages = new List<Image>();
        private readonly List<Image> _statusImages = new List<Image>();
        private Text _newFilterLabel;

        // Detailpanel
        private Text _detailEmpty, _dKind, _dName, _dState, _dDesc, _dMult, _dReq, _dLoadout, _dCost, _buyLabel;
        private Image _dIcon;
        private GameObject _detailScroll, _detailFooter;
        private Button _buyButton;
        private StatChipBar _chips;
        private readonly List<StatId> _chipBuffer = new List<StatId>();

        // Zustand
        private ProgressionNode _selected;
        private bool _expanded, _centerPending;
        private float _t, _hover;
        private int _levelUpFrom;
        private Coroutine _flash;

        private static readonly Color[] StatusColors =
        {
            new Color(0.30f, 0.45f, 0.20f), new Color(0.55f, 0.36f, 0.15f),
            new Color(0.38f, 0.20f, 0.18f), new Color(0.60f, 0.50f, 0.15f)
        };

        // ── Aufbau ────────────────────────────────────────────────

        private void Awake()
        {
            _rect = (RectTransform)transform;
            _rect.anchorMin = new Vector2(0f, 0f);
            _rect.anchorMax = new Vector2(1f, 0f);
            _rect.pivot = new Vector2(0.5f, 0f);
            _rect.sizeDelta = new Vector2(0f, PanelHeight);

            if (font == null)
                font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            _panelGroup = gameObject.GetComponent<CanvasGroup>();
            if (_panelGroup == null) _panelGroup = gameObject.AddComponent<CanvasGroup>();

            BuildUi();
        }

        private Text Label(string name, Transform parent, int size, Color color, TextAnchor anchor,
            FontStyle style = FontStyle.Normal, bool wrap = false)
        {
            return UiBuild.MakeText(name, parent, font, size, color, anchor, style, wrap);
        }

        private void BuildUi()
        {
            RectTransform content = UiBuild.MakeRect("Content", transform);
            UiBuild.Stretch(content);
            _content = content.gameObject;

            Image background = UiBuild.MakeImage("Background", content, new Color(UiColors.Panel.r, UiColors.Panel.g, UiColors.Panel.b, 0.97f), true);
            UiBuild.Stretch(background.rectTransform);

            Image topLine = UiBuild.MakeImage("TopLine", content, UiColors.BorderBronze);
            topLine.rectTransform.anchorMin = new Vector2(0f, 1f);
            topLine.rectTransform.anchorMax = new Vector2(1f, 1f);
            topLine.rectTransform.pivot = new Vector2(0.5f, 1f);
            topLine.rectTransform.sizeDelta = new Vector2(0f, 2f);

            BuildHeader(content);
            BuildBody(content);
        }

        private void BuildHeader(Transform parent)
        {
            Image headerImage = UiBuild.MakeImage("Header", parent, new Color(0f, 0f, 0f, 0f), true);
            RectTransform header = headerImage.rectTransform;
            header.anchorMin = new Vector2(0f, 1f);
            header.anchorMax = new Vector2(1f, 1f);
            header.pivot = new Vector2(0.5f, 1f);
            header.sizeDelta = new Vector2(0f, peekHeight);
            UiBuild.Horizontal(header.gameObject, new RectOffset(40, 40, 10, 10), 18, TextAnchor.MiddleCenter);

            _headerButton = headerImage.gameObject.AddComponent<Button>();
            _headerButton.targetGraphic = headerImage;
            _headerButton.transition = UnityEngine.UI.Selectable.Transition.None;
            _headerButton.navigation = new Navigation { mode = Navigation.Mode.None };
            _headerButton.onClick.AddListener(Toggle);

            Text chevron = Label("Chevron", header, 28, UiColors.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
            chevron.text = ">";
            UiBuild.Size(chevron.gameObject, 30f, 30f);
            _chevron = chevron.rectTransform;

            _txtLevel = Label("Level", header, 26, UiColors.Gold, TextAnchor.MiddleLeft, FontStyle.Bold);
            UiBuild.Size(_txtLevel.gameObject, 150f, 34f);

            Image xpBack = UiBuild.MakeImage("XpBar", header, UiColors.BarBack);
            UiBuild.Size(xpBack.gameObject, height: 26f, flexibleWidth: 1f);
            UiBuild.Border(xpBack.gameObject, UiColors.BorderBronze);

            Image fill = UiBuild.MakeImage("Fill", xpBack.transform, UiColors.Selected);
            UiBuild.Stretch(fill.rectTransform);
            _barFill = fill.rectTransform;

            _txtXp = Label("XpText", xpBack.transform, 16, UiColors.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            UiBuild.Stretch(_txtXp.rectTransform);
            UiBuild.Border(_txtXp.gameObject, new Color(0f, 0f, 0f, 0.85f));

            _txtNextLevel = Label("NextLevel", header, 20, UiColors.Dim, TextAnchor.MiddleLeft, FontStyle.Bold);
            UiBuild.Size(_txtNextLevel.gameObject, 130f, 30f);

            _txtPoints = Label("Points", header, 20, UiColors.Gold, TextAnchor.MiddleRight, FontStyle.Bold);
            UiBuild.Size(_txtPoints.gameObject, 300f, 30f);

            _txtHint = Label("Hint", header, 16, UiColors.Dim, TextAnchor.MiddleRight);
            UiBuild.Size(_txtHint.gameObject, 260f, 30f);
        }

        private void BuildBody(Transform parent)
        {
            RectTransform body = UiBuild.MakeRect("Body", parent);
            body.anchorMin = Vector2.zero;
            body.anchorMax = Vector2.one;
            body.offsetMin = Vector2.zero;
            body.offsetMax = new Vector2(0f, -peekHeight);

            _bodyGroup = body.gameObject.AddComponent<CanvasGroup>();
            HorizontalLayoutGroup row = UiBuild.Horizontal(body.gameObject, new RectOffset(40, 40, 8, 24), 20, TextAnchor.UpperLeft);
            row.childForceExpandHeight = true;

            // Links: Filter + Tree
            RectTransform left = UiBuild.MakeRect("Left", body);
            UiBuild.Vertical(left.gameObject, new RectOffset(0, 0, 0, 0), 8);
            UiBuild.Size(left.gameObject, flexibleWidth: 1f);

            BuildFilterRow(left);

            _treeView = ProgressionTreeView.Create(left, font);

            _banner = Label("LevelUp", _treeView.transform, 42, UiColors.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
            _banner.rectTransform.anchorMin = new Vector2(0f, 1f);
            _banner.rectTransform.anchorMax = new Vector2(1f, 1f);
            _banner.rectTransform.pivot = new Vector2(0.5f, 1f);
            _banner.rectTransform.anchoredPosition = new Vector2(0f, -24f);
            _banner.rectTransform.sizeDelta = new Vector2(0f, 60f);
            UiBuild.Border(_banner.gameObject, new Color(0f, 0f, 0f, 0.9f));
            _banner.gameObject.SetActive(false);

            // Rechts: Details
            BuildDetailPanel(body);
        }

        private void BuildFilterRow(Transform parent)
        {
            RectTransform row = UiBuild.MakeRect("Filters", parent);
            UiBuild.Horizontal(row.gameObject, new RectOffset(0, 0, 0, 0), 6, TextAnchor.MiddleLeft);
            UiBuild.Size(row.gameObject, height: 36f);

            string[] categories = { Texts.Tree.All, Texts.Tree.Weapons, Texts.Tree.Perks, Texts.Tree.Mutators };
            UnlockKind?[] kinds = { null, UnlockKind.Weapon, UnlockKind.Perk, UnlockKind.Mutator };

            for (int i = 0; i < categories.Length; i++)
            {
                UnlockKind? kind = kinds[i];
                Button button = UiBuild.MakeButton(row, font, categories[i], 16, UiColors.Button,
                    () => SetCategory(kind), out Text _, 100f, 34f);
                _categoryImages.Add((Image)button.targetGraphic);
            }

            UiBuild.Size(UiBuild.MakeRect("Gap", row).gameObject, width: 14f);

            string[] statuses = { Texts.Tree.Owned, Texts.Tree.Available, Texts.Tree.Locked, Texts.Tree.New };

            for (int i = 0; i < statuses.Length; i++)
            {
                int index = i;
                Button button = UiBuild.MakeButton(row, font, statuses[i], 15, UiColors.Button,
                    () => ToggleStatus(index), out Text label, 104f, 34f);
                _statusImages.Add((Image)button.targetGraphic);
                if (i == 3) _newFilterLabel = label;
            }

            UiBuild.Size(UiBuild.MakeRect("Spacer", row).gameObject, flexibleWidth: 1f);

            UiBuild.MakeButton(row, font, "-", 20, UiColors.Button, () => _treeView.ZoomCenter(0.8f), out Text _, 38f, 34f);
            UiBuild.MakeButton(row, font, "+", 20, UiColors.Button, () => _treeView.ZoomCenter(1.25f), out Text _, 38f, 34f);
            UiBuild.MakeButton(row, font, Texts.Tree.Center, 15, UiColors.Button,
                () => _treeView.ResetView(PlayerProgress.CurrentLevel), out Text _, 110f, 34f);

            ApplyFilterVisuals();
        }

        private void BuildDetailPanel(Transform parent)
        {
            Image border = UiBuild.MakeImage("Detail", parent, UiColors.BorderBronze, true);
            UiBuild.Vertical(border.gameObject, new RectOffset(1, 1, 1, 1), 0);
            UiBuild.Size(border.gameObject, width: 440f, flexibleWidth: 0f);

            Image inner = UiBuild.MakeImage("Content", border.transform, UiColors.Panel, true);
            UiBuild.Vertical(inner.gameObject, new RectOffset(16, 16, 12, 14), 8);
            UiBuild.Size(inner.gameObject, flexibleHeight: 1f);

            _detailEmpty = Label("Empty", inner.transform, 18, UiColors.Dim, TextAnchor.UpperLeft, FontStyle.Normal, true);
            UiBuild.Size(_detailEmpty.gameObject, flexibleHeight: 1f);
            _detailEmpty.text = Texts.Progression.SelectItem;

            RectTransform scroll = UiBuild.MakeScroll("Scroll", inner.transform, out RectTransform content);
            _detailScroll = scroll.gameObject;

            // Kopf: Icon + Art / Name / Zustand
            RectTransform head = UiBuild.MakeRect("Head", content);
            UiBuild.Horizontal(head.gameObject, new RectOffset(0, 0, 0, 0), 12, TextAnchor.UpperLeft);

            Image iconBack = UiBuild.MakeImage("IconBack", head, UiColors.Key);
            UiBuild.Size(iconBack.gameObject, 72f, 72f);
            UiBuild.Border(iconBack.gameObject, UiColors.BorderBronze);
            _dIcon = UiBuild.MakeImage("Icon", iconBack.transform, Color.white);
            _dIcon.preserveAspect = true;
            UiBuild.Stretch(_dIcon.rectTransform, 8f);

            RectTransform texts = UiBuild.MakeRect("Texts", head);
            UiBuild.Vertical(texts.gameObject, new RectOffset(0, 0, 0, 0), 2);
            UiBuild.Size(texts.gameObject, flexibleWidth: 1f);
            _dKind = Label("Kind", texts, 15, UiColors.Dim, TextAnchor.MiddleLeft, FontStyle.Bold);
            _dName = Label("Name", texts, 22, UiColors.Gold, TextAnchor.MiddleLeft, FontStyle.Bold, true);
            _dState = Label("State", texts, 16, UiColors.Dim, TextAnchor.MiddleLeft, FontStyle.Bold);

            Image accent = UiBuild.MakeImage("Accent", content, UiColors.BorderBronze);
            UiBuild.Size(accent.gameObject, height: 2f);

            _dDesc = Label("Description", content, 17, UiColors.Text, TextAnchor.UpperLeft, FontStyle.Normal, true);
            _dDesc.lineSpacing = 1.4f;

            _chips = StatChipBar.Create(content, font, _dDesc.transform.GetSiblingIndex() + 1);

            _dMult = Label("Multiplier", content, 17, UiColors.Dim, TextAnchor.MiddleLeft, FontStyle.Bold);

            Image divider = UiBuild.MakeImage("Divider", content, UiColors.Divider);
            UiBuild.Size(divider.gameObject, height: 1f);

            _dReq = Label("Requirements", content, 17, UiColors.Text, TextAnchor.UpperLeft, FontStyle.Normal, true);
            _dReq.lineSpacing = 1.3f;

            _dLoadout = Label("Loadout", content, 16, UiColors.Dim, TextAnchor.MiddleLeft, FontStyle.Bold);

            // Fuß: Kosten + Kaufbutton (bleibt beim Scrollen stehen)
            RectTransform footer = UiBuild.MakeRect("Footer", inner.transform);
            UiBuild.Vertical(footer.gameObject, new RectOffset(0, 0, 0, 0), 6);
            _detailFooter = footer.gameObject;

            _dCost = Label("Cost", footer, 17, UiColors.Gold, TextAnchor.MiddleLeft, FontStyle.Bold, true);

            _buyButton = UiBuild.MakeButton(footer, font, "", 20, new Color(0.55f, 0.36f, 0.15f, 1f), OnBuyClicked,
                out _buyLabel, -1f, 48f);

            _detailScroll.SetActive(false);
            _detailFooter.SetActive(false);
        }

        // ── Lebenszyklus ──────────────────────────────────────────

        private void OnEnable()
        {
            // Das Menü öffnet immer mit eingeklapptem Panel
            _expanded = false;
            _t = 0f;
            IsExpanded = false;
            ApplyPose();

            PlayerProgress.Changed += OnProgressChanged;
            Texts.Changed += OnProgressChanged;
            if (ResearchManager.Instance != null)
                ResearchManager.Instance.Changed += OnProgressChanged;

            PlayerProgress.EnsureSeenInitialized();
            RebuildAll();
        }

        private void OnDisable()
        {
            PlayerProgress.Changed -= OnProgressChanged;
            Texts.Changed -= OnProgressChanged;
            if (ResearchManager.Instance != null)
                ResearchManager.Instance.Changed -= OnProgressChanged;

            IsExpanded = false;
        }

        private void OnProgressChanged()
        {
            if (!PlayerProgress.HasProgression) return;

            RefreshHeader();
            RefreshTree();
        }

        private void RebuildAll()
        {
            bool has = PlayerProgress.HasProgression;
            _content.SetActive(has);
            if (!has) return;

            RefreshHeader();
            _treeView.Populate(PlayerProgress.Tree, VisibleKinds(), OnNodeClicked, OnHubClicked);
            RefreshTree();
        }

        // ── Auf- und Zuklappen ────────────────────────────────────

        public void Toggle()
        {
            if (_expanded) Collapse();
            else Expand();
        }

        public void Expand()
        {
            if (_expanded) return;

            _expanded = true;
            IsExpanded = true;
            RefreshHeader();

            // Level-Up seit dem letzten Öffnen? Danach merken, damit die Animation nur einmal läuft.
            int level = PlayerProgress.CurrentLevel;
            int seen = LevelProgressManager.SeenProgressionLevel;
            _levelUpFrom = seen > 0 && level > seen ? seen : 0;
            LevelProgressManager.SeenProgressionLevel = level;

            _centerPending = true;
        }

        public void Collapse()
        {
            if (!_expanded) return;

            _expanded = false;
            IsExpanded = false;
            RefreshHeader();
        }

        private void Update()
        {
            if (_expanded && Input.GetKeyDown(KeyCode.Escape) && !StatInfoPanel.ConsumesEscape)
            {
                LastCollapsedFrame = Time.frameCount;
                Collapse();
            }

            float dt = Time.unscaledDeltaTime;

            _t = Mathf.MoveTowards(_t, _expanded ? 1f : 0f, dt / Mathf.Max(0.05f, animationTime));

            bool hovered = RectTransformUtility.RectangleContainsScreenPoint(
                (RectTransform)_headerButton.transform, Input.mousePosition, null);
            _hover = Mathf.MoveTowards(_hover, hovered ? 1f : 0f, dt / 0.15f);

            ApplyPose();

            // Erst wenn das Panel (fast) oben ist, steht das Layout: auf die aktuelle Stufe zentrieren
            if (_centerPending && _t > 0.85f && PlayerProgress.HasProgression)
            {
                _centerPending = false;
                int level = PlayerProgress.CurrentLevel;
                _treeView.ResetView(level);

                if (_levelUpFrom > 0)
                    StartCoroutine(LevelUpRoutine(_levelUpFrom + 1, level));
            }
        }

        private void ApplyPose()
        {
            if (_rect == null) _rect = (RectTransform)transform;

            float eased = Mathf.SmoothStep(0f, 1f, _t);
            float hidden = Mathf.Max(0f, _rect.rect.height - peekHeight);

            _rect.anchoredPosition = new Vector2(0f, Mathf.Lerp(-hidden, 0f, eased));

            // Eingeklappt dezent, beim Überfahren der Kopfzeile deutlicher, ausgeklappt voll sichtbar
            float collapsed = Mathf.Lerp(collapsedAlpha, hoverAlpha, _hover);
            _panelGroup.alpha = Mathf.Lerp(collapsed, 1f, eased);

            _bodyGroup.alpha = Mathf.Clamp01((eased - 0.3f) / 0.7f);
            bool interactive = _expanded && _t > 0.6f;
            _bodyGroup.interactable = interactive;
            _bodyGroup.blocksRaycasts = interactive;

            if (_chevron != null)
                _chevron.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(90f, -90f, eased));
        }

        // ── Kopfzeile ─────────────────────────────────────────────

        private void RefreshHeader()
        {
            if (!PlayerProgress.HasProgression) return;

            PlayerProgress.LevelState state = PlayerProgress.Evaluate(PlayerProgress.TotalXp);

            _txtLevel.text = Texts.Progression.Level(state.level);
            _txtXp.text = state.isMax ? Texts.Progression.MaxLevel : Texts.Progression.Xp(state.xpIntoLevel, state.xpForNext);
            _txtNextLevel.text = state.isMax ? "" : Texts.Progression.Level(state.level + 1);

            _barFill.anchorMin = Vector2.zero;
            _barFill.anchorMax = new Vector2(Mathf.Clamp01(state.Fraction), 1f);
            _barFill.offsetMin = _barFill.offsetMax = Vector2.zero;

            string points = Texts.Research.Points(PlayerProgress.PointsBalance);
            if (_txtPoints.text != points && !string.IsNullOrEmpty(_txtPoints.text))
                StartCoroutine(PopRoutine(_txtPoints.transform));
            _txtPoints.text = points;

            _txtHint.text = _expanded ? Texts.Tree.TreeHint : Texts.Progression.ExpandHint;
        }

        // ── Filter ────────────────────────────────────────────────

        private ICollection<UnlockKind> VisibleKinds()
        {
            return _category.HasValue ? new HashSet<UnlockKind> { _category.Value } : null;
        }

        private void SetCategory(UnlockKind? kind)
        {
            if (_category == kind) return;

            _category = kind;
            ApplyFilterVisuals();
            _treeView.Populate(PlayerProgress.Tree, VisibleKinds(), OnNodeClicked, OnHubClicked);
            RefreshTree();
            _treeView.ResetView(PlayerProgress.CurrentLevel);
        }

        private void ToggleStatus(int index)
        {
            _statusOn[index] = !_statusOn[index];
            ApplyFilterVisuals();
            RefreshTree();   // Statusfilter dunkeln nur ab, die Positionen bleiben
        }

        private void ApplyFilterVisuals()
        {
            UnlockKind?[] kinds = { null, UnlockKind.Weapon, UnlockKind.Perk, UnlockKind.Mutator };

            for (int i = 0; i < _categoryImages.Count; i++)
                _categoryImages[i].color = _category == kinds[i] ? UiColors.Selected : UiColors.Button;

            for (int i = 0; i < _statusImages.Count; i++)
                _statusImages[i].color = _statusOn[i] ? StatusColors[i] : UiColors.Button;
        }

        /// <summary>Kombinierbar: Kategorie bestimmt die Äste, die Statusfilter (ODER-verknüpft) dunkeln den Rest ab.</summary>
        private bool Passes(ProgressionNode node)
        {
            if (!_statusOn[0] && !_statusOn[1] && !_statusOn[2] && !_statusOn[3])
                return true;

            UnlockState state = _treeView.StateOf(node);

            return (_statusOn[0] && state == UnlockState.Owned) ||
                   (_statusOn[1] && state == UnlockState.Purchasable) ||
                   (_statusOn[2] && state == UnlockState.Locked) ||
                   (_statusOn[3] && IsNew(node, state));
        }

        private static bool IsNew(ProgressionNode node, UnlockState state)
        {
            return state != UnlockState.Locked && !LevelProgressManager.IsUnlockSeen(PlayerProgress.KeyOf(node.Content));
        }

        private void RefreshTree()
        {
            _treeView.Refresh(Passes);

            int newCount = 0;
            foreach (ProgressionNode node in PlayerProgress.Tree.nodes)
                if (node.visible && IsNew(node, _treeView.StateOf(node))) newCount++;

            _newFilterLabel.text = newCount > 0 ? Texts.Tree.NewWithCount(newCount) : Texts.Tree.New;

            if (_selected != null)
            {
                _treeView.SelectNode(_selected);
                ShowDetails(_selected, false);
            }
        }

        // ── Auswahl und Details ───────────────────────────────────

        private void OnHubClicked(int level)
        {
            _treeView.FocusLevel(level);
            _treeView.PulseHub(level);
        }

        private void OnNodeClicked(ProgressionNode node)
        {
            bool wasNew = IsNew(node, PlayerProgress.GetState(node.Content));

            _selected = node;
            _treeView.SelectNode(node);

            if (wasNew)
            {
                PlayerProgress.MarkSeen(node.Content);   // NEW verschwindet, sobald der Inhalt angesehen wurde
                RefreshTree();                           // aktualisiert auch die Details
            }
            else
            {
                ShowDetails(node, false);
            }

            _treeView.PulseNode(node);
        }

        private void ShowDetails(ProgressionNode node, bool showNewTag)
        {
            ProgressionUnlock unlock = node.unlock;
            UnityEngine.Object content = node.Content;
            UnlockState state = PlayerProgress.GetState(content);

            _detailEmpty.gameObject.SetActive(false);
            _detailScroll.SetActive(true);
            _detailFooter.SetActive(true);

            _dIcon.sprite = unlock.icon;
            _dIcon.enabled = unlock.icon != null;

            _dKind.text = Texts.Progression.Kind(unlock.kind).ToUpperInvariant();
            _dKind.color = Color.Lerp(UiColors.Category(unlock.kind), Color.white, 0.55f);
            _dName.text = unlock.name;

            switch (state)
            {
                case UnlockState.Owned:
                    _dState.text = Texts.Tree.StateOwned;
                    _dState.color = UiColors.Good;
                    break;
                case UnlockState.Purchasable:
                    _dState.text = Texts.Tree.StateAvailable;
                    _dState.color = UiColors.Gold;
                    break;
                default:
                    _dState.text = Texts.Tree.StateLocked;
                    _dState.color = UiColors.Bad;
                    break;
            }

            // Waffen-Beschreibungen haben eigene PASSIVE/ACTIVE-Absätze
            _dDesc.text = StatMarkup.Format(unlock.description, unlock.kind != UnlockKind.Weapon);

            _chipBuffer.Clear();
            StatMarkup.FindStats(_dDesc.text, _chipBuffer);
            _chips.Show(_chipBuffer, StatSubject.Hero);

            bool hasMultiplier = unlock.kind != UnlockKind.Weapon;
            _dMult.gameObject.SetActive(hasMultiplier);
            if (hasMultiplier)
            {
                _dMult.text = Texts.Progression.ScoreMultiplier(unlock.scoreMultiplier);
                _dMult.color = unlock.scoreMultiplier > 1.0001f ? UiColors.Good
                    : unlock.scoreMultiplier < 0.9999f ? UiColors.Bad : UiColors.Dim;
            }

            // Voraussetzungen: erfüllt grün, offen rot
            var sb = new System.Text.StringBuilder();
            sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(UiColors.Dim)).Append(">")
              .Append(Texts.Tree.Requirements.ToUpperInvariant()).Append("</color>\n");

            List<PlayerProgress.Requirement> requirements = PlayerProgress.GetRequirements(content);

            if (requirements.Count == 0)
                sb.Append(Texts.Tree.NoRequirements);

            foreach (PlayerProgress.Requirement requirement in requirements)
            {
                Color color = requirement.met ? UiColors.Good : UiColors.Bad;
                sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(color)).Append(">")
                  .Append(requirement.met ? "[X] " : "[  ] ").Append(requirement.text).Append("</color>\n");
            }

            _dReq.text = sb.ToString().TrimEnd();

            // Loadout (Quelle: LevelLoadoutManager)
            bool owned = state == UnlockState.Owned;
            _dLoadout.gameObject.SetActive(owned);
            if (owned)
            {
                bool equipped = PlayerProgress.IsEquipped(content);
                bool weapon = unlock.kind == UnlockKind.Weapon;

                _dLoadout.text = equipped ? (weapon ? Texts.Tree.Equipped : Texts.Tree.Active)
                                          : (weapon ? Texts.Tree.NotEquipped : Texts.Tree.NotActive);
                _dLoadout.color = equipped ? UiColors.Gold : UiColors.Dim;
            }

            if (showNewTag)
                _dState.text += "   NEW";

            ShowPurchase(content, state);
        }

        private void ShowPurchase(UnityEngine.Object content, UnlockState state)
        {
            int cost = PlayerProgress.GetCost(content);
            int balance = PlayerProgress.PointsBalance;

            _dCost.gameObject.SetActive(state != UnlockState.Owned);

            if (state != UnlockState.Owned)
            {
                bool affordable = balance >= cost;
                string have = "<color=#" + ColorUtility.ToHtmlStringRGB(affordable ? UiColors.Good : UiColors.Bad) + ">" +
                              Texts.Tree.Balance(balance) + "</color>";

                _dCost.text = Texts.Tree.Cost(cost) + "     " + have;
            }

            switch (state)
            {
                case UnlockState.Owned:
                    _buyLabel.text = Texts.Progression.OwnedButton;
                    _buyButton.interactable = false;
                    break;

                case UnlockState.Purchasable:
                    _buyLabel.text = Texts.Tree.BuyButton(cost);
                    _buyButton.interactable = balance >= cost;
                    break;

                default:
                    _buyLabel.text = Texts.Common.Locked;
                    _buyButton.interactable = false;
                    break;
            }
        }

        // ── Kauf ──────────────────────────────────────────────────

        private void OnBuyClicked()
        {
            if (_selected == null) return;

            ProgressionNode node = _selected;
            PlayerProgressionTreeSnapshot before = PlayerProgressionTreeSnapshot.Take(PlayerProgress.Tree);

            PurchaseResult result = PlayerProgress.TryPurchase(node.Content);

            if (result != PurchaseResult.Success)
            {
                Flash(Texts.Progression.PurchaseFailed);
                return;
            }

            // Changed hat Tree, Kopfzeile und Details schon aktualisiert. Jetzt das Feedback.
            _treeView.PlayPurchaseFx(node);

            foreach (ProgressionNode other in PlayerProgress.Tree.nodes)
                if (before.WasLocked(other) && PlayerProgress.GetState(other.Content) != UnlockState.Locked)
                    _treeView.PulseNode(other);   // neu verfügbar geworden

            Flash(Texts.Tree.Purchased);
        }

        /// <summary>Kurze Rückmeldung auf dem Kaufbutton, danach wieder der normale Text.</summary>
        private void Flash(string text)
        {
            if (_flash != null) StopCoroutine(_flash);
            _flash = StartCoroutine(FlashRoutine(text));
        }

        private IEnumerator FlashRoutine(string text)
        {
            _buyLabel.text = text;
            yield return new WaitForSecondsRealtime(0.9f);

            if (_selected != null) ShowDetails(_selected, false);
            _flash = null;
        }

        // ── Animationen ───────────────────────────────────────────

        private IEnumerator PopRoutine(Transform target)
        {
            for (float t = 0f; t < 0.35f; t += Time.unscaledDeltaTime)
            {
                target.localScale = Vector3.one * (1f + 0.25f * Mathf.Sin(t / 0.35f * Mathf.PI));
                yield return null;
            }

            target.localScale = Vector3.one;
        }

        private IEnumerator LevelUpRoutine(int firstLevel, int lastLevel)
        {
            yield return new WaitForSecondsRealtime(0.6f);   // Kamerafahrt zur aktuellen Stufe abwarten

            for (int level = firstLevel; level <= lastLevel; level++)
            {
                _treeView.PulseHub(level);
                _treeView.BurstAtHub(level, 30);

                _banner.text = Texts.Tree.LevelUp(level);
                _banner.gameObject.SetActive(true);

                for (float t = 0f; t < 1.4f; t += Time.unscaledDeltaTime)
                {
                    float intro = Mathf.Clamp01(t / 0.25f);
                    float outro = Mathf.Clamp01((1.4f - t) / 0.4f);

                    _banner.transform.localScale = Vector3.one * Mathf.Lerp(0.7f, 1f, intro);
                    Color color = _banner.color;
                    color.a = Mathf.Min(intro, outro);
                    _banner.color = color;
                    yield return null;
                }

                _banner.gameObject.SetActive(false);
            }
        }

        // ── Hilfsstruktur ─────────────────────────────────────────

        /// <summary>Welche Inhalte waren vor einem Kauf gesperrt? Daraus ergibt sich, was neu verfügbar wird.</summary>
        private readonly struct PlayerProgressionTreeSnapshot
        {
            private readonly HashSet<ProgressionNode> _locked;

            private PlayerProgressionTreeSnapshot(HashSet<ProgressionNode> locked) => _locked = locked;

            public static PlayerProgressionTreeSnapshot Take(ProgressionTree tree)
            {
                var locked = new HashSet<ProgressionNode>();

                foreach (ProgressionNode node in tree.nodes)
                    if (PlayerProgress.GetState(node.Content) == UnlockState.Locked)
                        locked.Add(node);

                return new PlayerProgressionTreeSnapshot(locked);
            }

            public bool WasLocked(ProgressionNode node) => _locked.Contains(node);
        }
    }
}