using System.Collections;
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

        [Header("UI Images (Auto-found by Tag if left empty)")]
        [SerializeField]
        private Image PlayerImage;
        [SerializeField]
        private Image PlayerAnimImage;
        [SerializeField]
        private Image EnemyImage;
        [SerializeField]
        private Image EnemyAnimImage;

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

            BattleManager.OnStageStarted += HandleStageStarted;
            BattleManager.OnEnemyVisualChanged += HandleEnemyVisualChanged;
            BattleManager.OnRoundPlayed += HandleRoundPlayed;
            BattleManager.OnAdventureEnded += HandleAdventureEnded;
        }

        void OnDisable()
        {
            if (BattleManager == null) return;

            BattleManager.OnStageStarted -= HandleStageStarted;
            BattleManager.OnEnemyVisualChanged -= HandleEnemyVisualChanged;
            BattleManager.OnRoundPlayed -= HandleRoundPlayed;
            BattleManager.OnAdventureEnded -= HandleAdventureEnded;
        }

        void Start()
        {
            RefreshPlayerSprite();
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

        // --- Event Handlers ---

        private void HandleStageStarted(int stageNumber)
        {
            RefreshPlayerSprite();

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
            if (EnemyImage == null) return;

            if (enemyIcon != null)
            {
                EnemyImage.sprite = enemyIcon;
            }

            EnemyImage.enabled = true;
            EnemyImage.color = Color.white;
        }

        private void HandleRoundPlayed(Battle.BattleRound round)
        {
            if (roundVisualRoutine != null)
            {
                StopCoroutine(roundVisualRoutine);
            }

            roundVisualRoutine = StartCoroutine(PlayRoundSequence(round));
        }

        private void HandleAdventureEnded(AdventureSummary summary)
        {
            SetOverlayVisible(PlayerAnimImage, false);
            SetOverlayVisible(EnemyAnimImage, false);
        }

        // --- Round Visual Playback ---

        private IEnumerator PlayRoundSequence(Battle.BattleRound round)
        {
            // 1. Player Potion Overlay (on Player)
            if (round.PlayerPotionAction.Type == ActionType.HealthPotion)
            {
                TriggerOverlay(onPlayer: true, triggerName: "HealthPotion", fallbackColor: new Color(0.2f, 1f, 0.3f, 0.7f), tintTarget: false);
                yield return new WaitForSeconds(DelayBetweenActions);
            }
            else if (round.PlayerPotionAction.Type == ActionType.ManaPotion)
            {
                TriggerOverlay(onPlayer: true, triggerName: "ManaPotion", fallbackColor: new Color(0.2f, 0.55f, 1f, 0.7f), tintTarget: false);
                yield return new WaitForSeconds(DelayBetweenActions);
            }

            // 2. Player Attack Overlay (on Enemy)
            if (round.PlayerAction.Type != ActionType.None)
            {
                PlayAttackOverlay(round.PlayerAction, targetIsPlayer: false);
                if (round.PlayerAction.KilledTarget && EnemyImage != null)
                {
                    EnemyImage.color = new Color(1f, 0.3f, 0.3f, 0.35f);
                }

                yield return new WaitForSeconds(DelayBetweenActions);
            }

            // 3. Enemy Attack Overlay (on Player)
            if (round.EnemyAction.Type != ActionType.None)
            {
                PlayAttackOverlay(round.EnemyAction, targetIsPlayer: true);
                if (round.EnemyAction.KilledTarget && PlayerImage != null)
                {
                    PlayerImage.color = new Color(1f, 0.3f, 0.3f, 0.35f);
                }
            }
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
                    return new Color(1f, 0.45f, 0.1f, 0.75f); // Flame orange
                case SpellName.Frost:
                case SpellName.IceBlast:
                case SpellName.Freeze:
                    return new Color(0.3f, 0.85f, 1f, 0.75f); // Ice cyan
                case SpellName.Zap:
                case SpellName.Shock:
                case SpellName.Electrocute:
                    return new Color(1f, 0.95f, 0.2f, 0.75f); // Lightning yellow
                default:
                    return new Color(0.7f, 0.3f, 1f, 0.75f);  // Arcane purple
            }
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
