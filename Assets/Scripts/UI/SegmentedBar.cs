using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DungeonHousehold.UI
{
    // A pixel-style bar made of separate segment Images (e.g. 10 children in a layout group).
    // Knows nothing about needs or stats - it only shows "value out of max".
    public class SegmentedBar : MonoBehaviour
    {
        [Tooltip("Leave empty to use the Images on this object's direct children, in Hierarchy order")]
        [SerializeField] private Image[] segments;

        [SerializeField] private Color filledColor = new Color32(0xE0, 0x88, 0x3A, 0xFF);
        [SerializeField] private Color emptyColor = new Color32(0x2B, 0x20, 0x38, 0xFF);

        int litCount = -1;     // -1 = not drawn yet, forces the first repaint
        Color currentFill;

        private void Awake()
        {
            if (segments == null || segments.Length == 0)
                segments = FindChildSegments();

            currentFill = filledColor;
        }

        // value 64, max 100 -> 6 of 10 segments lit
        public void SetValue(float value, float max)
        {
            int count = CountLitSegments(value, max);
            if (count == litCount) return;   // nothing changed, skip the repaint

            litCount = count;
            Repaint();
        }

        // Used for warnings, e.g. turn the bar red when a need is low
        public void SetFillColor(Color color)
        {
            if (color == currentFill) return;

            currentFill = color;
            Repaint();
        }

        public void ResetFillColor() => SetFillColor(filledColor);

        int CountLitSegments(float value, float max)
        {
            if (max <= 0f || value <= 0f) return 0;

            float fraction = Mathf.Clamp01(value / max);
            int count = Mathf.FloorToInt(fraction * segments.Length);

            // Anything above zero shows at least one segment, so "almost empty" never looks like "empty"
            return Mathf.Max(1, count);
        }

        void Repaint()
        {
            for (int i = 0; i < segments.Length; i++)
                segments[i].color = i < litCount ? currentFill : emptyColor;
        }

        Image[] FindChildSegments()
        {
            var found = new List<Image>();

            foreach (Transform child in transform)
            {
                var image = child.GetComponent<Image>();
                if (image != null) found.Add(image);
            }

            return found.ToArray();
        }
    }
}
