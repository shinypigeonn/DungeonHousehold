using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace DungeonHousehold.UI
{
    /// <summary>
    /// Small helpers to build plain uGUI in code in the stats teammate's look (dark purple panels, gold headers, orange buttons, the
    /// project's pixel fonts). Everything built with it is normal uGUI (Canvas, Image, Button, TextMeshPro), so it is part of the
    /// scene like any prefab and works the same in the editor and in a build.
    /// </summary>
    public static class LoopUiKit
    {
        // The team's palette (taken from their HUD prefabs)
        public static readonly Color PanelColor = new Color32(0x1E, 0x16, 0x29, 0xF5);
        public static readonly Color ButtonColor = new Color32(0x2B, 0x20, 0x38, 0xFF);
        public static readonly Color ButtonSelectedColor = new Color32(0x4A, 0x37, 0x63, 0xFF);
        public static readonly Color InsetColor = new Color32(0x14, 0x0F, 0x1C, 0xFF);
        public static readonly Color CardColor = new Color32(0x1B, 0x2A, 0x26, 0xFA);
        public static readonly Color WarnColor = new Color32(0x3A, 0x2C, 0x18, 0xFA);
        public static readonly Color AccentColor = new Color32(0xF8, 0xAC, 0x30, 0xFF);
        public static readonly Color GoldText = new Color32(0xE8, 0xB0, 0x4A, 0xFF);
        public static readonly Color BodyText = new Color32(0xB9, 0xA6, 0xC9, 0xFF);
        public static readonly Color DarkText = new Color32(0x1E, 0x16, 0x29, 0xFF);
        public static readonly Color GoodText = new Color32(0x7B, 0xE0, 0x8A, 0xFF);
        public static readonly Color BadText = new Color32(0xD0, 0x47, 0x3F, 0xFF);

        public const string BadHex = "D0473F";
        public const string GoodHex = "7BE08A";
        public const string GoldHex = "E8B04A";

        // PressStart2P for headings / buttons, VT323 for body text (the fonts the team's prefabs use). Sizes are written for a normal
        // font, so they are scaled: the pixel font is wide, VT323 is small.
        private static TMP_FontAsset headingFont, bodyFont;
        private const float HeadingScale = 0.7f, BodyScale = 1.3f;

        /// <summary>
        /// Picks the fonts: the assigned ones first, then the project's pixel fonts among the loaded fonts (the scene's own UI loads them),
        /// then TextMeshPro's default font, so text is never invisible in a build.
        /// </summary>
        public static void ResolveFonts(TMP_FontAsset assignedHeading, TMP_FontAsset assignedBody)
        {
            if (assignedHeading != null) headingFont = assignedHeading;
            if (assignedBody != null) bodyFont = assignedBody;
            if (headingFont != null && bodyFont != null) return;

            foreach (TMP_FontAsset font in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            {
                if (font == null) continue;
                if (headingFont == null && font.name.StartsWith("PressStart2P")) headingFont = font;
                else if (bodyFont == null && font.name.StartsWith("VT323")) bodyFont = font;
            }

            if (headingFont == null && bodyFont != null) headingFont = bodyFont;
            if (bodyFont == null && headingFont != null) bodyFont = headingFont;
        }

        /// <summary>Buttons need an EventSystem. The scene normally has one; this makes sure a build never ends up without.</summary>
        public static void EnsureEventSystem()
        {
            if (EventSystem.current != null || UnityEngine.Object.FindAnyObjectByType<EventSystem>() != null) return;

            var go = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
            go.AddComponent<InputSystemUIInputModule>();
#else
            go.AddComponent<StandaloneInputModule>();
#endif
        }

        public static Canvas NewCanvas(string name, Transform parent, int sortingOrder)
        {
            var canvasObject = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(parent, false);

            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;

            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            return canvas;
        }

        public static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static void Fill(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
        }

        public static Image AddImage(RectTransform rect, Color color, bool raycast = true)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        /// <summary>A vertical stack: children keep their preferred height and fill the width.</summary>
        public static VerticalLayoutGroup AddVertical(RectTransform rect, int padding, int spacing, bool fitHeight)
        {
            var layout = rect.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(padding, padding, padding, padding);
            layout.spacing = spacing;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            if (fitHeight) rect.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return layout;
        }

        public static HorizontalLayoutGroup AddHorizontal(RectTransform rect, int spacing, bool expandHeight)
        {
            var layout = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = expandHeight;
            return layout;
        }

        public static LayoutElement SetSize(Component component, float preferredWidth = -1f, float preferredHeight = -1f, float flexibleWidth = -1f, float flexibleHeight = -1f)
        {
            var element = component.GetComponent<LayoutElement>();
            if (element == null) element = component.gameObject.AddComponent<LayoutElement>();
            if (preferredWidth >= 0f) { element.preferredWidth = preferredWidth; element.minWidth = preferredWidth; }
            if (preferredHeight >= 0f) { element.preferredHeight = preferredHeight; element.minHeight = preferredHeight; }
            if (flexibleWidth >= 0f) element.flexibleWidth = flexibleWidth;
            if (flexibleHeight >= 0f) element.flexibleHeight = flexibleHeight;
            return element;
        }

        public static TMP_Text AddLabel(Transform parent, string text, float size, Color color, FontStyles style = FontStyles.Normal,
                                        TextAlignmentOptions align = TextAlignmentOptions.TopLeft)
        {
            RectTransform rect = NewRect("Text", parent);
            var tmp = rect.gameObject.AddComponent<TextMeshProUGUI>();

            bool heading = (style & FontStyles.Bold) != 0;
            TMP_FontAsset font = heading ? headingFont : bodyFont;
            if (font != null)
            {
                tmp.font = font;
                size *= heading ? HeadingScale : BodyScale;
                style &= ~FontStyles.Bold;
            }

            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.fontStyle = style;
            tmp.alignment = align;
            tmp.richText = true;
            tmp.raycastTarget = false;
            return tmp;
        }

        public static Button AddButton(Transform parent, string label, Color background, Color textColor, float height, Action onClick,
                                       float fontSize = 22f, bool heading = true, TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            RectTransform rect = NewRect(label.Length > 24 ? label.Substring(0, 24) : label, parent);
            Image image = AddImage(rect, background);

            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None }; // keyboard keys must not "press" the last clicked button
            ColorBlock colors = button.colors;
            colors.normalColor = new Color(0.82f, 0.82f, 0.82f, 1f);
            colors.highlightedColor = Color.white;
            colors.pressedColor = new Color(0.62f, 0.62f, 0.62f, 1f);
            colors.selectedColor = colors.normalColor;
            colors.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.75f);
            button.colors = colors;

            SetSize(button, preferredHeight: height);

            TMP_Text text = AddLabel(rect, label, fontSize, textColor, heading ? FontStyles.Bold : FontStyles.Normal, align);
            Fill(text.rectTransform);
            text.rectTransform.offsetMin = new Vector2(14f, 4f);
            text.rectTransform.offsetMax = new Vector2(-14f, -4f);

            button.onClick.AddListener(() =>
            {
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
                onClick?.Invoke();
            });
            return button;
        }

        /// <summary>A vertical scroll area that fills the space it is given. Put the rows into 'content' (a vertical stack).</summary>
        public static ScrollRect AddScroll(Transform parent, out RectTransform content, Color background)
        {
            RectTransform root = NewRect("Scroll", parent);
            AddImage(root, background);
            SetSize(root, flexibleHeight: 1f, preferredHeight: 120f, flexibleWidth: 1f);

            RectTransform viewport = NewRect("Viewport", root);
            Fill(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();

            content = NewRect("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.offsetMin = new Vector2(0f, 0f);
            content.offsetMax = new Vector2(0f, 0f);
            AddVertical(content, 8, 4, true);

            var scroll = root.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;
            return scroll;
        }

        public static void ClearChildren(RectTransform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                GameObject child = parent.GetChild(i).gameObject;
                child.SetActive(false);
                UnityEngine.Object.Destroy(child);
            }
        }
    }
}
