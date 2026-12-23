namespace GrandStrat.Simulation
{
    /// <summary>Where a unit is in its life.</summary>
    public enum UnitStatus
    {
        /// <summary>Raised and paid for, but not ready yet. It costs nothing more until it is.</summary>
        Training,

        /// <summary>Under arms, and paid in full each month to stay ready.</summary>
        Active,

        /// <summary>Its men sent home: it costs a fraction of its upkeep and is worth a fraction of its power.</summary>
        OnLeave,

        /// <summary>Gone. Nothing more can be done with it.</summary>
        Disbanded,
    }

    /// <summary>
    /// One division, squadron or wing. <see cref="Forces"/> makes them and is the only thing that
    /// changes them; everything else just reads.
    /// </summary>
    public sealed class MilitaryUnit
    {
        internal MilitaryUnit(int id, int type, int country, int province, int number, int months)
        {
            Id = id;
            Type = type;
            Country = country;
            Province = province;
            Number = number;
            MonthsLeft = months;
            Status = UnitStatus.Training;
        }

        /// <summary>Tells this unit from every other, for as long as the game lasts.</summary>
        public int Id { get; }

        /// <summary>What kind of unit it is: its place in the rules' list of units.</summary>
        public int Type { get; }

        /// <summary>The country it belongs to.</summary>
        public int Country { get; }

        /// <summary>The province it is stationed in.</summary>
        public int Province { get; internal set; }

        /// <summary>Its number among its country's units of the same kind: the 3 of the 3rd Infantry Division.</summary>
        public int Number { get; }

        public UnitStatus Status { get; internal set; }

        /// <summary>How fit it is to fight, from 0 to 1. Its power is this share of what its kind can do.</summary>
        public double Readiness { get; internal set; }

        /// <summary>How many more months it has to train.</summary>
        public int MonthsLeft { get; internal set; }

        /// <summary>The front it is on, or null while it is nobody's but its country's.</summary>
        public Front Front { get; internal set; }

        /// <summary>The province its front wants it in, or -1 when it is on no front.</summary>
        public int Station { get; internal set; } = -1;

        /// <summary>The province it is marching to, or -1 when it is standing still.</summary>
        public int Destination { get; internal set; } = -1;

        /// <summary>How many more days until it reaches the next province on its way.</summary>
        public int DaysToNextProvince { get; internal set; }

        /// <summary>True on a day it attacked or was attacked.</summary>
        public bool Fighting { get; internal set; }

        public bool IsMarching => Destination >= 0;

        // The provinces still ahead of it on its march, and how far along them it is.
        internal System.Collections.Generic.List<int> path;
        internal int pathAt;

        public bool IsTraining => Status == UnitStatus.Training;
        public bool IsOnLeave => Status == UnitStatus.OnLeave;
    }
}
