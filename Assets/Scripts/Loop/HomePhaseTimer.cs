using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Loop.Data;

namespace DungeonHousehold.Loop
{
    /// <summary>
    /// The home phase's day timer. While the loop waits for the player (planning) a day counts down; when it runs out a day passes
    /// (upkeep is paid) and the advisor re-evaluates. This is the time pressure of the resource loop:
    /// every day at home costs upkeep, so planning forever is not free.
    ///
    /// It only talks to the loop through GameLoopCoordinator.NotifyHomeTimerElapsed(), so a different clock (for example one that
    /// follows the home simulation's time of day) can replace it by calling the same method.
    /// </summary>
    public class HomePhaseTimer : MonoBehaviour
    {
        public enum TimeUpAction
        {
            EndDay,            // a day passes, the player stays at home
            SendOutIfAdvised   // like EndDay, but if the advisor's top choice is to embark, the hero is sent out
        }

        [SerializeField] private GameLoopCoordinator coordinator;
        [SerializeField, Min(10f)] private float dayLengthSeconds = 120f;
        [SerializeField] private TimeUpAction onTimeUp = TimeUpAction.EndDay;
        [SerializeField] private bool paused;
        [Tooltip("While the hero sleeps in its bed the day clock runs this many times faster: a night's sleep skips a good part of the day " +
                 "in a few seconds. 1 = sleeping does not skip time.")]
        [SerializeField, Min(1f)] private float sleepClockSpeed = 12f;

        public float RemainingSeconds { get; private set; }
        public float DayLengthSeconds => dayLengthSeconds;
        public bool Paused { get => paused; set => paused = value; }
        /// <summary>True while the hero sleeps and the day clock is skipping ahead.</summary>
        public bool SleepSkipping => sim != null && sleepClockSpeed > 1f && sim.IsSleeping && coordinator != null && coordinator.CanAct;

        private SimController sim;

        private void Awake()
        {
            if (coordinator == null) coordinator = FindAnyObjectByType<GameLoopCoordinator>();
            if (sim == null) sim = FindAnyObjectByType<SimController>(FindObjectsInactive.Include);
            RemainingSeconds = dayLengthSeconds;
        }

        private void OnEnable()
        {
            if (coordinator != null) coordinator.OnPhaseChanged += HandlePhaseChanged;
        }

        private void OnDisable()
        {
            if (coordinator != null) coordinator.OnPhaseChanged -= HandlePhaseChanged;
        }

        /// <summary>A new day starts whenever the player is back at the planning stage.</summary>
        private void HandlePhaseChanged(GamePhase phase)
        {
            if (phase == GamePhase.ExpeditionPlanning) RemainingSeconds = dayLengthSeconds;
        }

        private void Update()
        {
            if (coordinator == null || paused || coordinator.AutomationSuspended || !coordinator.CanAct) return;

            RemainingSeconds -= Time.deltaTime * (SleepSkipping ? sleepClockSpeed : 1f);
            if (RemainingSeconds > 0f) return;

            RemainingSeconds = dayLengthSeconds;

            bool sendOut = onTimeUp == TimeUpAction.SendOutIfAdvised &&
                           coordinator.LatestAdvisorReport?.bestAction?.commandId == LoopCommandIds.Embark;

            if (sendOut) coordinator.ExecuteRecommendedAction(out _);
            else coordinator.NotifyHomeTimerElapsed();
        }
    }
}
