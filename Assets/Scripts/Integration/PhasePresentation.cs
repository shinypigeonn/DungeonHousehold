using UnityEngine;
using DungeonHousehold.Loop;
using DungeonHousehold.Loop.Data;
using DungeonHousehold.Loop.Interfaces;

namespace DungeonHousehold.Integration
{
    /// <summary>
    /// Switches what is on screen with the loop's phase: the home (hero, objects, home HUD) while planning / resting,
    /// the battle presentation (AutoBattlerRoot) while the expedition plays out. This is the "phase manager" glue:
    /// the loop enters DungeonRun BEFORE the BattleManager starts, so the BattleUI is already listening when playback begins.
    /// Other UI (shop, inventory ...) is left alone.
    /// </summary>
    public class PhasePresentation : MonoBehaviour
    {
        private IGamePhaseSource coordinator;
        [Tooltip("Visible while planning / resting (home root, home HUD ...).")]
        [SerializeField] private GameObject[] homeObjects;
        [Tooltip("Visible while the expedition plays (the AutoBattler root / battle UI).")]
        [SerializeField] private GameObject[] battleObjects;

        private void Awake()
        {
            if (coordinator == null) coordinator = DungeonHousehold.Loop.SceneServices.Find<IGamePhaseSource>();
        }

        private void OnEnable()
        {
            if (coordinator != null) coordinator.OnPhaseChanged += Apply;
        }

        private void Start()
        {
            if (coordinator != null) Apply(coordinator.CurrentPhase);
        }

        private void OnDisable()
        {
            if (coordinator != null) coordinator.OnPhaseChanged -= Apply;
        }

        private void Apply(GamePhase phase)
        {
            bool battle = phase == GamePhase.DungeonRun || phase == GamePhase.ExpeditionPayout;
            SetActive(homeObjects, !battle);
            SetActive(battleObjects, battle);
        }

        private static void SetActive(GameObject[] objects, bool active)
        {
            if (objects == null) return;
            for (int i = 0; i < objects.Length; i++)
            {
                if (objects[i] != null && objects[i].activeSelf != active) objects[i].SetActive(active);
            }
        }
    }
}
