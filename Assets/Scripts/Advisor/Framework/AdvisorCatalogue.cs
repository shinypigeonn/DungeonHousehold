using System.Collections.Generic;
using UnityEngine;

namespace DungeonHousehold.Advisor.Framework
{
    /// <summary>The library of actions the advisor can choose from, as a reusable asset.</summary>
    [CreateAssetMenu(fileName = "AdvisorCatalogue", menuName = "Advisor/Catalogue")]
    public class AdvisorCatalogue : ScriptableObject
    {
        [SerializeField] private List<AdvisorAction> actions = new List<AdvisorAction>();
        public IReadOnlyList<AdvisorAction> Actions => actions;
    }
}
