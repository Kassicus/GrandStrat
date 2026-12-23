using System;
using UnityEngine;

namespace GrandStrat.Simulation
{
    /// <summary>What a country loses when it goes short of a resource.</summary>
    public enum ShortageEffect
    {
        /// <summary>It takes in less money.</summary>
        Income,

        /// <summary>Its units can't be kept ready.</summary>
        Readiness,

        /// <summary>Everything it builds goes up more slowly.</summary>
        BuildSpeed,

        /// <summary>Its research slows down.</summary>
        Research,
    }

    /// <summary>
    /// Something countries dig up, grow or pump, need every month, and trade: grain, oil. How much a
    /// country needs follows its people, its output and the machines its forces run.
    /// </summary>
    [Serializable]
    public sealed class ResourceType
    {
        [Tooltip("What saved games and code call this resource. It never changes, and no two are alike.")]
        public string id;
        public string name;
        [TextArea] public string description;
        [Tooltip("The colour of its routes and deposits on the map, and of its mark in lists.")]
        public Color32 color = new Color32(255, 255, 255, 255);

        [Header("What it sells for")]
        [Tooltip("What one unit costs, in millions of dollars, while the world makes as much more than it needs as it did at the start. Shipping is extra.")]
        public double price = 1;

        [Header("What a country needs each month")]
        [Tooltip("Units for every million people.")]
        public double perMillionPeople;
        [Tooltip("Units for every billion dollars of yearly output.")]
        public double perBillionOutput;
        [Tooltip("Units for every million dollars a month its units' equipment costs to run. Men's pay doesn't count.")]
        public double perUpkeepMillion;

        [Header("Going short")]
        public ShortageEffect effect;
        [Tooltip("How much of that is lost by a country with none of what it needs, from 0 to 1. A country with half of what it needs loses half as much.")]
        [Range(0f, 1f)] public double penalty = 0.5;

        [Header("Where it comes from")]
        [Tooltip("How much of it the world makes at the start, as a multiple of what the world needs.")]
        public double abundance = 1.1;
        [Tooltip("The share of the world's supply that is made wherever people live, rather than in the places listed as deposits.")]
        [Range(0f, 1f)] public double spread;

        /// <summary>What a country with this many people, this yearly output and this monthly bill for its units' equipment needs each month.</summary>
        public double NeedOf(double people, double outputMillions, double upkeepMillions = 0)
        {
            double need = Math.Max(0, perMillionPeople) * Math.Max(0, people) / 1e6
                + Math.Max(0, perBillionOutput) * Math.Max(0, outputMillions) / 1e3
                + Math.Max(0, perUpkeepMillion) * Math.Max(0, upkeepMillions);
            return need;
        }
    }

    /// <summary>
    /// Where a resource is found: a country, and how much of the world's supply it has. The
    /// provinces can be named; otherwise it is spread over the whole country by area.
    /// </summary>
    [Serializable]
    public sealed class Deposit
    {
        [Tooltip("The id of the resource.")]
        public string resource;
        [Tooltip("The id of the country it lies in at the start.")]
        public string country;
        [Tooltip("How much there is, next to the other deposits of the same resource.")]
        public double share = 1;
        [Tooltip("The names of the provinces it lies in. Left empty, it is spread over the whole country.")]
        public string[] provinces = Array.Empty<string>();
    }
}
