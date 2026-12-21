using System;
using UnityEngine;

namespace GrandStrat.Simulation
{
    /// <summary>The two sides of what a country can research and build.</summary>
    public enum Branch
    {
        Civil,
        Military,
    }

    /// <summary>
    /// Something a country can research. A technology does nothing by itself: it is what lets a country
    /// put up the buildings that name it, and research the technologies that build on it.
    /// </summary>
    [Serializable]
    public sealed class Technology
    {
        [Tooltip("What buildings and other technologies call this one. It never changes, and no two are alike.")]
        public string id;
        public string name;
        public Branch branch;

        [Tooltip("How far along the tree this is, from 1. A technology can only build on ones of a lower tier.")]
        [Min(1)] public int tier = 1;

        [Tooltip("How many research points it takes.")]
        [Min(1)] public double cost = 100;

        [Tooltip("The ids of the technologies that must be researched first.")]
        public string[] requires = Array.Empty<string>();

        [TextArea] public string description;
    }
}
