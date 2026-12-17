using TMPro;
using UnityEngine;

namespace AutoBattler
{
    /*
     * FloatingDamageText: Spawns over a battler, pops upward in a small arc, fades out, and destroys itself.
     * Attach to a UI TextMeshPro prefab (bold + outline recommended for 16-bit pixel art readability).
     */
    [RequireComponent(typeof(TMP_Text))]
    public class FloatingBattleText : MonoBehaviour
    {
        [SerializeField]
        private float Lifetime = 0.8f;
        [SerializeField]
        private float InitialUpwardSpeed = 95f;
        [SerializeField]
        private float HorizontalSpread = 35f;
        [SerializeField]
        private float Gravity = 140f;

        private TMP_Text label;
        private RectTransform rectTransform;
        private Vector2 velocity;
        private Color baseColor;
        private float elapsed;

        void Awake()
        {
            label = GetComponent<TMP_Text>();
            rectTransform = GetComponent<RectTransform>();
        }

        public void Initialize(string text, Color color)
        {
            if (label == null) label = GetComponent<TMP_Text>();
            if (rectTransform == null) rectTransform = GetComponent<RectTransform>();

            label.text = text;
            baseColor = color;
            label.color = baseColor;
            elapsed = 0f;

            velocity = new Vector2(Random.Range(-HorizontalSpread, HorizontalSpread), InitialUpwardSpeed);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            elapsed += dt;

            velocity.y -= Gravity * dt;
            rectTransform.anchoredPosition += velocity * dt;

            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, Lifetime));
            Color c = baseColor;
            c.a = 1f - t;
            label.color = c;

            if (elapsed >= Lifetime)
            {
                Destroy(gameObject);
            }
        }
    }
}
