using System;

namespace GrandStrat.Simulation
{
    /// <summary>
    /// The game's calendar: what day it is, and how fast the days go by. The clock starts paused.
    /// Everything that happens over time hangs off <see cref="DayPassed"/> and <see cref="MonthPassed"/>.
    /// </summary>
    public sealed class GameClock
    {
        /// <summary>
        /// The most days one call to <see cref="Advance"/> lets pass. A frame that took seconds (a
        /// hitch, a window dragged about) then costs a month at most, not a year.
        /// </summary>
        public const int MaxDaysPerAdvance = 31;

        readonly float[] daysPerSecond;
        int speed = 1;
        double partOfADay;

        /// <param name="start">The first day.</param>
        /// <param name="daysPerSecond">How many days pass in a second at each speed, slowest first.</param>
        public GameClock(DateTime start, params float[] daysPerSecond)
        {
            if (daysPerSecond == null || daysPerSecond.Length == 0)
            {
                throw new ArgumentException("A clock needs at least one speed.", nameof(daysPerSecond));
            }

            foreach (float rate in daysPerSecond)
            {
                if (!(rate > 0)) throw new ArgumentOutOfRangeException(nameof(daysPerSecond), rate, "A speed must be more than nothing.");
            }

            this.daysPerSecond = (float[])daysPerSecond.Clone();
            Start = start.Date;
            Date = Start;
        }

        /// <summary>The first day.</summary>
        public DateTime Start { get; }

        /// <summary>Today.</summary>
        public DateTime Date { get; private set; }

        public int DaysPassed => (Date - Start).Days;

        /// <summary>While paused, <see cref="Advance"/> does nothing.</summary>
        public bool Paused { get; set; } = true;

        /// <summary>Which speed the clock runs at, from 1 (slowest) to <see cref="SpeedCount"/>.</summary>
        public int Speed
        {
            get => speed;
            set => speed = Math.Min(Math.Max(value, 1), daysPerSecond.Length);
        }

        public int SpeedCount => daysPerSecond.Length;

        /// <summary>How many days pass in a second at the current speed.</summary>
        public float DaysPerSecond => daysPerSecond[speed - 1];

        /// <summary>Raised for every day that begins, with its date.</summary>
        public event Action<DateTime> DayPassed;

        /// <summary>Raised on the first day of every month, after that day's <see cref="DayPassed"/>.</summary>
        public event Action<DateTime> MonthPassed;

        /// <summary>Lets real time pass. Returns how many days went by.</summary>
        public int Advance(float seconds)
        {
            if (Paused || !(seconds > 0)) return 0;

            partOfADay += (double)seconds * DaysPerSecond;
            int days = (int)Math.Floor(partOfADay);
            if (days > MaxDaysPerAdvance)
            {
                days = MaxDaysPerAdvance;
                partOfADay = 0;
            }
            else
            {
                partOfADay -= days;
            }

            Step(days);
            return days;
        }

        /// <summary>Moves on by whole days, paused or not.</summary>
        public void Step(int days = 1)
        {
            for (int i = 0; i < days; i++)
            {
                Date = Date.AddDays(1);
                DayPassed?.Invoke(Date);
                if (Date.Day == 1) MonthPassed?.Invoke(Date);
            }
        }
    }
}
