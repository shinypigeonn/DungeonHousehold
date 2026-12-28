using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Loop.Interfaces;
using DungeonHousehold.Loop;
using DungeonHousehold.Loop.Data;
using DungeonHousehold.Loop.Services;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DungeonHousehold.UI
{
    /// <summary>
    /// The loop's commands, as normal uGUI in the stats teammate's look (dark purple panels, gold headers, orange buttons).
    /// It is the screen behind the HUD's SEND OUT button and replaces the old IMGUI command buttons:
    ///
    ///   SEND OUT panel   only the dungeon tiers (click one to go). Rest is the REST button in the bottom bar (HomeHudBinder),
    ///                    potions are bought on the merchant's GEAR page and furniture on its HOME page (ShopUI)
    ///   result popup     what the last expedition gave, and the Victory / Game over screen with a New game button
    ///   toasts / hints   short messages ("Not enough gold"), "place the furniture" and "skip ahead" hints
    ///
    /// Everything is built in code when the game starts, so there is nothing to assign or lay out in the scene.
    /// Keys: [SPACE] open / close the panel (or skip ahead during an expedition, or New game on the end screen), [Esc] close / cancel.
    /// The character menu (C / E / I / S) always wins: the panel closes while it is open.
    /// </summary>
    public class HomeActionsUI : MonoBehaviour
    {
        [SerializeField] private GameLoopCoordinator coordinator;
        private HomePhaseTimer dayTimer;
        [Tooltip("The stats teammate's menu. While it is open this panel stays closed.")]
        [SerializeField] private MenuController menu;
        [SerializeField] private int sortingOrder = 10;
        [Tooltip("Optional. Headings and buttons use the project's pixel font (PressStart2P) and body text VT323, like the rest of the UI. " +
                 "Found automatically among the loaded fonts when left empty.")]
        [SerializeField] private TMP_FontAsset headingFont;
        [SerializeField] private TMP_FontAsset bodyFont;

        // The stats teammate's palette (from their HUD prefabs)
        private static readonly Color PanelColor = new Color32(0x1E, 0x16, 0x29, 0xF5);
        private static readonly Color ButtonColor = new Color32(0x2B, 0x20, 0x38, 0xFF);
        private static readonly Color AccentColor = new Color32(0xF8, 0xAC, 0x30, 0xFF);   // the SEND OUT orange
        private static readonly Color GoldText = new Color32(0xE8, 0xB0, 0x4A, 0xFF);
        private static readonly Color BodyText = new Color32(0xB9, 0xA6, 0xC9, 0xFF);
        private static readonly Color DarkText = new Color32(0x1E, 0x16, 0x29, 0xFF);
        private static readonly Color GoodText = new Color32(0x7B, 0xE0, 0x8A, 0xFF);
        private static readonly Color BadText = new Color32(0xD0, 0x47, 0x3F, 0xFF);

        private Canvas canvas;
        private RectTransform panel;
        private RectTransform panelContent;
        private GameObject backdrop;

        private RectTransform popup;
        private GameObject popupDim;
        private TMP_Text popupTitle, popupBody, popupButtonLabel;
        private Button popupButton;
        private Action popupAction;
        private bool popupIsGameOver;

        private RectTransform toast;
        private TMP_Text toastText;
        private CanvasGroup toastGroup;
        private float toastUntil;

        private RectTransform hint;
        private TMP_Text hintText;

        private string builtSignature;
        private bool open;
        private bool wasGameOver;

        /// <summary>Furniture being placed (the loop finds whoever provides it; null when nothing can be placed).</summary>
        private IPlacementSession Placement => coordinator != null ? coordinator.Placement : null;

        public bool IsOpen => open;
        /// <summary>True while the SEND OUT panel or a popup covers the screen.</summary>
        public bool ModalOpen => open || (popup != null && popup.gameObject.activeSelf);
        private bool MenuOpen => menu != null && menu.IsOpen;

        private void Awake()
        {
            if (coordinator == null) coordinator = FindAnyObjectByType<GameLoopCoordinator>();
            dayTimer = FindAnyObjectByType<HomePhaseTimer>();
            if (menu == null) menu = FindAnyObjectByType<MenuController>(FindObjectsInactive.Include);
            ResolveFonts();
            BuildCanvas();
        }

        private void OnEnable()
        {
            if (coordinator != null) coordinator.OnExpeditionCompleted += HandleExpeditionCompleted;
        }

        private void OnDisable()
        {
            if (coordinator != null) coordinator.OnExpeditionCompleted -= HandleExpeditionCompleted;
        }

        public void Open()
        {
            if (coordinator == null || canvas == null) return;
            if (!coordinator.CanAct) { Toast("Not now - wait until the hero is home and ready."); return; }
            if (Placement != null && Placement.Placing) { Toast("Place the furniture first (Esc cancels it)."); return; }
            if (MenuOpen) menu.Close();
            open = true;
            builtSignature = null;
            Refresh();
        }

        public void Close()
        {
            open = false;
            if (panel != null) panel.gameObject.SetActive(false);
            if (backdrop != null) backdrop.SetActive(false);
        }

        public void Toggle() { if (open) Close(); else Open(); }

        /// <summary>A short message at the bottom of the screen.</summary>
        public void Toast(string message, float seconds = 4f)
        {
            if (toast == null || string.IsNullOrEmpty(message)) return;
            toastText.text = message;
            toast.gameObject.SetActive(true);
            toastUntil = Time.unscaledTime + seconds;
        }

        private void HandleExpeditionCompleted(ExpeditionResult r)
        {
            string title = r.survived ? "DUNGEON CLEARED" : "THE HERO RETREATED";
            string body = $"Stages cleared: {Mathf.Max(r.roomsCleared, r.stagesCleared)}\n" +
                          $"Gold earned: <color=#E8B04A>+{r.goldEarned}g</color>     XP: +{r.xpEarned:F0}\n" +
                          $"Health lost: {r.healthLost * 100:F0}%     Armor worn: {r.durabilityLost * 100:F0}%";
            ShowPopup(title, body, "OK", null, false);
        }

        private void Update()
        {
            if (coordinator == null || canvas == null) return;

            GamePhase phase = coordinator.CurrentPhase;
            bool gameOver = phase == GamePhase.GameOverVictory || phase == GamePhase.GameOverDefeat;

            if (gameOver && !wasGameOver) ShowGameOver(phase == GamePhase.GameOverVictory);
            if (!gameOver && wasGameOver && popupIsGameOver) ClosePopup();
            wasGameOver = gameOver;

            bool space = false, escape = false;
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            if (kb != null) { space = kb.spaceKey.wasPressedThisFrame; escape = kb.escapeKey.wasPressedThisFrame; }
#else
            space = Input.GetKeyDown(KeyCode.Space);
            escape = Input.GetKeyDown(KeyCode.Escape);
#endif

            bool running = phase == GamePhase.DungeonRun || phase == GamePhase.ExpeditionPayout;
            bool placing = Placement != null && Placement.Placing;

            string hintMessage = null;
            if (placing) hintMessage = $"PLACE THE {Placement.PendingName.ToUpperInvariant()}:  left-click a free spot in the home.   [Esc] cancel (gold back)";
            else if (running && coordinator.ExpeditionIsPlaying) hintMessage = "[SPACE] skip to the final battle";
            else if (dayTimer != null && dayTimer.SleepSkipping) hintMessage = "ZZZ  the hero sleeps - time passes faster";
            SetHint(hintMessage);

            if (gameOver)
            {
                if (space) NewGame();
            }
            else if (running)
            {
                if (open) Close();
                if (space) coordinator.FastForwardExpedition();
            }
            else
            {
                if (escape)
                {
                    if (popup != null && popup.gameObject.activeSelf) ClosePopup();
                    else if (placing) { Placement.CancelPlacement(); Toast("Placement cancelled - gold refunded."); }
                    else if (open) Close();
                }
                else if (space && !MenuOpen)
                {
                    if (popup != null && popup.gameObject.activeSelf) { popupButton.onClick.Invoke(); }
                    else if (open) Close();
                    else if (!placing) Open();
                }
            }

            if (open && (MenuOpen || !coordinator.CanAct && !coordinator.IsBusy)) Close();

            if (open) Refresh();

            if (toast != null && toast.gameObject.activeSelf)
            {
                float left = toastUntil - Time.unscaledTime;
                if (left <= 0f) toast.gameObject.SetActive(false);
                else toastGroup.alpha = Mathf.Clamp01(left / 0.5f);
            }
        }

        private string Signature()
        {
            var sb = new StringBuilder();
            ResourceManager res = coordinator.Resources;
            sb.Append(coordinator.CanAct).Append('|').Append(res.CurrentGold).Append('|').Append(coordinator.HealthPotions).Append('|').Append(coordinator.CurrentDay);
            IReadOnlyList<DungeonTierInfo> tiers = coordinator.Tiers;
            for (int i = 0; tiers != null && i < tiers.Count; i++) sb.Append('|').Append(tiers[i].tierIndex).Append(tiers[i].IsUnlocked);
            return sb.ToString();
        }

        private void Refresh()
        {
            string signature = Signature();
            if (signature == builtSignature && panel != null && panel.gameObject.activeSelf) return;
            builtSignature = signature;
            BuildPanel();
            panel.gameObject.SetActive(true);
            backdrop.SetActive(true);
        }

        private void BuildPanel()
        {
            if (headingFontInUse == null || bodyFontInUse == null) ResolveFonts();
            ClearChildren(panelContent);
            ResourceManager res = coordinator.Resources;
            bool canAct = coordinator.CanAct;

            AddLabel(panelContent, "SEND OUT", 38, GoldText, FontStyles.Bold, TextAlignmentOptions.Center);
            AddLabel(panelContent, $"Day {coordinator.CurrentDay}     <color=#E8B04A>{res.CurrentGold} G</color>     potions: {coordinator.HealthPotions}", 22, BodyText, FontStyles.Normal, TextAlignmentOptions.Center);

            Section("CHOOSE A DUNGEON");
            AdventurerSnapshot hero = coordinator.CurrentAdventurer;
            float prep = coordinator.PrepQuality;
            IReadOnlyList<DungeonTierInfo> tiers = coordinator.Tiers;
            for (int i = 0; tiers != null && i < tiers.Count; i++)
            {
                DungeonTierInfo tier = tiers[i];
                bool unlocked = tier.IsUnlocked;
                string stages = tier.lastStage > 0 ? $"stages {tier.firstStage}-{tier.lastStage}" : "";
                string odds = "";
                if (unlocked) odds = $"   win chance {coordinator.EstimateWinProbability(hero, tier, prep) * 100f:F0}%";
                string label = unlocked
                    ? $"{tier.tierName}   {stages}{odds}"
                    : $"{tier.tierName}   LOCKED";

                int index = tier.tierIndex;
                AddButton(panelContent, label, AccentColor, DarkText, 64, canAct && unlocked, () =>
                {
                    if (coordinator.TryEmbark(index, out string why)) { Close(); Toast("The hero heads out!"); }
                    else Toast(why);
                });
            }

            AddButton(panelContent, "Close   [SPACE]", ButtonColor, BodyText, 48, true, Close);
        }

        private void Section(string title)
        {
            var spacer = NewRect("Spacer", panelContent);
            spacer.gameObject.AddComponent<LayoutElement>().preferredHeight = 6;
            AddLabel(panelContent, title, 20, GoldText, FontStyles.Bold, TextAlignmentOptions.Left);
        }

        public void ShowPopup(string title, string body, string buttonLabel, Action onClick, bool dim)
        {
            if (popup == null) return;
            popupIsGameOver = false;
            popupTitle.text = title;
            popupBody.text = body;
            popupButtonLabel.text = buttonLabel;
            popupAction = onClick;
            popupDim.SetActive(dim);
            popup.gameObject.SetActive(true);
        }

        private void ShowGameOver(bool victory)
        {
            Close();
            string body = victory
                ? $"The dungeon is cleared on day {coordinator.CurrentDay}."
                : $"Out of gold with a broken adventurer on day {coordinator.CurrentDay}.";
            ShowPopup(victory ? "<color=#7BE08A>VICTORY!</color>" : "<color=#D0473F>GAME OVER</color>", body, "New game   [SPACE]", NewGame, true);
            popupIsGameOver = true;
        }

        private void ClosePopup()
        {
            if (popup != null) popup.gameObject.SetActive(false);
            if (popupDim != null) popupDim.SetActive(false);
            popupIsGameOver = false;
        }

        private void NewGame()
        {
            ClosePopup();
            coordinator.ResetRun();
            Toast("New game started.");
        }

        private void SetHint(string message)
        {
            if (hint == null) return;
            bool show = !string.IsNullOrEmpty(message);
            if (hint.gameObject.activeSelf != show) hint.gameObject.SetActive(show);
            if (show && hintText.text != message) hintText.text = message;
        }

        private void BuildCanvas()
        {
            var canvasObject = new GameObject("LoopActionsCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;

            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            Transform root = canvasObject.transform;

            backdrop = Stretched("Backdrop", root).gameObject;
            var backdropImage = backdrop.AddComponent<Image>();
            backdropImage.color = new Color(0f, 0f, 0f, 0.55f);
            backdrop.SetActive(false);

            panel = NewRect("SendOutPanel", root);
            Center(panel, new Vector2(1000f, 0f));
            var panelImage = panel.gameObject.AddComponent<Image>();
            panelImage.color = PanelColor;
            var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(32, 32, 28, 28);
            layout.spacing = 12;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            panelContent = panel;
            panel.gameObject.SetActive(false);

            popupDim = Stretched("PopupDim", root).gameObject;
            popupDim.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.7f);
            popupDim.SetActive(false);

            popup = NewRect("Popup", root);
            Center(popup, new Vector2(640f, 0f));
            popup.gameObject.AddComponent<Image>().color = PanelColor;
            var popupLayout = popup.gameObject.AddComponent<VerticalLayoutGroup>();
            popupLayout.padding = new RectOffset(32, 32, 28, 28);
            popupLayout.spacing = 14;
            popupLayout.childControlWidth = true;
            popupLayout.childControlHeight = true;
            popupLayout.childForceExpandWidth = true;
            popupLayout.childForceExpandHeight = false;
            popup.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            popupTitle = AddLabel(popup, "", 44, GoldText, FontStyles.Bold, TextAlignmentOptions.Center);
            popupBody = AddLabel(popup, "", 26, BodyText, FontStyles.Normal, TextAlignmentOptions.Center);
            popupButton = AddButton(popup, "OK", AccentColor, DarkText, 60, true, () =>
            {
                Action action = popupAction;
                ClosePopup();
                action?.Invoke();
            });
            popupButtonLabel = popupButton.GetComponentInChildren<TMP_Text>();
            popup.gameObject.SetActive(false);

            hint = NewRect("Hint", root);
            hint.anchorMin = new Vector2(0.5f, 1f); hint.anchorMax = new Vector2(0.5f, 1f); hint.pivot = new Vector2(0.5f, 1f);
            hint.sizeDelta = new Vector2(1100f, 56f); hint.anchoredPosition = new Vector2(0f, -24f);
            hint.gameObject.AddComponent<Image>().color = PanelColor;
            hintText = AddLabel(hint, "", 24, GoldText, FontStyles.Bold, TextAlignmentOptions.Center);
            Fill(hintText.rectTransform);
            hint.gameObject.SetActive(false);

            toast = NewRect("Toast", root);
            toast.anchorMin = new Vector2(0.5f, 0f); toast.anchorMax = new Vector2(0.5f, 0f); toast.pivot = new Vector2(0.5f, 0f);
            toast.sizeDelta = new Vector2(1000f, 60f); toast.anchoredPosition = new Vector2(0f, 190f);
            toast.gameObject.AddComponent<Image>().color = PanelColor;
            toastGroup = toast.gameObject.AddComponent<CanvasGroup>();
            toastGroup.blocksRaycasts = false;
            toastText = AddLabel(toast, "", 26, Color.white, FontStyles.Bold, TextAlignmentOptions.Center);
            Fill(toastText.rectTransform);
            toast.gameObject.SetActive(false);
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private static RectTransform Stretched(string name, Transform parent)
        {
            RectTransform rect = NewRect(name, parent);
            Fill(rect);
            return rect;
        }

        private static void Fill(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
        }

        private static void Center(RectTransform rect, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = Vector2.zero;
        }

        // The fonts the team's prefabs use: PressStart2P for headers / buttons, VT323 for body text. Sizes are written for a
        // normal font, so they are scaled: the pixel font is wide, VT323 is small.
        private static TMP_FontAsset headingFontInUse, bodyFontInUse;
        private const float HeadingScale = 0.7f, BodyScale = 1.3f;

        private void ResolveFonts()
        {
            headingFontInUse = headingFont;
            bodyFontInUse = bodyFont;
            if (headingFontInUse != null && bodyFontInUse != null) return;

            foreach (TMP_FontAsset font in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            {
                if (font == null) continue;
                if (headingFontInUse == null && font.name.StartsWith("PressStart2P")) headingFontInUse = font;
                else if (bodyFontInUse == null && font.name.StartsWith("VT323")) bodyFontInUse = font;
            }
        }

        private static TMP_Text AddLabel(Transform parent, string text, float size, Color color, FontStyles style, TextAlignmentOptions align)
        {
            RectTransform rect = NewRect("Text", parent);
            var tmp = rect.gameObject.AddComponent<TextMeshProUGUI>();

            bool heading = (style & FontStyles.Bold) != 0;
            TMP_FontAsset font = heading ? headingFontInUse : bodyFontInUse;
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

        private Button AddButton(Transform parent, string label, Color background, Color textColor, float height, bool interactable, Action onClick)
        {
            RectTransform rect = NewRect(label.Length > 24 ? label.Substring(0, 24) : label, parent);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = background;

            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None }; // Space must not "press" the last clicked button
            ColorBlock colors = button.colors;
            colors.normalColor = new Color(0.82f, 0.82f, 0.82f, 1f);
            colors.highlightedColor = Color.white;
            colors.pressedColor = new Color(0.62f, 0.62f, 0.62f, 1f);
            colors.selectedColor = colors.normalColor;
            colors.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.75f);
            button.colors = colors;
            button.interactable = interactable;

            var layoutElement = rect.gameObject.AddComponent<LayoutElement>();
            layoutElement.preferredHeight = height;
            layoutElement.minHeight = height;

            TMP_Text text = AddLabel(rect, label, 24, textColor, FontStyles.Bold, TextAlignmentOptions.Center);
            Fill(text.rectTransform);
            text.rectTransform.offsetMin = new Vector2(14f, 4f);
            text.rectTransform.offsetMax = new Vector2(-14f, -4f);
            if (!interactable) text.alpha = 0.55f;

            button.onClick.AddListener(() =>
            {
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
                onClick?.Invoke();
            });
            return button;
        }

        private static void ClearChildren(RectTransform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                GameObject child = parent.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
        }
    }
}
