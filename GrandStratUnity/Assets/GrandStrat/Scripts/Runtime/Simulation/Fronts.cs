using System;
using System.Collections.Generic;
using GrandStrat.Map;

namespace GrandStrat.Simulation
{
    /// <summary>
    /// Every country's fronts, the marches that take units to them, and the fighting along them.
    ///
    /// A front is a line drawn across provinces its country holds. The units put on it spread
    /// themselves along the line, more of them where the enemy is, and march to their places through
    /// their own country's land. What they do there is the front's order: hold, advance, or advance
    /// to a second line drawn in enemy land.
    ///
    /// A line is kept true to the map. When a province on it is lost, the line falls back to the
    /// provinces behind it. When an advancing front takes a province, that province joins the line
    /// and the provinces left with no enemy beside them drop off it, so the line follows the border.
    ///
    /// This knows nothing of money or manpower. The fighting itself is in the other half of this
    /// class, in Fronts.Battles.cs.
    /// </summary>
    public sealed partial class Fronts : IDisposable
    {
        const double EarthRadiusKm = 6371;

        readonly IReadOnlyList<ProvinceDefinition> provinces;
        readonly Territory territory;
        readonly Forces forces;
        readonly Diplomacy diplomacy;
        readonly Infrastructure infrastructure;
        readonly EconomySettings settings;
        readonly int provinceCount;
        readonly int countryCount;

        readonly List<Front> fronts = new List<Front>();
        readonly List<MilitaryUnit> marching = new List<MilitaryUnit>();
        int nextId = 1;
        int seenTerritory = -1, seenDiplomacy = -1;
        bool settling;

        // Scratch space for searches and for placing units.
        readonly Queue<int> queue = new Queue<int>();
        readonly int[] cameFrom;
        readonly int[] stamp;
        int stampNow;
        readonly List<int> cleanScratch = new List<int>();
        readonly List<MilitaryUnit> unitScratch = new List<MilitaryUnit>();
        readonly List<double> weightScratch = new List<double>();
        readonly List<int> quotaScratch = new List<int>();
        readonly List<int> keptScratch = new List<int>();

        public Fronts(
            IReadOnlyList<ProvinceDefinition> provinces, Territory territory, Forces forces, Diplomacy diplomacy,
            Infrastructure infrastructure, EconomySettings settings = null)
        {
            this.provinces = provinces ?? throw new ArgumentNullException(nameof(provinces));
            this.territory = territory ?? throw new ArgumentNullException(nameof(territory));
            this.forces = forces ?? throw new ArgumentNullException(nameof(forces));
            this.diplomacy = diplomacy ?? throw new ArgumentNullException(nameof(diplomacy));
            this.infrastructure = infrastructure ?? throw new ArgumentNullException(nameof(infrastructure));
            if (provinces.Count != territory.ProvinceCount)
            {
                throw new ArgumentException(
                    $"There are {provinces.Count} provinces but the map has {territory.ProvinceCount}.", nameof(provinces));
            }

            this.settings = settings ?? new EconomySettings();
            provinceCount = provinces.Count;
            countryCount = territory.CountryCount;

            cameFrom = new int[provinceCount];
            stamp = new int[provinceCount];
            progress = new double[provinceCount];
            attacked = new bool[provinceCount];
            losses = new double[countryCount];
            lossesToday = new double[countryCount];

            territory.OwnerChanged += OnOwnerChanged;
            diplomacy.PeaceMade += OnPeaceMade;
            forces.Changed += OnUnitChanged;
        }

        /// <summary>Every front there is, in the order they were made.</summary>
        public IReadOnlyList<Front> All => fronts;

        /// <summary>Goes up whenever a front changes, a unit marches or there is fighting.</summary>
        public int Version { get; private set; }

        /// <summary>Raised when a province is taken: the province, who held it, who holds it now, and the front that took it.</summary>
        public event Action<int, int, int, Front> ProvinceTaken;

        /// <summary>Raised with a unit that was destroyed because its province fell and it had nowhere to go, and that province.</summary>
        public event Action<MilitaryUnit, int> UnitLost;

        /// <summary>Raised with a front that was advancing to a line when it has got as far as it can.</summary>
        public event Action<Front> LineReached;

        /// <summary>Raised when a country loses its last province: the country, and who took it.</summary>
        public event Action<int, int> CountryDefeated;

        /// <summary>Lets go of the map and the units. Call this when the game this belonged to is over.</summary>
        public void Dispose()
        {
            territory.OwnerChanged -= OnOwnerChanged;
            diplomacy.PeaceMade -= OnPeaceMade;
            forces.Changed -= OnUnitChanged;
        }

        // ---- Making and changing fronts ----

        /// <summary>
        /// Makes a front along a line of provinces. Provinces the country doesn't hold are left out,
        /// and so is a province drawn through twice.
        /// </summary>
        /// <returns>The new front, told to hold, or null if none of the line is the country's land.</returns>
        public Front Create(int country, IReadOnlyList<int> line)
        {
            if (!IsCountry(country) || !CleanLine(country, line)) return null;

            var front = new Front(nextId++, country);
            front.line.AddRange(cleanScratch);
            front.Name = NameFor(front);
            fronts.Add(front);
            Touch(front);
            Settle();
            return front;
        }

        /// <summary>Draws a front's line again somewhere else. Its units march to the new line.</summary>
        public bool Redraw(Front front, IReadOnlyList<int> line)
        {
            if (!IsLive(front) || !CleanLine(front.Country, line)) return false;

            front.line.Clear();
            front.line.AddRange(cleanScratch);
            Touch(front);
            Settle();
            return true;
        }

        /// <summary>Breaks a front up. Its units stay where they are, on no front.</summary>
        public bool Dissolve(Front front)
        {
            if (!IsLive(front)) return false;

            for (int i = front.units.Count - 1; i >= 0; i--) Release(front.units[i]);
            fronts.Remove(front);
            front.IsDissolved = true;
            front.objective.Clear();
            front.distance = null;
            front.Version++;
            Version++;
            return true;
        }

        /// <summary>Tells a front what to do. Advancing to a line needs the line: provinces anywhere on the map.</summary>
        public bool SetOrder(Front front, FrontOrder order, IReadOnlyList<int> objective = null)
        {
            if (!IsLive(front)) return false;

            if (order == FrontOrder.AdvanceToLine)
            {
                cleanScratch.Clear();
                if (objective != null)
                {
                    foreach (int province in objective)
                    {
                        if (IsProvince(province) && !cleanScratch.Contains(province)) cleanScratch.Add(province);
                    }
                }

                if (cleanScratch.Count == 0) return false;

                front.objective.Clear();
                front.objective.AddRange(cleanScratch);
            }
            else
            {
                front.objective.Clear();
                front.distance = null;
            }

            front.Order = order;
            Touch(front);
            Settle();
            return true;
        }

        /// <summary>
        /// Puts a unit on a front, taking it off any other, or takes it off its front when
        /// <paramref name="front"/> is null. Only an army unit that is ready can go on one.
        /// </summary>
        public bool Assign(MilitaryUnit unit, Front front)
        {
            if (unit == null) return false;

            if (front == null)
            {
                if (unit.Front == null) return false;
                Release(unit);
                Settle();
                return true;
            }

            if (!CanJoin(unit, front) || unit.Front == front) return false;

            if (unit.Front != null) Release(unit);
            Add(unit, front);
            Settle();
            return true;
        }

        /// <summary>Puts every one of the country's army units that is ready and on no front on this one.</summary>
        /// <returns>How many went.</returns>
        public int AssignIdle(Front front)
        {
            if (!IsLive(front)) return 0;

            int added = 0;
            foreach (MilitaryUnit unit in forces.Units)
            {
                if (unit.Front != null || !CanJoin(unit, front)) continue;
                Add(unit, front);
                added++;
            }

            if (added > 0) Settle();
            return added;
        }

        // ---- What there is ----

        /// <summary>Fills <paramref name="results"/> with a country's fronts, in the order they were made.</summary>
        public void GetFrontsOf(int country, List<Front> results)
        {
            results.Clear();
            foreach (Front front in fronts)
            {
                if (front.Country == country) results.Add(front);
            }
        }

        /// <summary>Whether any province on a front's line has land beside it held by a country its own is at war with.</summary>
        public bool InContact(Front front)
        {
            if (front == null) return false;

            foreach (int province in front.line)
            {
                if (EnemyNeighbours(front.Country, province) > 0) return true;
            }

            return false;
        }

        /// <summary>What a front's units add up to today.</summary>
        public double PowerOf(Front front)
        {
            if (front == null) return 0;

            double total = 0;
            foreach (MilitaryUnit unit in front.units) total += forces.PowerOf(unit);
            return total;
        }

        /// <summary>
        /// What the enemy's army units add up to in the provinces just across a front's line. Only
        /// the army holds ground, so only the army counts.
        /// </summary>
        public double EnemyPowerFacing(Front front)
        {
            if (front == null) return 0;

            double total = 0;
            stampNow++;
            foreach (int province in front.line)
            {
                foreach (int across in provinces[province].neighbors)
                {
                    if (!IsProvince(across) || stamp[across] == stampNow) continue;
                    stamp[across] = stampNow;

                    int holder = territory.OwnerOf(across);
                    if (!diplomacy.AtWar(front.Country, holder)) continue;
                    foreach (MilitaryUnit unit in forces.UnitsIn(across))
                    {
                        if (unit.Country == holder && forces.IsArmy(unit)) total += forces.PowerOf(unit);
                    }
                }
            }

            return total;
        }

        /// <summary>
        /// Finds the shortest way from one province to another across provinces that are allowed,
        /// both ends included. Fills <paramref name="path"/> with it, or leaves it empty and returns
        /// false when there is no way.
        /// </summary>
        public bool Trace(int from, int to, Func<int, bool> allowed, List<int> path)
        {
            if (path == null) return false;
            return Search(from, to, -1, allowed, path);
        }

        // ---- Time ----

        /// <summary>
        /// A day goes by: lines are kept true to the map, fronts that are advancing attack, provinces
        /// fall, and units on the march move on.
        /// </summary>
        public void AdvanceDay()
        {
            bool busy = diplomacy.AnyWar || marching.Count > 0 || contested.Count > 0;

            BeginDay();
            Settle();
            if (diplomacy.AnyWar) Fight();
            EndBattles();
            Settle();
            MarchOn();
            CheckObjectives();

            if (busy) Version++;
        }

        // ---- Keeping lines true and units in place ----

        /// <summary>Brings every front that has changed, or whose map has changed under it, up to date.</summary>
        void Settle()
        {
            if (settling || fighting) return;

            settling = true;
            try
            {
                bool moved = seenTerritory != territory.Version || seenDiplomacy != diplomacy.Version;
                seenTerritory = territory.Version;
                seenDiplomacy = diplomacy.Version;

                for (int i = fronts.Count - 1; i >= 0; i--)
                {
                    Front front = fronts[i];
                    if (!moved && !front.stale) continue;

                    Maintain(front);
                    if (front.IsDissolved) continue;

                    Place(front);
                    front.stale = false;
                }
            }
            finally
            {
                settling = false;
            }
        }

        /// <summary>Takes lost provinces off a line, falls back to the ones behind them, and lets an advancing line follow the border.</summary>
        void Maintain(Front front)
        {
            int country = front.Country;
            List<int> line = front.line;
            bool changed = false;

            for (int i = line.Count - 1; i >= 0; i--)
            {
                int lost = line[i];
                if (territory.OwnerOf(lost) == country) continue;

                line.RemoveAt(i);
                changed = true;

                int at = i;
                foreach (int behind in provinces[lost].neighbors)
                {
                    if (IsProvince(behind) && territory.OwnerOf(behind) == country && !line.Contains(behind)) line.Insert(at++, behind);
                }
            }

            if (front.Order != FrontOrder.Hold && InContact(front))
            {
                for (int i = line.Count - 1; i >= 0; i--)
                {
                    if (EnemyNeighbours(country, line[i]) > 0) continue;
                    line.RemoveAt(i);
                    changed = true;
                }
            }

            if (line.Count == 0)
            {
                Dissolve(front);
                return;
            }

            if (changed)
            {
                front.Version++;
                Version++;
            }

            if (front.Order == FrontOrder.AdvanceToLine) MeasureObjective(front);
        }

        /// <summary>
        /// Gives each of a front's units a province on the line: more where more enemy provinces
        /// touch it. Units already on the line stay put where they are wanted, and the rest go to
        /// the nearest gap.
        /// </summary>
        void Place(Front front)
        {
            List<int> line = front.line;
            int places = line.Count, count = front.units.Count;
            if (places == 0 || count == 0) return;

            // How many units each province should have: its share by weight, the odd ones going to the largest remainders.
            weightScratch.Clear();
            quotaScratch.Clear();
            keptScratch.Clear();
            double total = 0;
            for (int i = 0; i < places; i++)
            {
                double weight = WeightOf(front, line[i]);
                weightScratch.Add(weight);
                total += weight;
            }

            int given = 0;
            for (int i = 0; i < places; i++)
            {
                double exact = count * weightScratch[i] / total;
                int whole = (int)Math.Floor(exact + 1e-9);
                quotaScratch.Add(whole);
                keptScratch.Add(0);
                weightScratch[i] = exact - whole;   // now the remainder
                given += whole;
            }

            // Between provinces with as good a claim, the odd unit goes where one already stands.
            foreach (MilitaryUnit unit in front.units)
            {
                int at = line.IndexOf(unit.Province);
                if (at >= 0) keptScratch[at]++;
            }

            while (given < count)
            {
                int best = -1;
                for (int i = 0; i < places; i++)
                {
                    if (weightScratch[i] < 0) continue;
                    if (best < 0 || weightScratch[i] > weightScratch[best] + 1e-9)
                    {
                        best = i;
                        continue;
                    }

                    bool tied = Math.Abs(weightScratch[i] - weightScratch[best]) <= 1e-9;
                    if (tied && keptScratch[i] > quotaScratch[i] && keptScratch[best] <= quotaScratch[best]) best = i;
                }

                if (best < 0) break;

                quotaScratch[best]++;
                weightScratch[best] = -1;
                given++;
            }

            for (int i = 0; i < places; i++) keptScratch[i] = 0;

            unitScratch.Clear();
            unitScratch.AddRange(front.units);
            unitScratch.Sort((a, b) => a.Id.CompareTo(b.Id));

            // Units standing on the line keep their ground, then units already on their way keep their orders...
            for (int pass = 0; pass < 2; pass++)
            {
                for (int u = unitScratch.Count - 1; u >= 0; u--)
                {
                    MilitaryUnit unit = unitScratch[u];
                    int at = line.IndexOf(pass == 0 ? unit.Province : unit.Station);
                    if (at < 0 || keptScratch[at] >= quotaScratch[at]) continue;

                    unit.Station = line[at];
                    keptScratch[at]++;
                    unitScratch.RemoveAt(u);
                }
            }

            // ...and every gap is filled by whoever is nearest.
            for (int i = 0; i < places; i++)
            {
                while (keptScratch[i] < quotaScratch[i] && unitScratch.Count > 0)
                {
                    int nearest = 0;
                    double least = double.MaxValue;
                    for (int u = 0; u < unitScratch.Count; u++)
                    {
                        double far = Kilometres(unitScratch[u].Province, line[i]);
                        if (far < least - 1e-9)
                        {
                            least = far;
                            nearest = u;
                        }
                    }

                    unitScratch[nearest].Station = line[i];
                    unitScratch.RemoveAt(nearest);
                    keptScratch[i]++;
                }
            }

            foreach (MilitaryUnit unit in front.units)
            {
                if (unit.Province == unit.Station) Halt(unit);
                else if (unit.Destination != unit.Station) March(unit, unit.Station);
            }
        }

        /// <summary>
        /// How much of a front's strength a province on its line should have. A front holding or
        /// advancing puts more where more enemy provinces touch the line. One advancing to a line
        /// puts nearly everything where there is something to attack that brings it nearer.
        /// </summary>
        double WeightOf(Front front, int province)
        {
            if (front.Order != FrontOrder.AdvanceToLine) return 1 + EnemyNeighbours(front.Country, province);

            int targets = TargetsFrom(front, province);
            return targets > 0 ? 100 + targets : 1;
        }

        // ---- Marching ----

        /// <summary>Sets a unit marching to a province through its own country's land. Returns false if there is no way.</summary>
        bool March(MilitaryUnit unit, int destination)
        {
            List<int> path = unit.path ?? new List<int>();
            if (!Search(unit.Province, destination, unit.Country, null, path) || path.Count < 2)
            {
                Halt(unit);
                return false;
            }

            path.RemoveAt(0);
            unit.path = path;
            unit.pathAt = 0;
            unit.Destination = destination;
            unit.DaysToNextProvince = DaysBetween(unit.Province, path[0]);
            if (!marching.Contains(unit)) marching.Add(unit);
            return true;
        }

        void Halt(MilitaryUnit unit)
        {
            if (unit.Destination < 0) return;

            unit.Destination = -1;
            unit.DaysToNextProvince = 0;
            unit.pathAt = 0;
            unit.path?.Clear();
            marching.Remove(unit);
        }

        /// <summary>A day's march for every unit on the move.</summary>
        void MarchOn()
        {
            for (int i = marching.Count - 1; i >= 0; i--)
            {
                MilitaryUnit unit = marching[i];
                if (unit.Status != UnitStatus.Active || unit.path == null || unit.pathAt >= unit.path.Count)
                {
                    Halt(unit);
                    continue;
                }

                int next = unit.path[unit.pathAt];
                if (territory.OwnerOf(next) != unit.Country)
                {
                    // The way is closed. It looks for another, and stops if there is none.
                    March(unit, unit.Destination);
                    continue;
                }

                if (--unit.DaysToNextProvince > 0) continue;

                forces.Relocate(unit, next);
                unit.pathAt++;
                if (unit.pathAt >= unit.path.Count) Halt(unit);
                else unit.DaysToNextProvince = DaysBetween(next, unit.path[unit.pathAt]);
            }
        }

        /// <summary>How many days a march from one province to the one beside it takes: never less than one.</summary>
        int DaysBetween(int from, int to)
        {
            double pace = Math.Max(1e-6, settings.marchKmPerDay);
            return Math.Max(1, (int)Math.Ceiling(Kilometres(from, to) / pace - 1e-9));
        }

        /// <summary>The distance between two provinces' centres over the globe.</summary>
        double Kilometres(int from, int to)
        {
            if (from == to) return 0;

            const double Radians = Math.PI / 180;
            double lon1 = provinces[from].labelLonLat.x * Radians, lat1 = provinces[from].labelLonLat.y * Radians;
            double lon2 = provinces[to].labelLonLat.x * Radians, lat2 = provinces[to].labelLonLat.y * Radians;
            double sinLat = Math.Sin((lat2 - lat1) / 2), sinLon = Math.Sin((lon2 - lon1) / 2);
            double h = sinLat * sinLat + Math.Cos(lat1) * Math.Cos(lat2) * sinLon * sinLon;
            return 2 * EarthRadiusKm * Math.Asin(Math.Min(1, Math.Sqrt(h)));
        }

        // ---- Units joining and leaving ----

        bool CanJoin(MilitaryUnit unit, Front front)
        {
            return IsLive(front) && unit.Country == front.Country && unit.Status == UnitStatus.Active && forces.IsArmy(unit);
        }

        void Add(MilitaryUnit unit, Front front)
        {
            front.units.Add(unit);
            unit.Front = front;
            unit.Station = -1;
            Touch(front);
        }

        void Release(MilitaryUnit unit)
        {
            Front front = unit.Front;
            if (front == null) return;

            front.units.Remove(unit);
            unit.Front = null;
            unit.Station = -1;
            Halt(unit);
            Touch(front);
        }

        /// <summary>A unit sent on leave or disbanded is on no front, and marches nowhere.</summary>
        void OnUnitChanged(MilitaryUnit unit)
        {
            if (unit == null || unit.Status == UnitStatus.Active) return;

            if (unit.Front != null) Release(unit);
            else Halt(unit);
        }

        void Touch(Front front)
        {
            front.stale = true;
            front.Version++;
            Version++;
        }

        // ---- Searches ----

        /// <summary>Fills the clean scratch list with the provinces of a line that a country holds, each once, in order.</summary>
        bool CleanLine(int country, IReadOnlyList<int> line)
        {
            cleanScratch.Clear();
            if (line == null) return false;

            foreach (int province in line)
            {
                if (IsProvince(province) && territory.OwnerOf(province) == country && !cleanScratch.Contains(province)) cleanScratch.Add(province);
            }

            return cleanScratch.Count > 0;
        }

        /// <summary>A front is named after the province in the middle of its line.</summary>
        string NameFor(Front front)
        {
            string place = provinces[front.line[front.line.Count / 2]].name;
            string name = string.IsNullOrEmpty(place) ? Forces.Ordinal(front.Id) + " Front" : place + " Front";

            string candidate = name;
            for (int copy = 2; fronts.Exists(other => other.Country == front.Country && other.Name == candidate); copy++)
            {
                candidate = name + " " + copy;
            }

            return candidate;
        }

        /// <summary>How many provinces beside a province are held by countries a country is at war with.</summary>
        int EnemyNeighbours(int country, int province)
        {
            int count = 0;
            foreach (int beside in provinces[province].neighbors)
            {
                if (IsProvince(beside) && diplomacy.AtWar(country, territory.OwnerOf(beside))) count++;
            }

            return count;
        }

        /// <summary>
        /// A breadth-first search from one province to another. It crosses provinces a country holds
        /// when one is given, or those <paramref name="allowed"/> accepts.
        /// </summary>
        bool Search(int from, int to, int country, Func<int, bool> allowed, List<int> path)
        {
            path.Clear();
            if (!IsProvince(from) || !IsProvince(to) || !MayCross(from, country, allowed) || !MayCross(to, country, allowed)) return false;

            if (from == to)
            {
                path.Add(from);
                return true;
            }

            stampNow++;
            queue.Clear();
            queue.Enqueue(from);
            stamp[from] = stampNow;
            cameFrom[from] = -1;

            while (queue.Count > 0)
            {
                int province = queue.Dequeue();
                foreach (int beside in provinces[province].neighbors)
                {
                    if (!IsProvince(beside) || stamp[beside] == stampNow || !MayCross(beside, country, allowed)) continue;

                    stamp[beside] = stampNow;
                    cameFrom[beside] = province;
                    if (beside != to)
                    {
                        queue.Enqueue(beside);
                        continue;
                    }

                    for (int step = to; step >= 0; step = cameFrom[step]) path.Add(step);
                    path.Reverse();
                    return true;
                }
            }

            return false;
        }

        bool MayCross(int province, int country, Func<int, bool> allowed)
        {
            return allowed != null ? allowed(province) : territory.OwnerOf(province) == country;
        }

        bool IsLive(Front front) => front != null && !front.IsDissolved && fronts.Contains(front);

        bool IsProvince(int province) => province >= 0 && province < provinceCount;

        bool IsCountry(int country) => country >= 0 && country < countryCount;
    }
}
