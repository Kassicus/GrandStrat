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

        [Header("Forces")]
        [Tooltip("What a soldier costs a year, pay and keep together, as a multiple of what the country produces per head. Tying pay to output is what lets a poor country with many people keep a large army, and makes a rich country's soldiers dear.")]
        public double soldierPay = 3;

        [Tooltip("How many army units every country can keep without a single army base.")]
        public double armyCapacity = 4;

        [Tooltip("The share of its upkeep a unit costs while it is on leave.")]
        public double leaveUpkeep = 0.3;

        [Tooltip("The readiness a unit on leave runs down to. Lower than the share of upkeep it still costs, so leave saves money but never buys cheap strength.")]
        public double leaveReadiness = 0.25;

        [Tooltip("How much readiness a unit wins back in a month once it is paid in full again.")]
        public double readinessGain = 0.1;

        [Tooltip("How much readiness a unit loses in a month on leave or unpaid. More than it wins back, so a month's saving costs more than a month to undo.")]
        public double readinessLoss = 0.15;

        [Tooltip("However long a unit goes unpaid, its readiness never falls below this.")]
        public double lowestReadiness = 0.1;
    }
}
