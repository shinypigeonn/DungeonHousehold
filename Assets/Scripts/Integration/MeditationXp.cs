using UnityEngine;
using DungeonHousehold.Loop;
using DungeonHousehold.Loop.Interfaces;

namespace DungeonHousehold.Integration
{
    /// <summary>
    /// The home sim shows "meditating (gains XP)" whenever the hero has nothing better to do, but nothing ever paid that XP out.
    /// This pays it: while the hero meditates at home (not away on an expedition) it earns a small trickle of XP through the stats
    /// system, so the level, the XP bar and the character sheet all move. It is deliberately slow and stops at a level cap, so it
    /// is a reward for idle time, never a replacement for the dungeon.
    /// </summary>
    public class MeditationXp : MonoBehaviour
    {
        private IGamePhaseSource coordinator;
        private IHeroStatsLink statsLink;
        [SerializeField] private HeroSim heroSim;

        [Tooltip("XP per real second of meditation.")]
        [SerializeField, Min(0f)] private float xpPerSecond = 0.35f;
        [Tooltip("Meditating stops giving XP from this level on (the dungeon takes over).")]
        [SerializeField, Min(1)] private int levelCap = 4;

        private float carry;

        private void Awake()
        {
            if (heroSim == null) heroSim = FindAnyObjectByType<HeroSim>();
            if (statsLink == null) statsLink = DungeonHousehold.Loop.SceneServices.Find<IHeroStatsLink>();
            if (coordinator == null) coordinator = DungeonHousehold.Loop.SceneServices.Find<IGamePhaseSource>();
        }

        private void Update()
        {
            if (heroSim == null || statsLink == null || statsLink.Locked) return;
            if (coordinator != null && !coordinator.CanAct) return;
            string action = heroSim.CurrentAction;
            if (string.IsNullOrEmpty(action) || !action.StartsWith("meditating")) return;
            if (statsLink.Level >= levelCap) return;

            carry += xpPerSecond * Time.deltaTime;
            if (carry < 1f) return;
            int whole = Mathf.FloorToInt(carry);
            carry -= whole;
            statsLink.AddExperience(whole);
        }
    }
}
