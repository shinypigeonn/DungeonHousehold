using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DungeonHousehold.Loop.Interfaces;
using DungeonHousehold.Loop;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DungeonHousehold.UI
{
    /// <summary>
    /// Plugs the loop into the stats teammate's HomephaseHUD prefab WITHOUT editing the prefab or their scripts:
    ///
    ///   "DAY 3" text       -> ResourceManager.CurrentDayOrTimeTick     (updates on every new day)
    ///   "120 G" text       -> ResourceManager.CurrentGold              (the same amount as the Wallet in the shop / inventory tab)
    ///   SEND OUT           -> HomeActionsUI (the SEND OUT panel: only the dungeon tiers)
    ///   REST (new)         -> a copy of the bottom bar's STATS button, added next to SEND OUT: sleep until the next morning ([R])
    ///
    /// The three controls are found inside the HUD by what they are (two texts shaped like "DAY n" and "n G", and an object called
    /// "sendout"), so renaming things in the prefab does not break it silently: anything not found is reported once in the console.
    /// In the prefab 'sendout' is only an Image (it has no Button component), so a Button is added to it here.
    /// Each can also be assigned by hand below.
    /// </summary>
    public class HomeHudBinder : MonoBehaviour
    {
        [Tooltip("The HomephaseHUD instance. Empty = found by name / by its SEND OUT button.")]
        [SerializeField] private Transform hudRoot;
        [SerializeField] private TMP_Text dayText;
        [SerializeField] private TMP_Text goldText;
        [SerializeField] private Button sendOutButton;
        [Tooltip("The REST button of the bottom bar. Empty = a copy of the STATS button is added next to SEND OUT when the game starts.")]
        [SerializeField] private Button restButton;
        [SerializeField] private GameLoopCoordinator coordinator;
        [SerializeField] private HomeActionsUI actions;

        [SerializeField] private string dayFormat = "DAY {0}";
        [SerializeField] private string goldFormat = "{0} G";

        private IPlacementSession Placement => coordinator != null ? coordinator.Placement : null;
        private IResourceLedger resources;
        private bool bound;

        private static readonly Regex DayPattern = new Regex(@"^\s*DAY\b", RegexOptions.IgnoreCase);
        private static readonly Regex GoldPattern = new Regex(@"^\s*\d+\s*G\s*$", RegexOptions.IgnoreCase);

        private void Awake()
        {
            if (coordinator == null) coordinator = FindAnyObjectByType<GameLoopCoordinator>();
            if (actions == null) actions = FindAnyObjectByType<HomeActionsUI>();
            if (hudRoot == null)
            {
                GameObject hud = GameObject.Find("HomephaseHUD");
                if (hud != null) hudRoot = hud.transform;
            }
            if (coordinator != null) resources = coordinator.Resources;
            if (resources == null && coordinator != null) resources = coordinator.Resources;
        }

        private void Start() => Bind();

        private void OnDestroy()
        {
            if (resources != null)
            {
                resources.OnDayAdvanced -= ShowDay;
                resources.OnGoldChanged -= ShowGold;
            }
            if (sendOutButton != null) sendOutButton.onClick.RemoveListener(HandleSendOut);
            if (restButton != null) restButton.onClick.RemoveListener(HandleRest);
        }

        private void Bind()
        {
            if (bound) return;
            bound = true;

            if (hudRoot != null)
            {
                foreach (TMP_Text text in hudRoot.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (dayText == null && DayPattern.IsMatch(text.text)) dayText = text;
                    else if (goldText == null && GoldPattern.IsMatch(text.text)) goldText = text;
                }

                if (sendOutButton == null)
                {
                    foreach (Transform child in hudRoot.GetComponentsInChildren<Transform>(true))
                    {
                        if (!child.name.Equals("sendout", System.StringComparison.OrdinalIgnoreCase)) continue;

                        sendOutButton = child.GetComponent<Button>();
                        if (sendOutButton == null) sendOutButton = MakeButton(child.gameObject);
                        break;
                    }
                }
            }

            if (dayText == null) Debug.LogWarning("[HomeHudBinder] No 'DAY n' text found in the HUD: the day is not shown.", this);
            if (goldText == null) Debug.LogWarning("[HomeHudBinder] No 'n G' text found in the HUD: the gold is not shown by the loop.", this);
            if (sendOutButton == null) Debug.LogWarning("[HomeHudBinder] No object named 'sendout' found in the HUD: SEND OUT is not connected.", this);

            if (resources != null)
            {
                resources.OnDayAdvanced += ShowDay;
                resources.OnGoldChanged += ShowGold;
                ShowDay(resources.CurrentDayOrTimeTick);
                ShowGold(resources.CurrentGold);
            }

            if (sendOutButton != null) sendOutButton.onClick.AddListener(HandleSendOut);

            if (restButton == null && sendOutButton != null) restButton = AddRestButton(sendOutButton.transform);
            if (restButton != null) restButton.onClick.AddListener(HandleRest);
        }

        /// <summary>
        /// Adds REST to the bottom bar: a copy of the STATS (or SHOP) button, so it looks exactly like the teammate's buttons.
        /// The bar's background and its layout object are made wider by one button so all five fit.
        /// </summary>
        private static Button AddRestButton(Transform sendOut)
        {
            Transform bar = sendOut.parent;
            if (bar == null) return null;

            Transform template = null;
            foreach (Transform child in bar)
            {
                if (child.name.Equals("stats", System.StringComparison.OrdinalIgnoreCase) || template == null && child.name.Equals("shop", System.StringComparison.OrdinalIgnoreCase))
                    if (child.GetComponent<Button>() != null) template = child;
            }
            if (template == null) return null;

            GameObject copy = Instantiate(template.gameObject, bar);
            copy.name = "rest";
            copy.transform.SetSiblingIndex(sendOut.GetSiblingIndex() + 1);

            Button button = copy.GetComponent<Button>();
            button.onClick = new Button.ButtonClickedEvent();   // the copy must not keep the original's "open stats" listener
            button.interactable = true;

            foreach (TMP_Text text in copy.GetComponentsInChildren<TMP_Text>(true))
                text.text = text.text.Trim().Trim('\'', '"').StartsWith("[") ? "[R]" : "REST";

            var group = bar.GetComponent<HorizontalLayoutGroup>();
            float extra = ((RectTransform)template).rect.width + (group != null ? group.spacing : 10f);
            Widen(bar as RectTransform, extra);
            if (bar.parent != null && bar.parent.GetComponent<Graphic>() != null) Widen(bar.parent as RectTransform, extra);
            return button;
        }

        private static void Widen(RectTransform rect, float extra)
        {
            if (rect == null || !Mathf.Approximately(rect.anchorMin.x, rect.anchorMax.x)) return;
            rect.sizeDelta = new Vector2(rect.sizeDelta.x + extra, rect.sizeDelta.y);
        }

        private void ShowDay(int day)
        {
            if (dayText != null) dayText.text = string.Format(dayFormat, day);
        }

        private void ShowGold(int gold)
        {
            if (goldText != null) goldText.text = string.Format(goldFormat, gold);
        }

        /// <summary>The prefab's SEND OUT is a plain Image: give it a Button that tints on hover / press and is not selectable by keyboard.</summary>
        private static Button MakeButton(GameObject target)
        {
            var button = target.AddComponent<Button>();
            Graphic graphic = target.GetComponent<Graphic>();
            button.targetGraphic = graphic;
            button.navigation = new Navigation { mode = Navigation.Mode.None };

            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 0.93f, 0.75f, 1f);
            colors.pressedColor = new Color(0.78f, 0.78f, 0.78f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.8f);
            button.colors = colors;
            return button;
        }

        private void HandleSendOut()
        {
            if (UnityEngine.EventSystems.EventSystem.current != null)
                UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);

            if (actions != null) actions.Toggle();
            else if (coordinator != null) coordinator.TryEmbark(1, out _);
        }

        private void HandleRest()
        {
            if (UnityEngine.EventSystems.EventSystem.current != null)
                UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
            if (coordinator == null || (actions != null && actions.ModalOpen)) return;

            string message;
            if (Placement != null && Placement.Placing) message = "Place the furniture first (Esc cancels it).";
            else message = coordinator.TryRest(out string why) ? "You slept until the next morning." : why;
            if (actions != null) actions.Toast(message);
        }

        private void Update()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame) HandleRest();
#else
            if (Input.GetKeyDown(KeyCode.R)) HandleRest();
#endif
            if (restButton != null && coordinator != null)
            {
                bool canRest = coordinator.CanAct && (Placement == null || !Placement.Placing);
                if (restButton.interactable != canRest) restButton.interactable = canRest;
            }

            if (sendOutButton != null && coordinator != null)
            {
                bool canAct = coordinator.CanAct;
                if (sendOutButton.interactable != canAct) sendOutButton.interactable = canAct;
            }
        }
    }
}
