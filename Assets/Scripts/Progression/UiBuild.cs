using System;
using UnityEngine;
using UnityEngine.UI;

namespace TowerDefense
{
    /// <summary>Gemeinsame Palette der Menüs (gleiche Werte wie in den Editor-Buildern).</summary>
    public static class UiColors
    {
        public static readonly Color BorderBronze = new Color(0.62f, 0.46f, 0.27f, 0.70f);
        public static readonly Color Panel = new Color(0.12f, 0.09f, 0.07f, 0.95f);
        public static readonly Color Text = new Color(0.96f, 0.92f, 0.82f);
        public static readonly Color Dim = new Color(0.74f, 0.67f, 0.55f);
        public static readonly Color Gold = new Color(1f, 0.78f, 0.29f);
        public static readonly Color Button = new Color(0.27f, 0.20f, 0.14f, 1f);
        public static readonly Color Key = new Color(0.17f, 0.13f, 0.10f, 1f);
        public static readonly Color Selected = new Color(0.82f, 0.55f, 0.20f, 1f);
        public static readonly Color BarBack = new Color(0.16f, 0.12f, 0.09f, 1f);
        public static readonly Color Good = new Color(0.62f, 0.80f, 0.38f);
        public static readonly Color Bad = new Color(0.90f, 0.35f, 0.30f);
        public static readonly Color Divider = new Color(0.62f, 0.46f, 0.27f, 0.35f);

        public static Color Category(LevelSelector.UnlockKind kind)
        {
            switch (kind)
            {
                case LevelSelector.UnlockKind.Weapon: return new Color(0.55f, 0.25f, 0.20f, 1f);
                case LevelSelector.UnlockKind.Mutator: return new Color(0.40f, 0.25f, 0.50f, 1f);
                default: return new Color(0.25f, 0.38f, 0.55f, 1f);
            }
        }
    }

    /// <summary>Kleine Helfer, um UI zur Laufzeit aufzubauen (kein Prefab nötig).</summary>
    public static class UiBuild
    {
        public static RectTransform MakeRect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static Image MakeImage(string name, Transform parent, Color color, bool raycast = false)
        {
            RectTransform rect = MakeRect(name, parent);
            Image image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        public static Text MakeText(string name, Transform parent, Font font, int size, Color color,
            TextAnchor anchor, FontStyle style = FontStyle.Normal, bool wrap = false)
        {
            RectTransform rect = MakeRect(name, parent);
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.alignment = anchor;
            text.fontStyle = style;
            text.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.supportRichText = true;
            text.raycastTarget = false;
            return text;
        }

        public static void Stretch(RectTransform rect, float inset = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(inset, inset);
            rect.offsetMax = new Vector2(-inset, -inset);
        }

        public static VerticalLayoutGroup Vertical(GameObject go, RectOffset padding, float spacing)
        {
            VerticalLayoutGroup layout = go.AddComponent<VerticalLayoutGroup>();
            layout.padding = padding;
            layout.spacing = spacing;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return layout;
        }

        public static HorizontalLayoutGroup Horizontal(GameObject go, RectOffset padding, float spacing, TextAnchor alignment)
        {
            HorizontalLayoutGroup layout = go.AddComponent<HorizontalLayoutGroup>();
            layout.padding = padding;
            layout.spacing = spacing;
            layout.childAlignment = alignment;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            return layout;
        }

        public static LayoutElement Size(GameObject go, float width = -1f, float height = -1f,
            float flexibleWidth = -1f, float flexibleHeight = -1f)
        {
            LayoutElement element = go.GetComponent<LayoutElement>();
            if (element == null) element = go.AddComponent<LayoutElement>();

            if (width >= 0f) { element.minWidth = width; element.preferredWidth = width; }
            if (height >= 0f) { element.minHeight = height; element.preferredHeight = height; }
            if (flexibleWidth >= 0f) element.flexibleWidth = flexibleWidth;
            if (flexibleHeight >= 0f) element.flexibleHeight = flexibleHeight;
            return element;
        }

        public static void Border(GameObject go, Color color)
        {
            Outline outline = go.AddComponent<Outline>();
            outline.effectColor = color;
            outline.effectDistance = new Vector2(1f, -1f);
        }

        public static Button MakeButton(Transform parent, Font font, string label, int size, Color fill,
            Action onClick, out Text labelText, float width = -1f, float height = -1f)
        {
            Image image = MakeImage(label, parent, fill, true);
            Border(image.gameObject, UiColors.BorderBronze);
            Size(image.gameObject, width, height);

            Button button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };

            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.25f, 1.25f, 1.25f, 1f);
            colors.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(1f, 1f, 1f, 0.45f);
            colors.fadeDuration = 0.05f;
            button.colors = colors;

            labelText = MakeText("Label", image.transform, font, size, UiColors.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            Stretch(labelText.rectTransform);

            if (onClick != null)
                button.onClick.AddListener(() => onClick());

            return button;
        }

        /// <summary>Vertikaler Scrollbereich mit Layout im Inhalt. Gibt die Wurzel zurück, 'content' ist der Inhalt.</summary>
        public static RectTransform MakeScroll(string name, Transform parent, out RectTransform content)
        {
            Image root = MakeImage(name, parent, new Color(0f, 0f, 0f, 0f), true);   // fängt das Mausrad auch über leeren Flächen
            Size(root.gameObject, flexibleHeight: 1f);

            RectTransform viewport = MakeRect("Viewport", root.transform);
            Stretch(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();

            content = MakeRect("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.sizeDelta = Vector2.zero;

            Vertical(content.gameObject, new RectOffset(0, 0, 0, 0), 8f);
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            ScrollRect scroll = root.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;

            return (RectTransform)root.transform;
        }
    }

    /// <summary>Kleines Funkeln aus Quadraten (Kauf, Level-Up). Läuft mit unskalierter Zeit.</summary>
    public sealed class UiParticle : MonoBehaviour
    {
        private RectTransform _rect;
        private Image _image;
        private Vector2 _velocity;
        private Color _color;
        private float _life, _age;

        public static void Burst(Transform parent, Vector2 anchoredPosition, Color color, int count, float speed)
        {
            for (int i = 0; i < count; i++)
            {
                Image image = UiBuild.MakeImage("Spark", parent, color);
                RectTransform rect = image.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = anchoredPosition;
                float size = UnityEngine.Random.Range(4f, 9f);
                rect.sizeDelta = new Vector2(size, size);

                UiParticle particle = image.gameObject.AddComponent<UiParticle>();
                particle._rect = rect;
                particle._image = image;
                particle._color = color;
                particle._life = UnityEngine.Random.Range(0.5f, 0.9f);

                float angle = UnityEngine.Random.value * Mathf.PI * 2f;
                particle._velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed * UnityEngine.Random.Range(0.4f, 1f);
            }
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _age += dt;

            _velocity.y -= 260f * dt;   // leichte Schwerkraft
            _rect.anchoredPosition += _velocity * dt;

            Color c = _color;
            c.a = Mathf.Clamp01(1f - _age / _life);
            _image.color = c;

            if (_age >= _life)
                Destroy(gameObject);
        }
    }
}