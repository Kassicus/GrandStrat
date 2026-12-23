using System;
using System.Collections.Generic;

namespace GrandStrat.Simulation
{
    /// <summary>
    /// The fighting along the fronts.
    ///
    /// Each day, every unit that stands where its front put it, on a front told to advance, attacks
    /// one enemy province beside it. Everything attacking a province counts together against
    /// everything defending it: the holder's army units there and the province's own garrison, made
    /// stronger by fortifications. The attack's share of the two decides the day. More than half
    /// and the province is a little more taken; less, and what had been taken is won back. A
    /// province wholly taken changes hands. Both sides lose readiness, the weaker side faster.
    ///
    /// Nothing here is left to chance: the same orders against the same defence end the same way.
    /// </summary>
    public sealed partial class Fronts
    {
        sealed class Battle
        {
            public int province;
            public int defender;
            public double attack;
            public readonly List<MilitaryUnit> attackers = new List<MilitaryUnit>();
        }

        // How much of each province has been taken by whoever is attacking it, from 0 to 1.
        readonly double[] progress;
        readonly bool[] attacked;
        readonly List<int> contested = new List<int>();

        // Men lost per country: in all, and today in units that are still in the field.
        readonly double[] losses;
        readonly double[] lossesToday;
        readonly List<int> lostToday = new List<int>();

        readonly List<Battle> battles = new List<Battle>();
        readonly List<Battle> spare = new List<Battle>();
        readonly Dictionary<int, Battle> battleAt = new Dictionary<int, Battle>();
        readonly List<Battle> won = new List<Battle>();
        readonly List<MilitaryUnit> fought = new List<MilitaryUnit>();
        readonly List<MilitaryUnit> evacuees = new List<MilitaryUnit>();
        readonly List<int> enemyScratch = new List<int>();
        bool fighting;

        /// <summary>Raised with a front that was advancing to a line when it can get no nearer to what is left of it.</summary>
        public event Action<Front> Stalled;

        /// <summary>The provinces that are partly taken, in no particular order.</summary>
        public IReadOnlyList<int> Contested => contested;

        /// <summary>True if there was any fighting on the day just gone.</summary>
        public bool FoughtToday => lostToday.Count > 0 || fought.Count > 0;

        /// <summary>How much of a province has been taken by whoever is attacking it, from 0 to 1.</summary>
        public double ProgressOf(int province) => IsProvince(province) ? progress[province] : 0;

        /// <summary>
        /// What an attack on a province has to beat: its holder's army units there and its own
        /// garrison, and more for every point of defence its fortifications give.
        /// </summary>
        public double DefenceOf(int province)
        {
            if (!IsProvince(province)) return 0;

            int holder = territory.OwnerOf(province);
            double power = Math.Max(0, settings.provinceGarrison);
            foreach (MilitaryUnit unit in forces.UnitsIn(province))
            {
                if (unit.Country == holder && forces.IsArmy(unit)) power += forces.PowerOf(unit);
            }

            double works = Math.Max(0, infrastructure.EffectOfProvince(EffectKind.Defence, province));
            return power * (1 + Math.Max(0, settings.defencePerPoint) * works);
        }

        /// <summary>How many men a country has lost in battle since the game began.</summary>
        public double LossesOf(int country) => IsCountry(country) ? losses[country] : 0;

        /// <summary>
        /// How many men a country's units in the field lost on the day just gone. These are the
        /// men it has to find again; a unit that was destroyed outright needs none.
        /// </summary>
        public double LossesToday(int country) => IsCountry(country) ? lossesToday[country] : 0;

        /// <summary>Whether a front has anything it would attack today, if its units were in place and fit to.</summary>
        public bool HasTarget(Front front)
        {
            if (front == null || front.Order == FrontOrder.Hold) return false;

            foreach (int province in front.line)
            {
                if (TargetsFrom(front, province) > 0) return true;
            }

            return false;
        }

        // ---- The day ----

        void BeginDay()
        {
            foreach (int country in lostToday) lossesToday[country] = 0;
            lostToday.Clear();

            foreach (MilitaryUnit unit in fought) unit.Fighting = false;
            fought.Clear();
        }

        void Fight()
        {
            fighting = true;
            try
            {
                foreach (Front front in fronts)
                {
                    if (front.Order == FrontOrder.Hold || !diplomacy.AtWar(front.Country)) continue;

                    foreach (MilitaryUnit unit in front.units)
                    {
                        if (!CanAttack(unit)) continue;

                        int target = TargetFor(front, unit.Province);
                        if (target < 0) continue;

                        Battle battle = BattleFor(target);
                        battle.attackers.Add(unit);
                        battle.attack += forces.PowerOf(unit);
                    }
                }

                won.Clear();
                foreach (Battle battle in battles)
                {
                    if (Resolve(battle)) won.Add(battle);
                }

                foreach (Battle battle in won) Take(battle);
                won.Clear();
            }
            finally
            {
                fighting = false;
            }
        }

        /// <summary>Ground that nobody attacked today is won back, and the day's battles are put away.</summary>
        void EndBattles()
        {
            double back = Math.Max(0, settings.advanceRate);
            for (int i = contested.Count - 1; i >= 0; i--)
            {
                int province = contested[i];
                if (!attacked[province]) progress[province] -= back;
                if (progress[province] > 1e-9) continue;

                progress[province] = 0;
                contested.RemoveAt(i);
            }

            foreach (Battle battle in battles)
            {
                attacked[battle.province] = false;
                battle.attackers.Clear();
                battle.attack = 0;
                spare.Add(battle);
            }

            battles.Clear();
            battleAt.Clear();
        }

        /// <summary>A front advancing to a line holds once the line is its own, or once it can get no nearer.</summary>
        void CheckObjectives()
        {
            for (int i = fronts.Count - 1; i >= 0; i--)
            {
                Front front = fronts[i];
                if (front.Order != FrontOrder.AdvanceToLine) continue;

                bool reached = true;
                foreach (int province in front.objective)
                {
                    if (territory.OwnerOf(province) != front.Country) reached = false;
                }

                if (!reached && HasTarget(front)) continue;

                HoldFast(front);
                if (reached) LineReached?.Invoke(front);
                else Stalled?.Invoke(front);
            }

            Settle();
        }

        // ---- A battle ----

        bool CanAttack(MilitaryUnit unit)
        {
            return unit.Status == UnitStatus.Active
                && !unit.IsMarching
                && unit.Province == unit.Station
                && unit.Readiness >= settings.attackReadiness - 1e-12
                && forces.PowerOf(unit) > 0;
        }

        /// <summary>
        /// The province a unit standing in a line province attacks: of those it may, the one most
        /// nearly taken already, then the weakest, then the first.
        /// </summary>
        int TargetFor(Front front, int from)
        {
            int best = -1;
            double bestProgress = -1, bestDefence = double.MaxValue;
            foreach (int beside in provinces[from].neighbors)
            {
                if (!IsTarget(front, from, beside)) continue;

                double taken = progress[beside], defence = DefenceOf(beside);
                bool better = taken > bestProgress + 1e-12
                    || (Math.Abs(taken - bestProgress) <= 1e-12
                        && (defence < bestDefence - 1e-9 || (Math.Abs(defence - bestDefence) <= 1e-9 && beside < best)));
                if (!better) continue;

                best = beside;
                bestProgress = taken;
                bestDefence = defence;
            }

            return best;
        }

        int TargetsFrom(Front front, int from)
        {
            int count = 0;
            foreach (int beside in provinces[from].neighbors)
            {
                if (IsTarget(front, from, beside)) count++;
            }

            return count;
        }

        /// <summary>
        /// Whether a front would attack one province from another: it has to be held by a country
        /// its own is at war with and, for a front advancing to a line, bring it nearer the line.
        /// </summary>
        bool IsTarget(Front front, int from, int beside)
        {
            if (!IsProvince(beside) || !diplomacy.AtWar(front.Country, territory.OwnerOf(beside))) return false;
            if (front.Order != FrontOrder.AdvanceToLine) return front.Order == FrontOrder.Advance;

            int[] distance = front.distance;
            return distance != null && distance[beside] >= 0 && distance[from] >= 0 && distance[beside] < distance[from];
        }

        Battle BattleFor(int province)
        {
            if (battleAt.TryGetValue(province, out Battle battle)) return battle;

            if (spare.Count > 0)
            {
                battle = spare[spare.Count - 1];
                spare.RemoveAt(spare.Count - 1);
            }
            else
            {
                battle = new Battle();
            }

            battle.province = province;
            battle.defender = territory.OwnerOf(province);
            battles.Add(battle);
            battleAt[province] = battle;
            return battle;
        }

        /// <summary>A day of one battle. Returns true if the province has been wholly taken.</summary>
        bool Resolve(Battle battle)
        {
            int province = battle.province;
            double attack = battle.attack, defence = DefenceOf(province);
            double share = attack + defence > 0 ? attack / (attack + defence) : 0;

            attacked[province] = true;
            double before = progress[province];
            progress[province] = Math.Max(0, before + Math.Max(0, settings.advanceRate) * (2 * share - 1));
            if (before <= 0 && progress[province] > 0) contested.Add(province);

            double wear = Math.Max(0, settings.battleWear) * 2;
            foreach (MilitaryUnit unit in battle.attackers) Bloody(unit, wear * (1 - share));
            foreach (MilitaryUnit unit in forces.UnitsIn(province))
            {
                if (unit.Country == battle.defender && forces.IsArmy(unit) && unit.Status != UnitStatus.Training) Bloody(unit, wear * share);
            }

            return progress[province] >= 1 - 1e-9;
        }

        /// <summary>A unit that fought today is worn down, and the men it lost are counted.</summary>
        void Bloody(MilitaryUnit unit, double wear)
        {
            if (!unit.Fighting)
            {
                unit.Fighting = true;
                fought.Add(unit);
            }

            double lost = forces.Wear(unit, wear);
            if (lost <= 0) return;

            double men = lost * forces.MenIn(unit) * Math.Max(0, settings.casualtyShare);
            if (men <= 0 || !IsCountry(unit.Country)) return;

            if (lossesToday[unit.Country] <= 0) lostToday.Add(unit.Country);
            lossesToday[unit.Country] += men;
            losses[unit.Country] += men;
        }

        /// <summary>
        /// A province that has been wholly taken goes to the country that did most of the taking.
        /// Its strongest unit there moves in, and the province joins that unit's front.
        /// </summary>
        void Take(Battle battle)
        {
            int province = battle.province, from = battle.defender;
            if (territory.OwnerOf(province) != from) return;

            // Who did most: by the power each country brought, the first country on a tie.
            int winner = -1;
            double most = -1;
            foreach (MilitaryUnit unit in battle.attackers)
            {
                if (unit.Status != UnitStatus.Active) continue;

                double brought = 0;
                foreach (MilitaryUnit other in battle.attackers)
                {
                    if (other.Country == unit.Country && other.Status == UnitStatus.Active) brought += forces.PowerOf(other);
                }

                if (brought > most + 1e-9 || (Math.Abs(brought - most) <= 1e-9 && unit.Country < winner))
                {
                    most = brought;
                    winner = unit.Country;
                }
            }

            if (winner < 0 || !diplomacy.AtWar(winner, from)) return;

            MilitaryUnit lead = null;
            foreach (MilitaryUnit unit in battle.attackers)
            {
                if (unit.Country != winner || unit.Status != UnitStatus.Active) continue;

                double power = forces.PowerOf(unit);
                if (lead == null || power > forces.PowerOf(lead) + 1e-9 || (Math.Abs(power - forces.PowerOf(lead)) <= 1e-9 && unit.Id < lead.Id))
                {
                    lead = unit;
                }
            }

            Front front = lead?.Front;
            territory.SetOwner(province, winner);

            if (lead != null && lead.Status == UnitStatus.Active)
            {
                Halt(lead);
                forces.Relocate(lead, province);
            }

            if (front != null && !front.IsDissolved && !front.line.Contains(province))
            {
                front.line.Add(province);
                Touch(front);
            }

            ProvinceTaken?.Invoke(province, from, winner, front != null && !front.IsDissolved ? front : null);
        }

        // ---- When the map changes ----

        /// <summary>
        /// A province has changed hands, in battle or any other way. Whatever units its old holder
        /// had there fall back or are lost, and a country left with nothing is out of the game.
        /// </summary>
        void OnOwnerChanged(int province, int previous, int current)
        {
            if (!IsProvince(province)) return;

            if (progress[province] > 0)
            {
                progress[province] = 0;
                contested.Remove(province);
            }

            evacuees.Clear();
            evacuees.AddRange(forces.UnitsIn(province));
            foreach (MilitaryUnit unit in evacuees)
            {
                if (unit.Country != current && unit.Status != UnitStatus.Disbanded) FallBack(unit, province);
            }

            evacuees.Clear();
            if (IsCountry(previous) && territory.ProvincesOf(previous).Count == 0) Defeat(previous, current);

            Version++;
            Settle();
        }

        /// <summary>
        /// A unit whose province has fallen goes to a province beside it that its country still
        /// holds: the one with the fewest enemy provinces around it. With nowhere to go, it is lost.
        /// </summary>
        void FallBack(MilitaryUnit unit, int province)
        {
            bool needsCoast = unit.Type >= 0 && unit.Type < forces.Rules.units.Count && forces.Rules.units[unit.Type].coastal;

            int best = -1, bestThreat = int.MaxValue;
            foreach (int beside in provinces[province].neighbors)
            {
                if (!IsProvince(beside) || territory.OwnerOf(beside) != unit.Country) continue;
                if (needsCoast && !provinces[beside].coastal) continue;

                int threat = EnemyNeighbours(unit.Country, beside);
                if (threat < bestThreat || (threat == bestThreat && beside < best))
                {
                    best = beside;
                    bestThreat = threat;
                }
            }

            if (best >= 0)
            {
                Halt(unit);
                forces.Relocate(unit, best);
                return;
            }

            if (IsCountry(unit.Country)) losses[unit.Country] += forces.MenIn(unit);
            forces.Disband(unit);
            UnitLost?.Invoke(unit, province);
        }

        /// <summary>A country with no provinces left has no fronts, no units and no wars.</summary>
        void Defeat(int country, int by)
        {
            for (int i = fronts.Count - 1; i >= 0; i--)
            {
                if (i < fronts.Count && fronts[i].Country == country) Dissolve(fronts[i]);
            }

            evacuees.Clear();
            foreach (MilitaryUnit unit in forces.Units)
            {
                if (unit.Country == country) evacuees.Add(unit);
            }

            foreach (MilitaryUnit unit in evacuees) forces.Disband(unit);
            evacuees.Clear();

            enemyScratch.Clear();
            enemyScratch.AddRange(diplomacy.EnemiesOf(country));
            foreach (int enemy in enemyScratch) diplomacy.MakePeace(enemy, country);

            CountryDefeated?.Invoke(country, by);
        }

        /// <summary>At peace, a front that was advancing and has nobody left in front of it holds.</summary>
        void OnPeaceMade(int a, int b)
        {
            foreach (Front front in fronts)
            {
                if (front.Order == FrontOrder.Hold || (front.Country != a && front.Country != b)) continue;
                if (!InContact(front)) HoldFast(front);
            }

            StandDown(a, b);
            Version++;
            Settle();
        }

        /// <summary>
        /// The fighting between two countries stops the moment they make peace, not at the next
        /// dawn. Ground of theirs with no enemy left beside it is no longer fought over, and their
        /// units with no enemy left beside them are out of the battle. What either still has going
        /// on with somebody else carries on.
        /// </summary>
        void StandDown(int a, int b)
        {
            for (int i = contested.Count - 1; i >= 0; i--)
            {
                int province = contested[i];
                int holder = territory.OwnerOf(province);
                if ((holder != a && holder != b) || EnemyBeside(province, holder)) continue;

                progress[province] = 0;
                contested.RemoveAt(i);
            }

            foreach (MilitaryUnit unit in fought)
            {
                if ((unit.Country == a || unit.Country == b) && !EnemyBeside(unit.Province, unit.Country)) unit.Fighting = false;
            }
        }

        /// <summary>Whether a province has, right beside it, one held by a country that the given one is at war with.</summary>
        bool EnemyBeside(int province, int country)
        {
            if (!IsProvince(province)) return false;

            foreach (int beside in provinces[province].neighbors)
            {
                if (IsProvince(beside) && diplomacy.AtWar(country, territory.OwnerOf(beside))) return true;
            }

            return false;
        }

        void HoldFast(Front front)
        {
            front.Order = FrontOrder.Hold;
            front.objective.Clear();
            front.distance = null;
            Touch(front);
        }

        /// <summary>
        /// Works out, for a front advancing to a line, how many provinces each province is from what
        /// is left of that line: the part still held by a country it is at war with. The count runs
        /// only across land the front could cross, its own and its enemies'.
        /// </summary>
        void MeasureObjective(Front front)
        {
            int[] distance = front.distance ?? (front.distance = new int[provinceCount]);
            for (int p = 0; p < provinceCount; p++) distance[p] = -1;

            queue.Clear();
            foreach (int province in front.objective)
            {
                if (!diplomacy.AtWar(front.Country, territory.OwnerOf(province)) || distance[province] == 0) continue;
                distance[province] = 0;
                queue.Enqueue(province);
            }

            while (queue.Count > 0)
            {
                int province = queue.Dequeue();
                foreach (int beside in provinces[province].neighbors)
                {
                    if (!IsProvince(beside) || distance[beside] >= 0) continue;

                    int holder = territory.OwnerOf(beside);
                    if (holder != front.Country && !diplomacy.AtWar(front.Country, holder)) continue;

                    distance[beside] = distance[province] + 1;
                    queue.Enqueue(beside);
                }
            }
        }
    }
}
