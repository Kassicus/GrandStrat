using System;
using System.Collections.Generic;
using GrandStrat.Map;

namespace GrandStrat.Simulation
{
    /// <summary>
    /// Runs the wars of every country that nobody is playing. It is not clever. A country at war
    /// keeps one front along the whole of its border with its enemies, puts every army unit it has
    /// free on it, and once a week decides whether to attack: it does when its front is clearly
    /// stronger than the army standing just across its line, and holds when it isn't. A border that
    /// nobody stands on is attacked, however large the army behind it. At peace it breaks the front up.
    /// Front lines a player drew for a country and then left are broken up too.
    /// </summary>
    public sealed class WarAi
    {
        /// <summary>How often a country thinks its orders over.</summary>
        public const int DaysBetweenOrders = 7;

        readonly IReadOnlyList<ProvinceDefinition> provinces;
        readonly Territory territory;
        readonly Diplomacy diplomacy;
        readonly Fronts fronts;
        readonly EconomySettings settings;

        readonly Front[] front;     // per country, the front this keeps for it
        readonly List<int> border = new List<int>();
        readonly int[] mark;
        int markNow;
        int live;
        int days;

        public WarAi(
            IReadOnlyList<ProvinceDefinition> provinces, Territory territory, Diplomacy diplomacy, Fronts fronts,
            EconomySettings settings = null)
        {
            this.provinces = provinces ?? throw new ArgumentNullException(nameof(provinces));
            this.territory = territory ?? throw new ArgumentNullException(nameof(territory));
            this.diplomacy = diplomacy ?? throw new ArgumentNullException(nameof(diplomacy));
            this.fronts = fronts ?? throw new ArgumentNullException(nameof(fronts));
            this.settings = settings ?? new EconomySettings();

            front = new Front[territory.CountryCount];
            mark = new int[provinces.Count];
        }

        /// <summary>The country a person is playing, which this leaves alone, or -1.</summary>
        public int Player { get; set; } = -1;

        /// <summary>The front this keeps for a country, or null while it has none.</summary>
        public Front FrontOf(int country)
        {
            if (country < 0 || country >= front.Length) return null;

            Front mine = front[country];
            return mine != null && !mine.IsDissolved ? mine : null;
        }

        /// <summary>A day goes by: every country this runs looks to its front.</summary>
        public void AdvanceDay()
        {
            bool rethink = days % DaysBetweenOrders == 0;
            days++;
            TakeOver();
            if (!diplomacy.AnyWar && live == 0) return;

            for (int country = 0; country < front.Length; country++)
            {
                Front mine = front[country];
                if (mine != null && mine.IsDissolved) mine = Forget(country);

                if (country == Player || !diplomacy.AtWar(country))
                {
                    if (mine != null) BreakUp(country);
                    continue;
                }

                Command(country, mine, rethink);
            }
        }

        /// <summary>
        /// Breaks up every front of a country this runs that it did not draw itself: the lines of a
        /// player who has since left the country. Nobody is there to give them orders, and their
        /// units are wanted on the front this keeps.
        /// </summary>
        void TakeOver()
        {
            IReadOnlyList<Front> all = fronts.All;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                Front one = all[i];
                if (one.Country != Player && front[one.Country] != one) fronts.Dissolve(one);
            }
        }

        void Command(int country, Front mine, bool rethink)
        {
            // The line it wants: every province of its own with an enemy beside it.
            border.Clear();
            foreach (int province in territory.ProvincesOf(country))
            {
                bool onBorder = false;
                foreach (int beside in provinces[province].neighbors)
                {
                    if (beside < 0 || beside >= provinces.Count) continue;

                    if (!diplomacy.AtWar(country, territory.OwnerOf(beside))) continue;

                    onBorder = true;
                    break;
                }

                if (onBorder) border.Add(province);
            }

            if (border.Count == 0)
            {
                if (mine != null) BreakUp(country);
                return;
            }

            bool isNew = mine == null;
            if (isNew)
            {
                mine = fronts.Create(country, border);
                if (mine == null) return;

                front[country] = mine;
                live++;
            }
            else if (!SameProvinces(mine.Line, border))
            {
                fronts.Redraw(mine, border);
            }

            fronts.AssignIdle(mine);

            if (!isNew && !rethink) return;

            FrontOrder order = Decide(mine);
            if (order != mine.Order) fronts.SetOrder(mine, order);
        }

        /// <summary>Attack when clearly stronger than what stands across the line; otherwise hold.</summary>
        FrontOrder Decide(Front mine)
        {
            double own = fronts.PowerOf(mine);
            if (own <= 0) return FrontOrder.Hold;

            double theirs = fronts.EnemyPowerFacing(mine);
            return own >= Math.Max(0, settings.aiAttackAdvantage) * theirs ? FrontOrder.Advance : FrontOrder.Hold;
        }

        bool SameProvinces(IReadOnlyList<int> line, List<int> wanted)
        {
            if (line.Count != wanted.Count) return false;

            markNow++;
            foreach (int province in wanted) mark[province] = markNow;
            foreach (int province in line)
            {
                if (mark[province] != markNow) return false;
            }

            return true;
        }

        void BreakUp(int country)
        {
            Front mine = front[country];
            Forget(country);
            if (mine != null && !mine.IsDissolved) fronts.Dissolve(mine);
        }

        Front Forget(int country)
        {
            if (front[country] != null) live--;
            front[country] = null;
            return null;
        }
    }
}
