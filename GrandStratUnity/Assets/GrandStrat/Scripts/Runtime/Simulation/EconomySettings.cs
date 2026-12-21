using System;
using UnityEngine;

namespace GrandStrat.Simulation
{
    /// <summary>The numbers the economy runs on. Money is in millions of US dollars throughout.</summary>
    [Serializable]
    public sealed class EconomySettings
    {
        [Tooltip("The share of its provinces' yearly output that a state takes in to spend. Three percent is about what the world's larger powers spend on their armed forces.")]
        public double budgetShare = 0.03;

        [Tooltip("How much of an occupied province's output reaches its occupier, next to a province of its own.")]
        public double occupiedYield = 0.5;

        [Tooltip("The share of a country's own people who can be called up.")]
        public double manpowerShare = 0.015;

        [Tooltip("How many months it takes for manpower to recover from nothing to its full number.")]
        public int manpowerRecoveryMonths = 24;

        [Tooltip("How many months of income every country has in hand on the first day.")]
        public int startingTreasuryMonths = 12;

        [Header("Research")]
        [Tooltip("Research points every country with land makes each month, however small it is.")]
        public double researchBase = 1;

        [Tooltip("Research points a month for the square root of a country's yearly output in billions of dollars. The root is what keeps the largest economies from finishing everything in a year: four times the output is twice the research.")]
        public double researchPerRootBillion = 0.5;

        [Tooltip("How many months of research a country with no project can save up for its next one.")]
        public int researchBankMonths = 12;

        [Tooltip("How many months of research every country has behind it on the first day. It is spent on technologies in the order they are listed, so the richest countries start well into the tree.")]
        public int headStartMonths = 36;
    }
}
