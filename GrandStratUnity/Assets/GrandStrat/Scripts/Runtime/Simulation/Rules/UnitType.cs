using System;
using UnityEngine;

namespace GrandStrat.Simulation
{
    /// <summary>The three armed services. Each has its own units, and its own bases to keep them at.</summary>
    public enum Service
    {
        Army,
        Navy,
        AirForce,
    }

    /// <summary>
    /// A kind of military unit a country can raise: an infantry division, a carrier group.
    ///
    /// A unit costs its equipment and its men's pay. Equipment costs the same everywhere. Pay follows
    /// what the country produces per head, so a rich country's soldiers cost it more than a poor
    /// country's cost theirs.
    /// </summary>
    [Serializable]
    public sealed class UnitType
    {
        [Tooltip("What saved games and code call this unit. It never changes, and no two are alike.")]
        public string id;
        public string name;
        public Service service;
        [TextArea] public string description;

        [Tooltip("The id of the technology a country needs before it can raise this. Empty if anyone can.")]
        public string technology;

        [Tooltip("How many men it takes from the country's manpower. They are paid while they train and every month after.")]
        [Min(0)] public int men = 10000;

        [Tooltip("What its equipment and first supplies cost, in millions of dollars. The men's pay while they train is added to this to make the price of raising it.")]
        [Min(0)] public double cost;

        [Tooltip("What it costs each month to keep its equipment running, in millions of dollars, on top of its men's pay.")]
        [Min(0)] public double upkeep;

        [Tooltip("How many months it trains before it is ready.")]
        [Min(1)] public int months = 6;

        [Tooltip("How hard it fights when it is fully ready.")]
        [Min(0)] public double power = 10;

        [Tooltip("Whether it can only be raised in a province with a coast.")]
        public bool coastal;
    }
}
