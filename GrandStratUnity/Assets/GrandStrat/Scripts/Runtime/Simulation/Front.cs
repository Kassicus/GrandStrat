using System.Collections.Generic;

namespace GrandStrat.Simulation
{
    /// <summary>What a front has been told to do.</summary>
    public enum FrontOrder
    {
        /// <summary>Stay on the line and defend it.</summary>
        Hold,

        /// <summary>Attack whatever enemy land the line touches, and follow the border as it moves.</summary>
        Advance,

        /// <summary>Attack towards a second line drawn in enemy land, and hold once it is reached.</summary>
        AdvanceToLine,
    }

    /// <summary>
    /// A line drawn across a country's provinces, the units put on it, and what they have been told
    /// to do. <see cref="Fronts"/> makes fronts and is the only thing that changes them.
    /// </summary>
    public sealed class Front
    {
        internal readonly List<int> line = new List<int>();
        internal readonly List<int> objective = new List<int>();
        internal readonly List<MilitaryUnit> units = new List<MilitaryUnit>();

        // How many provinces each province is from the objective, or null when there is none.
        internal int[] distance;

        // Set when the line, the units or the order has changed and the units need placing again.
        internal bool stale = true;

        internal Front(int id, int country)
        {
            Id = id;
            Country = country;
        }

        /// <summary>Tells this front from every other, for as long as the game lasts.</summary>
        public int Id { get; }

        /// <summary>The country it belongs to.</summary>
        public int Country { get; }

        public string Name { get; internal set; }

        public FrontOrder Order { get; internal set; }

        /// <summary>The provinces the line runs through, in the order it was drawn. Its country holds them all.</summary>
        public IReadOnlyList<int> Line => line;

        /// <summary>The line it is advancing to. Empty unless its order is <see cref="FrontOrder.AdvanceToLine"/>.</summary>
        public IReadOnlyList<int> Objective => objective;

        /// <summary>The units on it.</summary>
        public IReadOnlyList<MilitaryUnit> Units => units;

        /// <summary>True once it has been dissolved. Nothing more can be done with it.</summary>
        public bool IsDissolved { get; internal set; }

        /// <summary>Goes up whenever its line, its objective, its order or its units change.</summary>
        public int Version { get; internal set; }
    }
}
