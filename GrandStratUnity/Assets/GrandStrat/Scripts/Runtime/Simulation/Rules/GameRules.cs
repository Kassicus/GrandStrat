using System.Collections.Generic;
using UnityEngine;

namespace GrandStrat.Simulation
{
    /// <summary>
    /// The technologies, buildings and units of a game, as an asset that can be edited in the Inspector.
    /// A new one starts out as a copy of <see cref="DefaultRules"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "GrandStrat/Game Rules", fileName = "GameRules")]
    public sealed class GameRules : ScriptableObject
    {
        [SerializeField] RuleSet rules = new RuleSet();

        public RuleSet Rules => rules;

        /// <summary>Throws away whatever is here and puts the game's own rules in its place.</summary>
        [ContextMenu("Reset to the game's own rules")]
        public void ResetToDefaults()
        {
            rules = DefaultRules.Create();
        }

        void Reset()
        {
            ResetToDefaults();
        }

        void OnValidate()
        {
            if (rules == null) return;

            List<string> problems = rules.Validate();
            if (problems.Count > 0) Debug.LogWarning($"{name}: {string.Join(" ", problems)}", this);
        }
    }
}
