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

        [Tooltip("How many army units every country can keep without a single army base, however few its people.")]
        public double armyCapacity = 4;

        [Tooltip("Army units a country can keep for the square root of its own people in millions, on top of the above. The root is what keeps the largest countries' armies within reach of the rest: four times the people is twice the room.")]
        public double armyCapacityPerRootMillion = 1.5;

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

        [Header("Trade")]
        [Tooltip("How much dearer a resource is for every 10,000 kilometres between seller and buyer: 0.4 adds two fifths to the price.")]
        public double shippingPer10000Km = 0.4;
        [Tooltip("How sharply prices answer to the world making less, or more, than it did at the start. At 2, a world that makes a tenth less pays about a quarter more. At 0 prices never move.")]
        public double priceElasticity = 2;
        [Tooltip("However much of something the world makes, its price never falls below this share of what it was at the start.")]
        public double lowestPrice = 0.5;
        [Tooltip("However short the world runs of something, its price never rises above this many times what it was at the start.")]
        public double highestPrice = 4;
        [Tooltip("A trade route that has carried nothing for this many months is closed by the ministers of the country that buys through it.")]
        public int idleRouteMonths = 3;

        [Header("War")]
        [Tooltip("The share of a month's income a country spends on the upkeep of the army it starts the game with.")]
        public double standingArmyBudget = 0.5;

        [Tooltip("How far a unit moves in a day through its own country, in kilometres. A move from one province to the next takes the distance between them at this pace, and never less than a day.")]
        public double marchKmPerDay = 250;

        [Tooltip("The power every province defends itself with, whether or not a unit stands in it. An infantry division is worth 10.")]
        public double provinceGarrison = 3;

        [Tooltip("How much each point of defence from fortifications adds to what defends a province: 0.25 makes three levels of fortifications worth three quarters as much again.")]
        public double defencePerPoint = 0.25;

        [Tooltip("The share of a province an attack takes in a day when nothing stands against it. An attack that is only a little the stronger takes far less.")]
        public double advanceRate = 0.25;

        [Tooltip("The readiness a unit loses in a day of fighting an enemy as strong as its own side. The stronger side loses less and the weaker more.")]
        public double battleWear = 0.02;

        [Tooltip("A unit whose readiness is below this defends but does not attack.")]
        public double attackReadiness = 0.3;

        [Tooltip("The share of a unit's men who have to be replaced from the country's manpower when it loses all its readiness in battle.")]
        public double casualtyShare = 0.3;

        [Tooltip("A country the player doesn't run attacks when its front is this many times as strong as the army units standing just across its line, and holds otherwise. A border nobody stands on is attacked.")]
        public double aiAttackAdvantage = 1.25;
    }
}
