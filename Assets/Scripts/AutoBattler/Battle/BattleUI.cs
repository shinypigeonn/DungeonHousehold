using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AutoBattler
{
    /*
     * BattleUI: Visual presenter for the AutoBattler scene.
     * Automatically finds the tagged UI Images (PlayerImage, PlayerImageAnimation, EnemyImage, EnemyImageAnimation)
     * and listens to BattleManager events to swap sprites, backgrounds, and trigger overlay animations.
     */
    public class BattleUI : MonoBehaviour
    {
        [Header("References")]
        [SerializeField]
        private BattleManager BattleManager;
        [SerializeField]
        private Image BackgroundImage;
        [SerializeField]
        private Sprite[] StageBackgrounds;

        [Header("UI Images")]
        [SerializeField]
        private Image PlayerImage;
        [SerializeField]
        private Image PlayerAnimImage;
        [SerializeField]
        private Image EnemyImage;
        [SerializeField]
        private Image EnemyAnimImage;

        [Header("Health & Mana Bars")]
        [SerializeField]
        private Image PlayerHealthBar;
        [SerializeField]
        private TMP_Text PlayerHealthText;
        [SerializeField]
        private Image PlayerManaBar;
        [SerializeField]
        private TMP_Text PlayerManaText;
        [SerializeField]
        private Image EnemyHealthBar;
        [SerializeField]
        private TMP_Text EnemyHealthText;
        [SerializeField]
        private Image EnemyManaBar;
        [SerializeField]
        private TMP_Text EnemyManaText;
        [SerializeField]
        private float BarLerpSpeed = 10f;

        [Header("HUD Text")]
        [SerializeField]
        private TMP_Text StageText;
        [SerializeField]
        private TMP_Text AdventureNumberText;
        [SerializeField]
        private TMP_Text EnemyNameText;
        [SerializeField]
        private TMP_Text PauseButtonLabel;
        [SerializeField]
        private Button PauseButton;
        [SerializeField]
        private Button SkipButton;

        [Header("Floating Battle Numbers")]
        [SerializeField]
        private FloatingBattleText FloatingNumberPrefab;
        [SerializeField]
        private Vector2 FloatingNumberOffset = new Vector2(0f, 35f);
        [SerializeField]
        private Color DamageNumberColor = new Color(1f, 0.25f, 0.25f, 1f);
        [SerializeField]
        private Color HealNumberColor = new Color(0.25f, 1f, 0.35f, 1f);
        [SerializeField]
        private Color ManaNumberColor = new Color(0.3f, 0.75f, 1f, 1f);

        [Header("Overlay Visual Timing")]
        [SerializeField]
        private float FlashDuration = 0.25f;
        [SerializeField]
        private float DelayBetweenActions = 0.2f;

        private Animator playerAnim;
        private Animator enemyAnim;
        private Coroutine roundVisualRoutine;
        private Coroutine playerOverlayRoutine;
        private Coroutine enemyOverlayRoutine;

        private float targetPlayerHPFill = 1f;
        private float targetPlayerMPFill = 1f;
        private float targetEnemyHPFill = 1f;
        private float targetEnemyMPFill = 1f;
        private Battle.BattleRound activeRound;
        private bool hasPendingEnemyAction = false;
        private bool skipUsedThisAdventure = false;

        private const string PlayerImageTag = "PlayerImage";
        private const string PlayerAnimTag = "PlayerImageAnimation";
        private const string EnemyImageTag = "EnemyImage";
        private const string EnemyAnimTag = "EnemyImageAnimation";

        void Awake()
        {
            if (BattleManager == null)
            {
                BattleManager = FindAnyObjectByType<BattleManager>();
            }

            if (PlayerImage == null) PlayerImage = FindImageByTag(PlayerImageTag);
            if (PlayerAnimImage == null) PlayerAnimImage = FindImageByTag(PlayerAnimTag);
            if (EnemyImage == null) EnemyImage = FindImageByTag(EnemyImageTag);
            if (EnemyAnimImage == null) EnemyAnimImage = FindImageByTag(EnemyAnimTag);

            if (PlayerAnimImage != null)
            {
                playerAnim = PlayerAnimImage.GetComponent<Animator>();
                SetOverlayVisible(PlayerAnimImage, false);
            }

            if (EnemyAnimImage != null)
            {
                enemyAnim = EnemyAnimImage.GetComponent<Animator>();
                SetOverlayVisible(EnemyAnimImage, false);
            }
        }

        void OnEnable()
        {
            if (BattleManager == null) return;

            BattleManager.OnAdventurePlaybackStarted += HandleAdventurePlaybackStarted;
            BattleManager.OnStageStarted += HandleStageStarted;
            BattleManager.OnEnemyVisualChanged += HandleEnemyVisualChanged;
            BattleManager.OnRoundPlayed += HandleRoundPlayed;
            BattleManager.OnAdventureEnded += HandleAdventureEnded;
            BattleManager.OnPauseChanged += HandlePauseChanged;
            if (PauseButton != null)
            {
                PauseButton.onClick.AddListener(OnPauseButtonClicked);
            }
            if (SkipButton != null)
            {
                SkipButton.onClick.AddListener(OnSkipButtonClicked);
            }
        }

        void OnDisable()
        {
            if (BattleManager == null) return;

            BattleManager.OnAdventurePlaybackStarted -= HandleAdventurePlaybackStarted;
            BattleManager.OnStageStarted -= HandleStageStarted;
            BattleManager.OnEnemyVisualChanged -= HandleEnemyVisualChanged;
            BattleManager.OnRoundPlayed -= HandleRoundPlayed;
            BattleManager.OnAdventureEnded -= HandleAdventureEnded;
            BattleManager.OnPauseChanged -= HandlePauseChanged;
            if (PauseButton != null)
            {
                PauseButton.onClick.RemoveListener(OnPauseButtonClicked);
            }
            if (SkipButton != null)
            {
                SkipButton.onClick.RemoveListener(OnSkipButtonClicked);
            }
        }

        void Start()
        {
            RefreshPlayerSprite();
            HandlePauseChanged(BattleManager != null && BattleManager.IsPaused);
            UpdateSkipButtonInteractable();
        }

        void Update()
        {
            float step = BarLerpSpeed * Time.deltaTime;
            LerpBar(PlayerHealthBar, targetPlayerHPFill, step);
            LerpBar(PlayerManaBar, targetPlayerMPFill, step);
            LerpBar(EnemyHealthBar, targetEnemyHPFill, step);
            LerpBar(EnemyManaBar, targetEnemyMPFill, step);
        }

        // HUD Button Hooks
        public void OnPauseButtonClicked()
        {
            if (BattleManager != null) BattleManager.TogglePause();
        }

        public void OnSkipButtonClicked()
        {
            if (BattleManager == null || BattleManager.IsPaused || !BattleManager.IsPlayingBack || skipUsedThisAdventure)
            {
                return;
            }

            skipUsedThisAdventure = true;
            UpdateSkipButtonInteractable();
            BattleManager.FastForwardToFinalBattle();
        }

        public void RefreshPlayerSprite()
        {
            if (PlayerImage != null && BattleManager != null && BattleManager.CurrentPlayer != null)
            {
                if (BattleManager.CurrentPlayer.Icon != null)
                {
                    PlayerImage.sprite = BattleManager.CurrentPlayer.Icon;
                }
                PlayerImage.color = Color.white;
            }
        }

        // Event Handlers

        private void HandleAdventurePlaybackStarted(double startHP, double startMaxHP, double startMP, double startMaxMP)
        {
            skipUsedThisAdventure = false;
            UpdateSkipButtonInteractable();

            SetBarImmediate(PlayerHealthBar, ref targetPlayerHPFill, SafeRatio(startHP, startMaxHP));
            SetBarImmediate(PlayerManaBar, ref targetPlayerMPFill, SafeRatio(startMP, startMaxMP));
            UpdateStatText(PlayerHealthText, startHP, startMaxHP);
            UpdateStatText(PlayerManaText, startMP, startMaxMP);

            if (AdventureNumberText != null && BattleManager != null)
            {
                AdventureNumberText.text = $"Adventure #{BattleManager.AdventureNumber}";
            }
        }

        private void HandleStageStarted(int stageNumber)
        {
            RefreshPlayerSprite();

            if (StageText != null)
            {
                int maxStages = BattleManager != null ? BattleManager.MaxStages : 50;
                StageText.text = $"Stage {stageNumber} / {maxStages}";
            }

            if (BackgroundImage != null && StageBackgrounds != null && StageBackgrounds.Length > 0)
            {
                int index = Mathf.Clamp(stageNumber - 1, 0, StageBackgrounds.Length - 1);
                if (StageBackgrounds[index] != null)
                {
                    BackgroundImage.sprite = StageBackgrounds[index];
                }
            }
        }

        private void HandleEnemyVisualChanged(string enemyName, Sprite enemyIcon)
        {
            if (EnemyNameText != null)
            {
                EnemyNameText.text = enemyName;
            }

            SetBarImmediate(EnemyHealthBar, ref targetEnemyHPFill, 1f);
            SetBarImmediate(EnemyManaBar, ref targetEnemyMPFill, 1f);

            if (EnemyImage == null) return;

            if (enemyIcon != null)
            {
                EnemyImage.sprite = enemyIcon;
            }

            EnemyImage.enabled = true;
            EnemyImage.color = Color.white;
        }

        private void HandlePauseChanged(bool paused)
        {
            if (PauseButtonLabel != null)
            {
                PauseButtonLabel.text = paused ? "Resume" : "Pause";
            }

            UpdateSkipButtonInteractable();
        }

        private void HandleRoundPlayed(Battle.BattleRound round)
        {
            if (roundVisualRoutine != null)
            {
                StopCoroutine(roundVisualRoutine);

                // If a previous round was cut short (e.g. Fast Forward), flush its EnemyAction bar state
                if (hasPendingEnemyAction && activeRound.EnemyAction.Type != ActionType.None)
                {
                    targetEnemyMPFill = SafeRatio(activeRound.EnemyAction.ActorManaAfter, activeRound.EnemyAction.ActorMaxMana);
                    targetPlayerHPFill = SafeRatio(activeRound.EnemyAction.TargetHealthAfter, activeRound.EnemyAction.TargetMaxHealth);
                    UpdateStatText(EnemyManaText, activeRound.EnemyAction.ActorManaAfter, activeRound.EnemyAction.ActorMaxMana);
                    UpdateStatText(PlayerHealthText, activeRound.EnemyAction.TargetHealthAfter, activeRound.EnemyAction.TargetMaxHealth);
                }
            }

            if (round.TurnNumber == 1)
            {
                UpdateStatText(EnemyHealthText, round.EnemyMaxHealth, round.EnemyMaxHealth);
                UpdateStatText(EnemyManaText, round.EnemyMaxMana, round.EnemyMaxMana);
            }

            activeRound = round;
            hasPendingEnemyAction = round.EnemyAction.Type != ActionType.None;
            roundVisualRoutine = StartCoroutine(PlayRoundSequence(round));
        }

        private void HandleAdventureEnded(AdventureSummary summary)
        {
            UpdateSkipButtonInteractable();

            // Let the final round's PlayRoundSequence & PlayOverlayRoutine finish naturally
            // so the winning or defeating hit animation and floating number stay visible.
            // TODO: hand off to next phase of game
        }

        private void UpdateSkipButtonInteractable()
        {
            if (SkipButton == null) return;

            bool canSkip = BattleManager != null
                && BattleManager.IsPlayingBack
                && !BattleManager.IsPaused
                && !skipUsedThisAdventure;

            SkipButton.interactable = canSkip;
        }

        // Round Visual Playback

        private IEnumerator PlayRoundSequence(Battle.BattleRound round)
        {
            // Scale delay to always fit inside BattleManager.TurnDuration so EnemyAction is never cut off
            int subSteps = 0;
            if (round.PlayerPotionAction.Type != ActionType.None) subSteps++;
            if (round.PlayerAction.Type != ActionType.None) subSteps++;
            if (round.EnemyAction.Type != ActionType.None) subSteps++;

            float stepDelay = DelayBetweenActions;
            if (BattleManager != null && subSteps > 1)
            {
                float maxSafeDelay = (BattleManager.TurnDuration * 0.8f) / subSteps;
                stepDelay = Mathf.Min(DelayBetweenActions, maxSafeDelay);
            }

            // Player Potion Overlay (on Player)
            if (round.PlayerPotionAction.Type == ActionType.HealthPotion)
            {
                targetPlayerHPFill = SafeRatio(round.PlayerPotionAction.ActorHealthAfter, round.PlayerPotionAction.ActorMaxHealth);
                UpdateStatText(PlayerHealthText, round.PlayerPotionAction.ActorHealthAfter, round.PlayerPotionAction.ActorMaxHealth);
                SpawnFloatingNumber(PlayerImage, $"+{Mathf.RoundToInt((float)round.PlayerPotionAction.Amount)}", HealNumberColor);
                TriggerOverlay(onPlayer: true, triggerName: "HealthPotion", fallbackColor: new Color(0.2f, 1f, 0.3f, 0.7f), tintTarget: false);
                yield return new WaitForSeconds(stepDelay);
            }
            else if (round.PlayerPotionAction.Type == ActionType.ManaPotion)
            {
                targetPlayerMPFill = SafeRatio(round.PlayerPotionAction.ActorManaAfter, round.PlayerPotionAction.ActorMaxMana);
                UpdateStatText(PlayerManaText, round.PlayerPotionAction.ActorManaAfter, round.PlayerPotionAction.ActorMaxMana);
                SpawnFloatingNumber(PlayerImage, $"+{Mathf.RoundToInt((float)round.PlayerPotionAction.Amount)} MP", ManaNumberColor);
                TriggerOverlay(onPlayer: true, triggerName: "ManaPotion", fallbackColor: new Color(0.2f, 0.55f, 1f, 0.7f), tintTarget: false);
                yield return new WaitForSeconds(stepDelay);
            }

            // Player Attack Overlay (on Enemy)
            if (round.PlayerAction.Type != ActionType.None)
            {
                targetPlayerMPFill = SafeRatio(round.PlayerAction.ActorManaAfter, round.PlayerAction.ActorMaxMana);
                targetEnemyHPFill = SafeRatio(round.PlayerAction.TargetHealthAfter, round.PlayerAction.TargetMaxHealth);
                UpdateStatText(PlayerManaText, round.PlayerAction.ActorManaAfter, round.PlayerAction.ActorMaxMana);
                UpdateStatText(EnemyHealthText, round.PlayerAction.TargetHealthAfter, round.PlayerAction.TargetMaxHealth);
                SpawnFloatingNumber(EnemyImage, $"-{Mathf.RoundToInt((float)round.PlayerAction.Amount)}", DamageNumberColor);
                PlayAttackOverlay(round.PlayerAction, targetIsPlayer: false);
                if (round.PlayerAction.KilledTarget && EnemyImage != null)
                {
                    EnemyImage.color = new Color(1f, 0.3f, 0.3f, 0.35f);
                }

                if (round.EnemyAction.Type != ActionType.None)
                {
                    yield return new WaitForSeconds(stepDelay);
                }
            }

            // Enemy Attack Overlay (on Player)
            if (round.EnemyAction.Type != ActionType.None)
            {
                hasPendingEnemyAction = false;
                targetEnemyMPFill = SafeRatio(round.EnemyAction.ActorManaAfter, round.EnemyAction.ActorMaxMana);
                targetPlayerHPFill = SafeRatio(round.EnemyAction.TargetHealthAfter, round.EnemyAction.TargetMaxHealth);
                UpdateStatText(EnemyManaText, round.EnemyAction.ActorManaAfter, round.EnemyAction.ActorMaxMana);
                UpdateStatText(PlayerHealthText, round.EnemyAction.TargetHealthAfter, round.EnemyAction.TargetMaxHealth);
                SpawnFloatingNumber(PlayerImage, $"-{Mathf.RoundToInt((float)round.EnemyAction.Amount)}", DamageNumberColor);
                PlayAttackOverlay(round.EnemyAction, targetIsPlayer: true);
                if (round.EnemyAction.KilledTarget && PlayerImage != null)
                {
                    PlayerImage.color = new Color(1f, 0.3f, 0.3f, 0.35f);
                }
            }

            roundVisualRoutine = null;
        }

        private void PlayAttackOverlay(TurnAction action, bool targetIsPlayer)
        {
            if (action.Type == ActionType.PhysicalAttack)
            {
                TriggerOverlay(targetIsPlayer, "PhysicalHit", new Color(1f, 0.15f, 0.15f, 0.7f), tintTarget: true);
            }
            else if (action.Type == ActionType.MagicalAttack)
            {
                string trigger = action.HasSpell ? GetSpellTriggerName(action.SpellUsed) : "MagicalHit";
                Color spellColor = action.HasSpell ? GetSpellFallbackColor(action.SpellUsed) : new Color(0.75f, 0.3f, 1f, 0.7f);
                TriggerOverlay(targetIsPlayer, trigger, spellColor, tintTarget: true);
            }
        }

        private void TriggerOverlay(bool onPlayer, string triggerName, Color fallbackColor, bool tintTarget)
        {
            Image overlay = onPlayer ? PlayerAnimImage : EnemyAnimImage;
            Image targetSprite = onPlayer ? PlayerImage : EnemyImage;
            Animator animator = onPlayer ? playerAnim : enemyAnim;

            if (overlay == null) return;

            if (onPlayer)
            {
                if (playerOverlayRoutine != null) StopCoroutine(playerOverlayRoutine);
                playerOverlayRoutine = StartCoroutine(PlayOverlayRoutine(overlay, targetSprite, animator, triggerName, fallbackColor, tintTarget));
            }
            else
            {
                if (enemyOverlayRoutine != null) StopCoroutine(enemyOverlayRoutine);
                enemyOverlayRoutine = StartCoroutine(PlayOverlayRoutine(overlay, targetSprite, animator, triggerName, fallbackColor, tintTarget));
            }
        }

        private IEnumerator PlayOverlayRoutine(Image overlay, Image targetSprite, Animator animator, string triggerName, Color fallbackColor, bool tintTarget)
        {
            bool triggeredAnimator = TrySetAnimatorTrigger(animator, triggerName);

            overlay.enabled = true;
            overlay.color = triggeredAnimator ? Color.white : fallbackColor;

            Color originalTargetColor = targetSprite != null ? targetSprite.color : Color.white;
            if (tintTarget && targetSprite != null)
            {
                targetSprite.color = new Color(1f, 0.35f, 0.35f, originalTargetColor.a);
            }

            yield return new WaitForSeconds(FlashDuration);

            if (tintTarget && targetSprite != null && targetSprite.color.a > 0.5f)
            {
                targetSprite.color = Color.white;
            }

            SetOverlayVisible(overlay, false);
        }

        private bool TrySetAnimatorTrigger(Animator animator, string triggerName)
        {
            if (animator == null || animator.runtimeAnimatorController == null) return false;

            foreach (AnimatorControllerParameter param in animator.parameters)
            {
                if (param.type == AnimatorControllerParameterType.Trigger && param.name == triggerName)
                {
                    animator.SetTrigger(triggerName);
                    return true;
                }
            }

            return false;
        }

        private string GetSpellTriggerName(SpellName spell)
        {
            switch (spell)
            {
                case SpellName.Fireball:
                case SpellName.FireBlast:
                case SpellName.Meteor:
                    return "SpellFire";
                case SpellName.Frost:
                case SpellName.IceBlast:
                case SpellName.Freeze:
                    return "SpellIce";
                case SpellName.Zap:
                case SpellName.Shock:
                case SpellName.Electrocute:
                    return "SpellElectric";
                case SpellName.Disintigrate:
                    return "SpellDisintigrate";
                case SpellName.ShadowBall:
                    return "SpellShadow";
                default:
                    return "SpellMM";
            }
        }

        private Color GetSpellFallbackColor(SpellName spell)
        {
            switch (spell)
            {
                case SpellName.Fireball:
                case SpellName.FireBlast:
                case SpellName.Meteor:
                    return new Color(1f, 0.45f, 0.1f, 0.75f); // Flame: orange
                case SpellName.Frost:
                case SpellName.IceBlast:
                case SpellName.Freeze:
                    return new Color(0.3f, 0.85f, 1f, 0.75f); // Ice: cyan
                case SpellName.Zap:
                case SpellName.Shock:
                case SpellName.Electrocute:
                    return new Color(1f, 0.95f, 0.2f, 0.75f); // Lightning: yellow
                default:
                    return new Color(0.7f, 0.3f, 1f, 0.75f);  // Arcane: purple
            }
        }

        private void SpawnFloatingNumber(Image targetImage, string text, Color color)
        {
            if (FloatingNumberPrefab == null || targetImage == null) return;

            FloatingBattleText instance = Instantiate(FloatingNumberPrefab, targetImage.rectTransform);
            RectTransform rt = instance.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.anchoredPosition = FloatingNumberOffset;
            }
            instance.Initialize(text, color);
        }

        private float SafeRatio(double current, double max)
        {
            if (max <= 0.0) return 0f;
            return Mathf.Clamp01((float)(current / max));
        }

        private void SetBarImmediate(Image bar, ref float targetFill, float value)
        {
            targetFill = Mathf.Clamp01(value);
            if (bar != null)
            {
                bar.fillAmount = targetFill;
            }
        }

        private void UpdateStatText(TMP_Text label, double current, double max)
        {
            if (label == null) return;
            label.text = $"{Mathf.RoundToInt((float)current)}/{Mathf.RoundToInt((float)max)}";
        }

        private void LerpBar(Image bar, float targetFill, float step)
        {
            if (bar == null) return;
            bar.fillAmount = Mathf.MoveTowards(bar.fillAmount, targetFill, step);
        }

        private void SetOverlayVisible(Image overlay, bool visible)
        {
            if (overlay == null) return;
            overlay.enabled = visible;
        }

        private Image FindImageByTag(string tagName)
        {
            GameObject obj = GameObject.FindWithTag(tagName);
            return obj != null ? obj.GetComponent<Image>() : null;
        }
    }
}
