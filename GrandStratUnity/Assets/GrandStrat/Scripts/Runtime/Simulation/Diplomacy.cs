using System;
using System.Collections.Generic;

namespace GrandStrat.Simulation
{
    /// <summary>
    /// Who is at war with whom. A war is between two countries and has no sides beyond them: each
    /// is simply the other's enemy until they make peace.
    /// </summary>
    public sealed class Diplomacy
    {
        readonly int countryCount;
        readonly List<int>[] enemies;   // per country, in ascending order
        int wars;

        public Diplomacy(int countryCount)
        {
            this.countryCount = Math.Max(0, countryCount);
            enemies = new List<int>[this.countryCount];
            for (int c = 0; c < enemies.Length; c++) enemies[c] = new List<int>();
        }

        /// <summary>Goes up whenever a war begins or ends.</summary>
        public int Version { get; private set; }

        /// <summary>True while any two countries are at war.</summary>
        public bool AnyWar => wars > 0;

        /// <summary>Raised when a war begins: the country that declared it, then the one it was declared on.</summary>
        public event Action<int, int> WarDeclared;

        /// <summary>Raised when two countries make peace: the one that asked, then the other.</summary>
        public event Action<int, int> PeaceMade;

        public bool AtWar(int a, int b)
        {
            return IsCountry(a) && IsCountry(b) && enemies[a].BinarySearch(b) >= 0;
        }

        /// <summary>Whether a country is at war with anyone.</summary>
        public bool AtWar(int country)
        {
            return IsCountry(country) && enemies[country].Count > 0;
        }

        /// <summary>The countries a country is at war with, in ascending order.</summary>
        public IReadOnlyList<int> EnemiesOf(int country)
        {
            return IsCountry(country) ? enemies[country] : (IReadOnlyList<int>)Array.Empty<int>();
        }

        /// <summary>Begins a war. Returns false if the two are at war already, or are not two countries.</summary>
        public bool DeclareWar(int attacker, int defender)
        {
            if (!IsCountry(attacker) || !IsCountry(defender) || attacker == defender || AtWar(attacker, defender)) return false;

            Add(enemies[attacker], defender);
            Add(enemies[defender], attacker);
            wars++;
            Version++;
            WarDeclared?.Invoke(attacker, defender);
            return true;
        }

        /// <summary>Ends a war, with everything left as it stands. Returns false if the two were not at war.</summary>
        public bool MakePeace(int a, int b)
        {
            if (!AtWar(a, b)) return false;

            enemies[a].Remove(b);
            enemies[b].Remove(a);
            wars--;
            Version++;
            PeaceMade?.Invoke(a, b);
            return true;
        }

        bool IsCountry(int country) => country >= 0 && country < countryCount;

        static void Add(List<int> sorted, int value)
        {
            int at = sorted.BinarySearch(value);
            if (at < 0) sorted.Insert(~at, value);
        }
    }
}
