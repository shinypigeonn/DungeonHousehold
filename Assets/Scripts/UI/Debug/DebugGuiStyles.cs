using UnityEngine;

namespace DungeonHousehold.UI
{
    /// <summary>Scale-aware IMGUI styles shared by the debug panels. Call Refresh() from inside OnGUI.</summary>
    public sealed class DebugGuiStyles
    {
        public float Scale { get; private set; } = 1f;

        public GUIStyle header;
        public GUIStyle subHeader;
        public GUIStyle box;
        /// <summary>The advisor card of the loop overlay: the same solid panel with a green tint.</summary>
        public GUIStyle cardBox;
        /// <summary>Same panel in brown: the advisor fell back to its default action.</summary>
        public GUIStyle warnBox;
        public GUIStyle rankWon;
        public GUIStyle rankVeto;
        public GUIStyle metric;
        public GUIStyle button;

        private float lastBaseScale = -1f;

        private static readonly System.Collections.Generic.Dictionary<Color, Texture2D> solids = new System.Collections.Generic.Dictionary<Color, Texture2D>();

        private static Texture2D Solid(Color color)
        {
            if (solids.TryGetValue(color, out Texture2D texture) && texture != null) return texture;

            texture = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            texture.SetPixel(0, 0, color);
            texture.Apply();
            solids[color] = texture;
            return texture;
        }

        public void Refresh(float uiScaleMultiplier)
        {
            float baseScale = Mathf.Clamp(Screen.height / 1080f * uiScaleMultiplier, 1.0f, 2.5f);
            if (header != null && Mathf.Approximately(baseScale, lastBaseScale)) return;

            lastBaseScale = baseScale;
            Scale = baseScale;
            int pad = Mathf.RoundToInt(8 * baseScale);

            header = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(17 * baseScale),
                fontStyle = FontStyle.Bold,
                richText = true,
                normal = { textColor = new Color(1f, 0.85f, 0.35f) }
            };

            subHeader = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(13 * baseScale),
                fontStyle = FontStyle.Bold,
                richText = true,
                normal = { textColor = Color.white }
            };

            box = new GUIStyle(GUI.skin.box)
            {
                padding = new RectOffset(pad, pad, pad, pad),
                border = new RectOffset(0, 0, 0, 0),
                normal = { background = Solid(new Color(0.07f, 0.06f, 0.10f, 0.97f)) }
            };

            cardBox = new GUIStyle(box)
            {
                normal = { background = Solid(new Color(0.07f, 0.13f, 0.10f, 0.97f)) }
            };

            warnBox = new GUIStyle(box)
            {
                normal = { background = Solid(new Color(0.18f, 0.12f, 0.04f, 0.97f)) }
            };

            rankWon = new GUIStyle(GUI.skin.button)
            {
                fontSize = Mathf.RoundToInt(12 * baseScale),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                richText = true,
                normal = { textColor = new Color(0.35f, 1f, 0.45f) }
            };

            rankVeto = new GUIStyle(GUI.skin.button)
            {
                fontSize = Mathf.RoundToInt(12 * baseScale),
                fontStyle = FontStyle.Italic,
                alignment = TextAnchor.MiddleLeft,
                richText = true,
                normal = { textColor = new Color(1f, 0.4f, 0.4f) }
            };

            metric = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(12 * baseScale),
                richText = true,
                wordWrap = true,
                normal = { textColor = new Color(0.9f, 0.9f, 0.9f) }
            };

            button = new GUIStyle(GUI.skin.button)
            {
                fontSize = Mathf.RoundToInt(12 * baseScale),
                richText = true
            };
        }
    }
}
