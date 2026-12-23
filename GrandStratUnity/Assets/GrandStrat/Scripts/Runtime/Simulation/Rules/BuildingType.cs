using System;
using UnityEngine;

namespace GrandStrat.Simulation
{
    /// <summary>What a building changes, for its province or for the country that holds it.</summary>
    public enum EffectKind
    {
        /// <summary>Percent added to the province's output, of what it started with.</summary>
        Output,

        /// <summary>Percent added to the men the province gives its country.</summary>
        Manpower,

        /// <summary>Percent faster that anything else is built in the province.</summary>
        BuildSpeed,

        /// <summary>How hard the province is to take.</summary>
        Defence,

        /// <summary>Research points a month.</summary>
        Research,

        /// <summary>Research points a month for every $100 billion the province produced at the start. It counts as research.</summary>
        ResearchPerOutput,

        /// <summary>Land units the country can keep in the field.</summary>
        ArmyCapacity,

        /// <summary>Ships the country can keep at sea.</summary>
        NavalCapacity,

        /// <summary>Air wings the country can keep flying.</summary>
        AirCapacity,

        /// <summary>Percent added to what the province yields of every resource found in it.</summary>
        Extraction,
    }

    /// <summary>One thing a building does, for each level of it.</summary>
    [Serializable]
    public struct BuildingEffect
    {
        public EffectKind kind;
        public double amount;

        public BuildingEffect(EffectKind kind, double amount)
        {
            this.kind = kind;
            this.amount = amount;
        }
    }

    /// <summary>
    /// A kind of building a country can put up in a province it holds: a rail network, a naval base.
    /// Most can be built more than once in the same province, as levels, each costing more than the last.
    /// </summary>
    [Serializable]
    public sealed class BuildingType
    {
        [Tooltip("What saved games and code call this building. It never changes, and no two are alike.")]
        public string id;
        public string name;
        public Branch branch;
        [TextArea] public string description;

        [Tooltip("The id of the technology a country needs before it can build this. Empty if anyone can.")]
        public string technology;

        [Tooltip("What the first level costs wherever it is built, in millions of dollars.")]
        [Min(0)] public double cost;

        [Tooltip("What the first level costs on top of that, as a share of the yearly output the province started with. This is what makes a power grid for a rich province cost more than one for a poor province.")]
        [Min(0)] public double costShare;

        [Tooltip("How many months the first level takes to build. Each level costs and takes as much again as the first: the second twice, the third three times.")]
        [Min(1)] public int months = 12;

        [Tooltip("How many levels a province can have.")]
        [Min(1)] public int maxLevel = 1;

        [Tooltip("How many a country can have in all, counting ones still being built. Zero for no limit.")]
        [Min(0)] public int countryLimit;

        [Tooltip("Whether it can only be built in a province with a coast.")]
        public bool coastal;

        [Tooltip("What each level does.")]
        public BuildingEffect[] effects = Array.Empty<BuildingEffect>();
    }
}
