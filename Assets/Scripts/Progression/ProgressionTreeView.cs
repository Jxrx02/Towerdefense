using System;
using System.Collections;
using System.Collections.Generic;
using TowerDefense;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LevelSelector
{
    /// <summary>Ziehen mit der Maus und Mausrad für den Baum. Drag-Ereignisse von Knoten laufen zu dieser Fläche hoch.</summary>
    public sealed class ProgressionPanSurface : MonoBehaviour, IBeginDragHandler, IDragHandler, IScrollHandler
    {
        public ProgressionTreeView view;

        private Canvas _canvas;

        private float CanvasScale
        {
            get
            {
                if (_canvas == null)
                {
                    Canvas canvas = GetComponentInParent<Canvas>();
                    _canvas = canvas != null ? canvas.rootCanvas : null;
                }

                return _canvas != null ? Mathf.Max(0.01f, _canvas.scaleFactor) : 1f;
            }
        }

        public void OnBeginDrag(PointerEventData eventData) { }   // nötig, damit Unity die Drag-Ereignisse hierher leitet

        public void OnDrag(PointerEventData eventData)
        {
            view.PanBy(eventData.delta / CanvasScale);
        }

        public void OnScroll(PointerEventData eventData)
        {
            float scroll = eventData.scrollDelta.y;

            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                view.PanBy(new Vector2(scroll * 70f, 0f));
            else
                view.ZoomAt(Mathf.Pow(1.12f, scroll), eventData.position);
        }
    }

    /// <summary>
    /// Der Baum selbst: Hauptlinie mit Stufen-Hubs, Äste mit Inhalten, Verbindungen, Verschieben und Zoomen.
    /// Er kennt keine Detailansicht und keine Filterbuttons, nur ein Prädikat, das Knoten abdunkelt.
    /// Struktur und Positionen kommen aus ProgressionTree, Zustände aus PlayerProgress.
    /// </summary>
    public sealed class ProgressionTreeView : MonoBehaviour
    {
        public const float MinZoom = 0.35f;
        public const float MaxZoom = 2f;

        private static readonly Color LineInactive = new Color(0.30f, 0.24f, 0.17f, 1f);
        private static readonly Color LineReached = new Color(0.62f, 0.46f, 0.27f, 1f);

        private enum EdgeKind { Trunk, Requirement }

        private sealed class Edge
        {
            public EdgeKind kind;
            public ProgressionNode from, to;
            public readonly List<Image> segments = new List<Image>();
            public int level;
            public bool sweeping;
        }

        private sealed class SpineSegment
        {
            public int lowerLevel;
            public RectTransform fill;
        }

        private sealed class Hub
        {
            public ProgressionNode node;
            public RectTransform rect;
            public Image border, background;
            public Text number;
            public bool current;
            public float pop;
        }

        private Font _font;
        private RectTransform _viewport, _content, _edgeLayer, _nodeLayer;
        private Text _empty;

        private ProgressionTree _tree;
        private Action<ProgressionNode> _onNode;
        private Action<int> _onHub;
        private Func<ProgressionNode, bool> _passes = n => true;

        private readonly Dictionary<ProgressionNode, ProgressionNodeView> _views = new Dictionary<ProgressionNode, ProgressionNodeView>();
        private readonly Dictionary<ProgressionNode, UnlockState> _states = new Dictionary<ProgressionNode, UnlockState>();
        private readonly List<Edge> _edges = new List<Edge>();
        private readonly List<SpineSegment> _spine = new List<SpineSegment>();
        private readonly List<Hub> _hubs = new List<Hub>();

        private float _zoom = 1f;
        private Coroutine _move;

        public float Zoom => _zoom;

        public UnlockState StateOf(ProgressionNode node)
        {
            return _states.TryGetValue(node, out UnlockState state) ? state : PlayerProgress.GetState(node.Content);
        }

        // ── Aufbau ────────────────────────────────────────────────

        public static ProgressionTreeView Create(Transform parent, Font font)
        {
            Image back = UiBuild.MakeImage("Tree", parent, new Color(0f, 0f, 0f, 0.20f), true);
            UiBuild.Border(back.gameObject, UiColors.BorderBronze);
            UiBuild.Size(back.gameObject, flexibleHeight: 1f, height: -1f).minHeight = 220f;
            back.gameObject.AddComponent<RectMask2D>();

            ProgressionTreeView view = back.gameObject.AddComponent<ProgressionTreeView>();
            view._font = font;
            view._viewport = (RectTransform)back.transform;

            ProgressionPanSurface surface = back.gameObject.AddComponent<ProgressionPanSurface>();
            surface.view = view;

            view._content = UiBuild.MakeRect("Content", back.transform);
            view._content.anchorMin = view._content.anchorMax = new Vector2(0f, 1f);
            view._content.pivot = new Vector2(0f, 1f);

            view._edgeLayer = Layer("Edges", view._content);
            view._nodeLayer = Layer("Nodes", view._content);

            view._empty = UiBuild.MakeText("Empty", back.transform, font, 18, UiColors.Dim, TextAnchor.MiddleCenter);
            UiBuild.Stretch(view._empty.rectTransform);
            view._empty.text = Texts.Tree.NoMatches;
            view._empty.gameObject.SetActive(false);

            return view;
        }

        private static RectTransform Layer(string name, Transform parent)
        {
            RectTransform layer = UiBuild.MakeRect(name, parent);
            layer.anchorMin = layer.anchorMax = new Vector2(0f, 1f);
            layer.pivot = new Vector2(0f, 1f);
            layer.sizeDelta = Vector2.zero;
            return layer;
        }

        /// <summary>Baut Linien, Hubs und Knoten neu auf (nur nötig, wenn sich die sichtbaren Arten ändern).</summary>
        public void Populate(ProgressionTree tree, ICollection<UnlockKind> visibleKinds,
            Action<ProgressionNode> onNode, Action<int> onHub)
        {
            _tree = tree;
            _onNode = onNode;
            _onHub = onHub;

            ClearLayer(_edgeLayer);
            ClearLayer(_nodeLayer);
            _views.Clear();
            _states.Clear();
            _edges.Clear();
            _spine.Clear();
            _hubs.Clear();

            tree.Layout(visibleKinds);
            _content.sizeDelta = tree.Size;

            BuildSpine();
            BuildTrunks();
            BuildRequirementEdges();
            BuildHubs();

            bool any = false;

            foreach (ProgressionNode node in tree.nodes)
            {
                if (!node.visible) continue;

                any = true;
                _views[node] = ProgressionNodeView.Create(_nodeLayer, _font, node, _onNode);
            }

            _empty.gameObject.SetActive(!any);
            _content.anchoredPosition = Clamp(_content.anchoredPosition, _zoom);
        }

        private static void ClearLayer(Transform layer)
        {
            for (int i = layer.childCount - 1; i >= 0; i--)
            {
                Transform child = layer.GetChild(i);
                child.SetParent(null);
                Destroy(child.gameObject);
            }
        }

        // ── Hauptlinie ────────────────────────────────────────────

        private void BuildSpine()
        {
            const float thickness = 7f;
            if (_tree.hubs.Count == 0) return;

            // Anlauf links (immer erreicht) und Auslauf rechts
            Vector2 first = _tree.hubs[0].position;
            Vector2 last = _tree.hubs[_tree.hubs.Count - 1].position;
            Segment(first + new Vector2(-ProgressionTree.ColumnWidth * 0.6f, 0f), first, thickness, LineReached);
            Segment(last, last + new Vector2(ProgressionTree.ColumnWidth * 0.6f, 0f), thickness, LineInactive);

            for (int i = 0; i + 1 < _tree.hubs.Count; i++)
            {
                Image back = Segment(_tree.hubs[i].position, _tree.hubs[i + 1].position, thickness, LineInactive);

                Image fill = UiBuild.MakeImage("Fill", back.transform, UiColors.Gold);
                fill.rectTransform.anchorMin = Vector2.zero;
                fill.rectTransform.anchorMax = new Vector2(0f, 1f);
                fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;

                _spine.Add(new SpineSegment { lowerLevel = i + 1, fill = fill.rectTransform });
            }
        }

        // ── Äste und Voraussetzungen ──────────────────────────────

        /// <summary>Senkrechte Verbindung Hub -> Inhalt -> Inhalt (Stufe, ab der die Inhalte verfügbar sind).</summary>
        private void BuildTrunks()
        {
            var stacks = new Dictionary<(int, BranchSide), List<ProgressionNode>>();

            foreach (ProgressionNode node in _tree.nodes)
            {
                if (!node.visible) continue;

                var key = (node.column, node.side);
                if (!stacks.TryGetValue(key, out List<ProgressionNode> list))
                    stacks[key] = list = new List<ProgressionNode>();

                list.Add(node);
            }

            foreach (var pair in stacks)
            {
                List<ProgressionNode> list = pair.Value;
                list.Sort((a, b) => a.row.CompareTo(b.row));

                int hubIndex = Mathf.Clamp(pair.Key.Item1 - 1, 0, _tree.hubs.Count - 1);
                ProgressionNode previous = _tree.hubs[hubIndex];

                foreach (ProgressionNode node in list)
                {
                    var edge = new Edge { kind = EdgeKind.Trunk, from = previous, to = node, level = -1 };
                    edge.segments.Add(Segment(previous.position, node.position, 4f, LineInactive));
                    _edges.Add(edge);
                    previous = node;
                }
            }
        }

        /// <summary>Eigene Linien für "benötigt vorher": Knick von der Voraussetzung zum Inhalt.</summary>
        private void BuildRequirementEdges()
        {
            float half = ProgressionTree.NodeSize * 0.5f;

            foreach (ProgressionNode node in _tree.nodes)
            {
                if (!node.visible) continue;

                foreach (ProgressionNode requirement in node.requires)
                {
                    if (!requirement.visible) continue;

                    // Direkter Vorgänger im selben Ast: die Stammlinie zeigt das schon
                    if (requirement.column == node.column && requirement.side == node.side && requirement.row == node.row - 1)
                        continue;

                    var edge = new Edge { kind = EdgeKind.Requirement, from = requirement, to = node, level = -1 };
                    Vector2 a = requirement.position, b = node.position;

                    if (node.column > requirement.column)
                    {
                        Vector2 start = a + new Vector2(half, 0f);
                        Vector2 end = b - new Vector2(half, 0f);
                        float midX = end.x - 20f;

                        edge.segments.Add(Segment(start, new Vector2(midX, start.y), 3f, LineInactive));
                        if (Mathf.Abs(start.y - end.y) > 1f)
                            edge.segments.Add(Segment(new Vector2(midX, start.y), new Vector2(midX, end.y), 3f, LineInactive));
                        edge.segments.Add(Segment(new Vector2(midX, end.y), end, 3f, LineInactive));
                    }
                    else
                    {
                        // Gleiche Spalte, anderer Ast oder weiter entfernt: Umweg rechts am Stamm vorbei
                        float x = a.x + half + 18f;

                        edge.segments.Add(Segment(a + new Vector2(half, 0f), new Vector2(x, a.y), 3f, LineInactive));
                        edge.segments.Add(Segment(new Vector2(x, a.y), new Vector2(x, b.y), 3f, LineInactive));
                        edge.segments.Add(Segment(new Vector2(x, b.y), b + new Vector2(half, 0f), 3f, LineInactive));
                    }

                    _edges.Add(edge);
                }
            }
        }

        private Image Segment(Vector2 a, Vector2 b, float thickness, Color color)
        {
            Image image = UiBuild.MakeImage("Line", _edgeLayer, color);
            RectTransform rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = (a + b) * 0.5f;
            rect.sizeDelta = new Vector2(Mathf.Max(Mathf.Abs(b.x - a.x), thickness), Mathf.Max(Mathf.Abs(b.y - a.y), thickness));
            return image;
        }

        private void BuildHubs()
        {
            foreach (ProgressionNode node in _tree.hubs)
            {
                int level = node.column;

                RectTransform rect = UiBuild.MakeRect("Hub_" + level, _nodeLayer);
                rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(ProgressionTree.HubSize, ProgressionTree.HubSize);
                rect.anchoredPosition = node.position;

                Image border = UiBuild.MakeImage("Border", rect, LineInactive, true);
                UiBuild.Stretch(border.rectTransform);

                Image background = UiBuild.MakeImage("Background", rect, UiColors.BarBack);
                UiBuild.Stretch(background.rectTransform, 3f);

                Text number = UiBuild.MakeText("Level", rect, _font, 24, UiColors.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
                UiBuild.Stretch(number.rectTransform);
                number.text = level.ToString();

                // XP, die für diese Stufe nötig sind
                if (level > 1 && level <= PlayerProgress.Definition.levels.Count)
                {
                    Text xp = UiBuild.MakeText("Xp", rect, _font, 13, UiColors.Dim, TextAnchor.UpperCenter);
                    xp.rectTransform.anchorMin = xp.rectTransform.anchorMax = new Vector2(0.5f, 0f);
                    xp.rectTransform.pivot = new Vector2(0.5f, 1f);
                    xp.rectTransform.anchoredPosition = new Vector2(0f, -4f);
                    xp.rectTransform.sizeDelta = new Vector2(120f, 16f);
                    xp.text = PlayerProgress.Definition.levels[level - 1].xpRequired + " XP";
                }

                Button button = rect.gameObject.AddComponent<Button>();
                button.targetGraphic = border;
                button.transition = Selectable.Transition.None;
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                int captured = level;
                button.onClick.AddListener(() => _onHub?.Invoke(captured));

                _hubs.Add(new Hub { node = node, rect = rect, border = border, background = background, number = number });
            }
        }

        // ── Zustand ───────────────────────────────────────────────

        /// <summary>Liest alle Zustände aus PlayerProgress und färbt Knoten, Hubs und Linien neu ein.</summary>
        public void Refresh(Func<ProgressionNode, bool> passes)
        {
            if (passes != null) _passes = passes;
            if (_tree == null) return;

            PlayerProgress.LevelState level = PlayerProgress.Evaluate(PlayerProgress.TotalXp);
            int points = PlayerProgress.PointsBalance;

            foreach (var pair in _views)
            {
                ProgressionNode node = pair.Key;
                UnityEngine.Object content = node.Content;

                UnlockState state = PlayerProgress.GetState(content);
                _states[node] = state;

                int cost = PlayerProgress.GetCost(content);
                string label = state == UnlockState.Owned ? ""
                    : state == UnlockState.Purchasable ? Texts.Tree.Cost(cost)
                    : PlayerProgress.GetBadge(content);

                bool isNew = state != UnlockState.Locked && !LevelProgressManager.IsUnlockSeen(PlayerProgress.KeyOf(content));

                pair.Value.Refresh(state, isNew, PlayerProgress.IsEquipped(content), label, points >= cost, !_passes(node));
            }

            foreach (Hub hub in _hubs)
            {
                int l = hub.node.column;
                bool reached = l <= level.level;
                hub.current = l == level.level;

                hub.border.color = reached ? new Color(0.82f, 0.62f, 0.30f) : LineInactive;
                hub.background.color = hub.current ? UiColors.Selected : (reached ? new Color(0.35f, 0.25f, 0.12f) : UiColors.BarBack);
                hub.number.color = reached ? UiColors.Text : new Color(0.55f, 0.50f, 0.42f);
            }

            foreach (SpineSegment segment in _spine)
            {
                float fill = level.isMax || level.level > segment.lowerLevel ? 1f
                    : level.level == segment.lowerLevel ? level.Fraction : 0f;

                segment.fill.anchorMax = new Vector2(Mathf.Clamp01(fill), 1f);
            }

            foreach (Edge edge in _edges)
                ApplyEdgeColor(edge, level.level);
        }

        private int EdgeLevel(Edge edge, int heroLevel)
        {
            UnlockState to = StateOf(edge.to);

            if (edge.kind == EdgeKind.Trunk)
                return to == UnlockState.Owned ? 2 : (edge.to.column <= heroLevel ? 1 : 0);

            return StateOf(edge.from) == UnlockState.Owned ? (to == UnlockState.Owned ? 2 : 1) : 0;
        }

        private Color EdgeColor(Edge edge, int level)
        {
            if (level <= 0) return LineInactive;
            if (level == 1) return LineReached;
            return edge.kind == EdgeKind.Trunk ? UiColors.Gold : UiColors.Good;
        }

        private void ApplyEdgeColor(Edge edge, int heroLevel)
        {
            if (edge.sweeping) return;

            edge.level = EdgeLevel(edge, heroLevel);

            Color color = EdgeColor(edge, edge.level);
            if (!_passes(edge.to)) color.a = 0.25f;   // vom Filter abgedunkelt

            foreach (Image segment in edge.segments)
                segment.color = color;
        }

        // ── Auswahl und Effekte ───────────────────────────────────

        public void SelectNode(ProgressionNode node)
        {
            foreach (var pair in _views)
                pair.Value.SetSelected(pair.Key == node);
        }

        public void PulseNode(ProgressionNode node)
        {
            if (_views.TryGetValue(node, out ProgressionNodeView view))
                view.Pop();
        }

        public void PulseHub(int level)
        {
            if (level >= 1 && level <= _hubs.Count)
                _hubs[level - 1].pop = 1f;
        }

        public void BurstAtHub(int level, int count)
        {
            if (level >= 1 && level <= _hubs.Count)
                UiParticle.Burst(_nodeLayer, _hubs[level - 1].node.position, UiColors.Gold, count, 260f);
        }

        /// <summary>Kauf: Knoten poppt, Funken, Verbindungen leuchten nacheinander auf.</summary>
        public void PlayPurchaseFx(ProgressionNode node)
        {
            PulseNode(node);

            Color color = node.kind == UnlockKind.Weapon ? UiColors.Gold : Color.Lerp(UiColors.Gold, Color.white, 0.4f);
            UiParticle.Burst(_nodeLayer, node.position, color, node.kind == UnlockKind.Weapon ? 34 : 20, 240f);

            foreach (Edge edge in _edges)
                if (edge.from == node || edge.to == node)
                    StartCoroutine(Sweep(edge));
        }

        private IEnumerator Sweep(Edge edge)
        {
            if (edge.sweeping) yield break;
            edge.sweeping = true;

            Color final = EdgeColor(edge, edge.level);
            foreach (Image segment in edge.segments) segment.color = LineInactive;

            foreach (Image segment in edge.segments)
            {
                for (float t = 0f; t < 0.14f; t += Time.unscaledDeltaTime)
                {
                    segment.color = Color.Lerp(Color.white, final, t / 0.14f);
                    yield return null;
                }

                segment.color = final;
            }

            edge.sweeping = false;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3f);

            foreach (Hub hub in _hubs)
            {
                hub.pop = Mathf.MoveTowards(hub.pop, 0f, dt * 1.8f);
                float scale = 1f + 0.3f * Mathf.Sin(hub.pop * Mathf.PI) + (hub.current ? 0.06f * pulse : 0f);
                hub.rect.localScale = Vector3.one * scale;

                if (hub.current)
                    hub.border.color = Color.Lerp(UiColors.Gold, Color.white, pulse * 0.4f);
            }
        }

        // ── Verschieben, Zoomen, Fokus ────────────────────────────

        public void PanBy(Vector2 delta)
        {
            StopMove();
            _content.anchoredPosition = Clamp(_content.anchoredPosition + delta, _zoom);
        }

        /// <summary>Zoomt um einen Bildschirmpunkt: der Punkt unter dem Zeiger bleibt, wo er ist.</summary>
        public void ZoomAt(float factor, Vector2 screenPoint)
        {
            StopMove();

            float zoom = Mathf.Clamp(_zoom * factor, MinZoom, MaxZoom);
            if (Mathf.Approximately(zoom, _zoom)) return;

            RectTransformUtility.ScreenPointToWorldPointInRectangle(_viewport, screenPoint, null, out Vector3 world);

            Vector2 before = _content.InverseTransformPoint(world);
            _zoom = zoom;
            _content.localScale = Vector3.one * zoom;
            Vector2 after = _content.InverseTransformPoint(world);

            Vector3 shift = _content.TransformVector(after - before);
            _content.anchoredPosition = Clamp(_content.anchoredPosition + (Vector2)_content.parent.InverseTransformVector(shift), zoom);
        }

        public void ZoomCenter(float factor)
        {
            Vector3 center = _viewport.TransformPoint(_viewport.rect.center);
            ZoomAt(factor, RectTransformUtility.WorldToScreenPoint(null, center));
        }

        /// <summary>Zentriert einen Punkt des Baums. keepY: nur waagerecht verschieben (Klick auf eine Stufe).</summary>
        public void FocusPoint(Vector2 treePoint, bool keepY = false, float? zoom = null, float duration = 0.4f)
        {
            float z = Mathf.Clamp(zoom ?? _zoom, MinZoom, MaxZoom);
            Vector2 size = _viewport.rect.size;

            Vector2 target = new Vector2(
                size.x * 0.5f - treePoint.x * z,
                keepY ? _content.anchoredPosition.y : -size.y * 0.5f - treePoint.y * z);

            MoveTo(target, z, duration);
        }

        public void FocusNode(ProgressionNode node) => FocusPoint(node.position);

        public void FocusLevel(int level) => FocusPoint(new Vector2(ProgressionTree.ColumnX(level), 0f), true);

        /// <summary>Ansicht zurücksetzen: Zoom 1, Hauptlinie in der Mitte, aktuelle Stufe zentriert.</summary>
        public void ResetView(int level)
        {
            if (_tree == null) return;
            FocusPoint(new Vector2(ProgressionTree.ColumnX(level), _tree.SpineY), false, 1f, 0.5f);
        }

        private void StopMove()
        {
            if (_move == null) return;

            StopCoroutine(_move);
            _move = null;
        }

        private void MoveTo(Vector2 position, float zoom, float duration)
        {
            StopMove();
            _move = StartCoroutine(MoveRoutine(Clamp(position, zoom), zoom, duration));
        }

        private IEnumerator MoveRoutine(Vector2 position, float zoom, float duration)
        {
            Vector2 startPosition = _content.anchoredPosition;
            float startZoom = _zoom;

            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / duration);
                _zoom = Mathf.Lerp(startZoom, zoom, k);
                _content.localScale = Vector3.one * _zoom;
                _content.anchoredPosition = Vector2.Lerp(startPosition, position, k);
                yield return null;
            }

            _zoom = zoom;
            _content.localScale = Vector3.one * zoom;
            _content.anchoredPosition = position;
            _move = null;
        }

        /// <summary>Der Baum darf nicht ganz aus dem Bild geschoben werden (etwas Spielraum bleibt).</summary>
        private Vector2 Clamp(Vector2 position, float zoom)
        {
            Vector2 view = _viewport.rect.size;
            if (view.x < 1f || view.y < 1f) return position;

            Vector2 content = _content.sizeDelta * zoom;
            const float slack = 160f;

            float minX = content.x > view.x ? view.x - content.x : 0f;
            float maxX = content.x > view.x ? 0f : view.x - content.x;
            float minY = content.y > view.y ? 0f : -(view.y - content.y);
            float maxY = content.y > view.y ? content.y - view.y : 0f;

            position.x = Mathf.Clamp(position.x, minX - slack, maxX + slack);
            position.y = Mathf.Clamp(position.y, minY - slack, maxY + slack);
            return position;
        }
    }
}