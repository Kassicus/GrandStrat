using System;
using System.Collections.Generic;
using System.Linq;
using GrandStrat.Map;
using GrandStrat.Simulation;
using NUnit.Framework;
using UnityEngine;

namespace GrandStrat.Tests
{
    /// <summary>
    /// A grid of provinces six wide and three high, one degree apart. Province x, y borders the ones
    /// beside, above and below it. West holds the three columns on the left and East the three on
    /// the right, unless a test says otherwise. North is a third country that starts with nothing.
    /// </summary>
    static class WarMap
    {
        public const int West = 0, East = 1, North = 2;
        public const int Width = 6, Height = 3;

        public static int P(int x, int y) => y * Width + x;

        public static List<ProvinceDefinition> Provinces(Func<int, int, int> owner = null)
        {
            var provinces = new List<ProvinceDefinition>();
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    var neighbors = new List<int>();
                    if (y > 0) neighbors.Add(P(x, y - 1));
                    if (x > 0) neighbors.Add(P(x - 1, y));
                    if (x < Width - 1) neighbors.Add(P(x + 1, y));
                    if (y < Height - 1) neighbors.Add(P(x, y + 1));

                    provinces.Add(new ProvinceDefinition
                    {
                        id = $"P{x}{y}",
                        name = $"P{x}{y}",
                        country = owner != null ? owner(x, y) : x < 3 ? West : East,
                        population = 1000000,
                        gdpMillionsUsd = 12000,
                        labelLonLat = new Vector2(x, y),
                        neighbors = neighbors.ToArray(),
                    });
                }
            }

            return provinces;
        }

        public static Territory CreateTerritory(List<ProvinceDefinition> provinces)
        {
            var shapes = new MapGeometry { Provinces = new ProvinceShape[provinces.Count] };
            return new Territory(shapes, 3, provinces.ConvertAll(province => province.country));
        }
    }

    /// <summary>Everything a war needs, on the grid, with round numbers for the rules.</summary>
    sealed class WarWorld : IDisposable
    {
        public readonly List<ProvinceDefinition> Provinces;
        public readonly Territory Territory;
        public readonly Infrastructure Infrastructure;
        public readonly EconomySettings Settings;
        public readonly Forces Forces;
        public readonly Diplomacy Diplomacy;
        public readonly Fronts Fronts;

        public WarWorld(Func<int, int, int> owner = null, Action<EconomySettings> adjust = null)
        {
            Provinces = WarMap.Provinces(owner);
            Territory = WarMap.CreateTerritory(Provinces);
            RuleSet rules = TestRules.Create();
            Infrastructure = new Infrastructure(rules, Provinces, Territory);

            // A hop takes two days, nothing defends itself, an attack with nothing against it takes
            // half a province a day, and an even fight costs each side a tenth of its readiness a day.
            Settings = new EconomySettings
            {
                armyCapacity = 50,
                armyCapacityPerRootMillion = 0,
                lowestReadiness = 0.1,
                marchKmPerDay = 60,
                provinceGarrison = 0,
                defencePerPoint = 0.5,
                advanceRate = 0.5,
                battleWear = 0.1,
                attackReadiness = 0.3,
                casualtyShare = 0.5,
            };
            adjust?.Invoke(Settings);

            Forces = new Forces(rules, Provinces, Territory, Infrastructure, Settings);
            Diplomacy = new Diplomacy(3);
            Fronts = new Fronts(Provinces, Territory, Forces, Diplomacy, Infrastructure, Settings);
        }

        public void Dispose()
        {
            Fronts.Dispose();
            Infrastructure.Dispose();
        }

        /// <summary>A militia brigade, trained and ready, worth 10.</summary>
        public MilitaryUnit Militia(int country, int province)
        {
            MilitaryUnit unit = Forces.Muster(country, province, TestRules.Militia);
            Assert.IsNotNull(unit, "It should have been possible to muster the unit.");
            return unit;
        }

        public void Days(int days)
        {
            for (int day = 0; day < days; day++) Fronts.AdvanceDay();
        }

        /// <summary>Builds a level of fortifications, which counts one point of defence.</summary>
        public void Fortify(int country, int province) => Build(country, province, TestRules.Fort);

        /// <summary>Builds a level of something, and waits for it to be finished.</summary>
        public void Build(int country, int province, int kind)
        {
            Assert.IsTrue(Infrastructure.Begin(country, province, kind), "It should have been possible to start building.");
            for (int month = 0; month < 100 && Infrastructure.BuildingIn(province) >= 0; month++) Infrastructure.AdvanceMonth();
        }
    }

    public class DiplomacyTests
    {
        const int West = WarMap.West, East = WarMap.East, North = WarMap.North;

        Diplomacy diplomacy;
        List<(int, int)> declared, ended;

        [SetUp]
        public void SetUp()
        {
            diplomacy = new Diplomacy(3);
            declared = new List<(int, int)>();
            ended = new List<(int, int)>();
            diplomacy.WarDeclared += (attacker, defender) => declared.Add((attacker, defender));
            diplomacy.PeaceMade += (a, b) => ended.Add((a, b));
        }

        [Test]
        public void NobodyIsAtWarAtFirst()
        {
            Assert.IsFalse(diplomacy.AtWar(West, East));
            Assert.IsFalse(diplomacy.AtWar(West));
            Assert.IsFalse(diplomacy.AnyWar);
            Assert.AreEqual(0, diplomacy.EnemiesOf(West).Count);
        }

        [Test]
        public void DeclaringWar_PutsBothCountriesAtWar()
        {
            Assert.IsTrue(diplomacy.DeclareWar(West, East));

            Assert.IsTrue(diplomacy.AtWar(West, East));
            Assert.IsTrue(diplomacy.AtWar(East, West), "A war has two sides.");
            Assert.IsTrue(diplomacy.AtWar(East));
            Assert.IsTrue(diplomacy.AnyWar);
            Assert.IsFalse(diplomacy.AtWar(West, North));
            CollectionAssert.AreEqual(new[] { East }, diplomacy.EnemiesOf(West));
            CollectionAssert.AreEqual(new[] { West }, diplomacy.EnemiesOf(East));
            CollectionAssert.AreEqual(new[] { (West, East) }, declared);
        }

        [Test]
        public void War_IsNotDeclaredTwice_NorOnOneself_NorOnNobody()
        {
            diplomacy.DeclareWar(West, East);
            int version = diplomacy.Version;

            Assert.IsFalse(diplomacy.DeclareWar(West, East));
            Assert.IsFalse(diplomacy.DeclareWar(East, West));
            Assert.IsFalse(diplomacy.DeclareWar(West, West));
            Assert.IsFalse(diplomacy.DeclareWar(West, 7));
            Assert.IsFalse(diplomacy.DeclareWar(-1, East));
            Assert.AreEqual(version, diplomacy.Version);
            Assert.AreEqual(1, declared.Count);
            Assert.IsFalse(diplomacy.AtWar(West, West));
            Assert.IsFalse(diplomacy.AtWar(West, 7));
        }

        [Test]
        public void Peace_EndsTheWar_WhoeverAsks()
        {
            diplomacy.DeclareWar(West, East);
            diplomacy.DeclareWar(North, West);

            Assert.IsTrue(diplomacy.MakePeace(East, West));

            Assert.IsFalse(diplomacy.AtWar(West, East));
            Assert.IsTrue(diplomacy.AtWar(West, North), "The other war goes on.");
            CollectionAssert.AreEqual(new[] { North }, diplomacy.EnemiesOf(West));
            CollectionAssert.AreEqual(new[] { (East, West) }, ended);
            Assert.IsFalse(diplomacy.MakePeace(East, West), "There is no war left to end.");
        }
    }

    public class MusterAndMoveTests
    {
        const int West = WarMap.West, East = WarMap.East;
        WarWorld world;

        [SetUp]
        public void SetUp() => world = new WarWorld();

        [TearDown]
        public void TearDown() => world.Dispose();

        static int P(int x, int y) => WarMap.P(x, y);

        [Test]
        public void AMusteredUnit_IsReadyAtOnce()
        {
            MilitaryUnit unit = world.Forces.Muster(West, P(0, 0), TestRules.Militia);

            Assert.IsNotNull(unit);
            Assert.AreEqual(UnitStatus.Active, unit.Status);
            Assert.AreEqual(1, unit.Readiness, 1e-9);
            Assert.AreEqual(P(0, 0), unit.Province);
            Assert.AreEqual(1, world.Forces.CountOf(West, Service.Army));
            Assert.AreEqual(1000, world.Forces.MenOf(West));
            Assert.AreEqual(10, world.Forces.PowerOf(unit), 1e-9);
            Assert.IsNull(unit.Front);
            Assert.IsFalse(unit.IsMarching);
        }

        [Test]
        public void Mustering_NeedsRoomAndTheCountrysOwnLand()
        {
            world.Settings.armyCapacity = 1;
            Assert.IsNotNull(world.Forces.Muster(West, P(0, 0), TestRules.Militia));

            Assert.IsNull(world.Forces.Muster(West, P(0, 0), TestRules.Militia), "There is room for one.");
            Assert.IsNull(world.Forces.Muster(East, P(0, 0), TestRules.Militia), "East does not hold it.");
        }

        [Test]
        public void SendingAUnitOnLeave_OrDisbandingIt_IsAnnounced()
        {
            MilitaryUnit unit = world.Militia(West, P(0, 0));
            var changed = new List<MilitaryUnit>();
            world.Forces.Changed += changed.Add;

            world.Forces.SetLeave(unit, true);
            world.Forces.Disband(unit);

            CollectionAssert.AreEqual(new[] { unit, unit }, changed);
        }
    }

    public class FrontLineTests
    {
        const int West = WarMap.West, East = WarMap.East;
        WarWorld world;

        [SetUp]
        public void SetUp() => world = new WarWorld();

        [TearDown]
        public void TearDown() => world.Dispose();

        static int P(int x, int y) => WarMap.P(x, y);

        [Test]
        public void AFront_KeepsTheProvincesItsCountryHolds_InTheOrderDrawn()
        {
            Front front = world.Fronts.Create(West, new[] { P(2, 2), P(2, 1), P(3, 1), P(2, 1), -4, 99, P(2, 0) });

            Assert.IsNotNull(front);
            CollectionAssert.AreEqual(new[] { P(2, 2), P(2, 1), P(2, 0) }, front.Line);
            Assert.AreEqual(West, front.Country);
            Assert.AreEqual(FrontOrder.Hold, front.Order);
            Assert.AreEqual("P21 Front", front.Name, "It is named after the province in the middle of its line.");
            CollectionAssert.AreEqual(new[] { front }, world.Fronts.All);
        }

        [Test]
        public void ALineThroughNoneOfTheCountrysLand_MakesNoFront()
        {
            Assert.IsNull(world.Fronts.Create(West, new[] { P(4, 0), P(5, 0) }));
            Assert.IsNull(world.Fronts.Create(West, new int[0]));
            Assert.IsNull(world.Fronts.Create(9, new[] { P(0, 0) }));
            Assert.AreEqual(0, world.Fronts.All.Count);
        }

        [Test]
        public void TwoFrontsOnTheSameProvince_AreToldApartByName()
        {
            Front first = world.Fronts.Create(West, new[] { P(2, 1) });
            Front second = world.Fronts.Create(West, new[] { P(2, 1) });

            Assert.AreEqual("P21 Front", first.Name);
            Assert.AreEqual("P21 Front 2", second.Name);
        }

        [Test]
        public void IdleUnits_AreSpreadAlongTheLine()
        {
            MilitaryUnit a = world.Militia(West, P(0, 1)), b = world.Militia(West, P(0, 1)), c = world.Militia(West, P(0, 1));
            MilitaryUnit training = world.Forces.Begin(West, P(0, 1), TestRules.Militia);
            MilitaryUnit theirs = world.Militia(East, P(5, 1));
            Front front = world.Fronts.Create(West, new[] { P(2, 0), P(2, 1), P(2, 2) });

            Assert.AreEqual(3, world.Fronts.AssignIdle(front));

            CollectionAssert.AreEquivalent(new[] { a, b, c }, front.Units);
            Assert.AreSame(front, a.Front);
            CollectionAssert.AreEqual(new[] { P(2, 0), P(2, 1), P(2, 2) }, new[] { a.Station, b.Station, c.Station });
            Assert.IsNull(training.Front, "A unit still training stays where it is.");
            Assert.IsNull(theirs.Front);
            Assert.IsTrue(a.IsMarching);
            Assert.AreEqual(P(2, 0), a.Destination);
            Assert.AreEqual(0, world.Fronts.AssignIdle(front), "Nobody is left idle.");
        }

        [Test]
        public void OnlyTheArmy_GoesToAFront()
        {
            Front front = world.Fronts.Create(West, new[] { P(2, 1) });
            MilitaryUnit soldier = world.Militia(West, P(0, 0));

            Assert.IsFalse(world.Fronts.Assign(null, front));
            Assert.IsFalse(world.Fronts.Assign(world.Militia(East, P(5, 0)), front), "It belongs to another country.");
            Assert.IsTrue(world.Fronts.Assign(soldier, front));
            Assert.IsFalse(world.Fronts.Assign(soldier, front), "It is there already.");
        }

        [Test]
        public void AUnit_MarchesToItsPlace_AProvinceEveryTwoDays()
        {
            MilitaryUnit unit = world.Militia(West, P(0, 1));
            Front front = world.Fronts.Create(West, new[] { P(2, 1) });
            world.Fronts.Assign(unit, front);

            world.Days(1);
            Assert.AreEqual(P(0, 1), unit.Province);
            world.Days(1);
            Assert.AreEqual(P(1, 1), unit.Province);
            Assert.IsTrue(unit.IsMarching);
            world.Days(2);

            Assert.AreEqual(P(2, 1), unit.Province);
            Assert.IsFalse(unit.IsMarching);
            Assert.AreEqual(-1, unit.Destination);
            CollectionAssert.Contains(world.Forces.UnitsIn(P(2, 1)).ToList(), unit);
            CollectionAssert.DoesNotContain(world.Forces.UnitsIn(P(0, 1)).ToList(), unit);
        }

        [Test]
        public void AMarch_GoesRoundLandTheCountryDoesNotHold()
        {
            // West holds a horseshoe: the left column and the top and bottom rows as far as column 2.
            world.Dispose();
            world = new WarWorld((x, y) => x == 0 || (x <= 2 && y != 1) ? West : East);
            MilitaryUnit unit = world.Militia(West, P(2, 0));
            Front front = world.Fronts.Create(West, new[] { P(2, 2) });
            world.Fronts.Assign(unit, front);

            world.Days(11);
            Assert.AreNotEqual(P(2, 2), unit.Province, "Six provinces round, at two days each.");
            world.Days(1);

            Assert.AreEqual(P(2, 2), unit.Province);
        }

        [Test]
        public void AUnitWithNoWayThrough_StaysWhereItIs()
        {
            world.Dispose();
            world = new WarWorld((x, y) => x == 1 ? East : x < 3 ? West : East);
            MilitaryUnit unit = world.Militia(West, P(0, 1));
            Front front = world.Fronts.Create(West, new[] { P(2, 1) });
            world.Fronts.Assign(unit, front);

            world.Days(10);

            Assert.AreEqual(P(0, 1), unit.Province);
            Assert.IsFalse(unit.IsMarching);
            Assert.AreSame(front, unit.Front);
        }

        [Test]
        public void TakingAUnitOffAFront_StopsItWhereItStands()
        {
            MilitaryUnit unit = world.Militia(West, P(0, 1));
            Front front = world.Fronts.Create(West, new[] { P(2, 1) });
            world.Fronts.Assign(unit, front);
            world.Days(2);

            Assert.IsTrue(world.Fronts.Assign(unit, null));

            Assert.IsNull(unit.Front);
            Assert.AreEqual(-1, unit.Station);
            Assert.IsFalse(unit.IsMarching);
            Assert.AreEqual(0, front.Units.Count);
            world.Days(4);
            Assert.AreEqual(P(1, 1), unit.Province);
            Assert.IsFalse(world.Fronts.Assign(unit, null), "It was not on a front.");
        }

        [Test]
        public void AUnitSentOnLeaveOrDisbanded_LeavesItsFront()
        {
            MilitaryUnit resting = world.Militia(West, P(2, 1)), gone = world.Militia(West, P(2, 1));
            Front front = world.Fronts.Create(West, new[] { P(2, 1) });
            world.Fronts.AssignIdle(front);

            world.Forces.SetLeave(resting, true);
            world.Forces.Disband(gone);

            Assert.AreEqual(0, front.Units.Count);
            Assert.IsNull(resting.Front);
            Assert.IsNull(gone.Front);
        }

        [Test]
        public void DissolvingAFront_FreesItsUnits()
        {
            MilitaryUnit unit = world.Militia(West, P(0, 1));
            Front front = world.Fronts.Create(West, new[] { P(2, 1) });
            world.Fronts.Assign(unit, front);

            Assert.IsTrue(world.Fronts.Dissolve(front));

            Assert.IsNull(unit.Front);
            Assert.IsFalse(unit.IsMarching);
            Assert.IsTrue(front.IsDissolved);
            Assert.AreEqual(0, world.Fronts.All.Count);
            Assert.IsFalse(world.Fronts.Dissolve(front));
            Assert.IsFalse(world.Fronts.Assign(unit, front), "There is no such front any more.");
        }

        [Test]
        public void RedrawingALine_MovesItsUnits()
        {
            MilitaryUnit unit = world.Militia(West, P(2, 1));
            Front front = world.Fronts.Create(West, new[] { P(2, 1) });
            world.Fronts.Assign(unit, front);

            Assert.IsTrue(world.Fronts.Redraw(front, new[] { P(1, 1), P(4, 1) }));

            CollectionAssert.AreEqual(new[] { P(1, 1) }, front.Line);
            Assert.AreEqual(P(1, 1), unit.Station);
            Assert.IsTrue(unit.IsMarching);
            Assert.IsFalse(world.Fronts.Redraw(front, new[] { P(4, 1) }), "A line has to cross the country's own land.");
            CollectionAssert.AreEqual(new[] { P(1, 1) }, front.Line);
        }

        [Test]
        public void MoreUnitsStand_WhereTheEnemyIs()
        {
            world.Diplomacy.DeclareWar(West, East);
            MilitaryUnit a = world.Militia(West, P(1, 0)), b = world.Militia(West, P(1, 0)), c = world.Militia(West, P(1, 0));
            Front front = world.Fronts.Create(West, new[] { P(1, 0), P(2, 0) });

            world.Fronts.AssignIdle(front);

            // P20 touches one enemy province and so counts double.
            int forward = new[] { a, b, c }.Count(unit => unit.Station == P(2, 0));
            Assert.AreEqual(2, forward);
            Assert.IsTrue(world.Fronts.InContact(front));
        }

        [Test]
        public void UnitsAlreadyInPlace_AreLeftThere()
        {
            MilitaryUnit top = world.Militia(West, P(2, 0)), bottom = world.Militia(West, P(2, 2)), spare = world.Militia(West, P(0, 1));
            Front front = world.Fronts.Create(West, new[] { P(2, 2), P(2, 1), P(2, 0) });

            world.Fronts.AssignIdle(front);

            Assert.AreEqual(P(2, 0), top.Station);
            Assert.AreEqual(P(2, 2), bottom.Station);
            Assert.AreEqual(P(2, 1), spare.Station);
            Assert.IsFalse(top.IsMarching);
        }

        [Test]
        public void APath_CanBeTracedAcrossAnyProvincesAllowed()
        {
            var path = new List<int>();

            Assert.IsTrue(world.Fronts.Trace(P(0, 0), P(2, 2), province => world.Territory.OwnerOf(province) == West, path));
            Assert.AreEqual(5, path.Count, "Both ends and the three between.");
            Assert.AreEqual(P(0, 0), path[0]);
            Assert.AreEqual(P(2, 2), path[4]);

            Assert.IsFalse(world.Fronts.Trace(P(0, 0), P(5, 0), province => world.Territory.OwnerOf(province) == West, path));
            Assert.AreEqual(0, path.Count);
        }
    }

    public class BattleTests
    {
        const int West = WarMap.West, East = WarMap.East, North = WarMap.North;
        WarWorld world;
        List<(int province, int from, int to)> taken;
        List<MilitaryUnit> lost;
        List<Front> reached;
        List<(int country, int by)> defeated;

        [SetUp]
        public void SetUp() => Begin();

        [TearDown]
        public void TearDown() => world.Dispose();

        static int P(int x, int y) => WarMap.P(x, y);

        void Begin(Func<int, int, int> owner = null, Action<EconomySettings> adjust = null)
        {
            world?.Dispose();
            world = new WarWorld(owner, adjust);
            taken = new List<(int, int, int)>();
            lost = new List<MilitaryUnit>();
            reached = new List<Front>();
            defeated = new List<(int, int)>();
            world.Fronts.ProvinceTaken += (province, from, to, front) => taken.Add((province, from, to));
            world.Fronts.UnitLost += (unit, province) => lost.Add(unit);
            world.Fronts.LineReached += reached.Add;
            world.Fronts.CountryDefeated += (country, by) => defeated.Add((country, by));
            world.Diplomacy.DeclareWar(West, East);
        }

        /// <summary>A front of West's on the given line, with that many militia in each of its provinces, told to advance.</summary>
        Front Attack(int each, params int[] line)
        {
            foreach (int province in line)
            {
                for (int i = 0; i < each; i++) world.Militia(West, province);
            }

            Front front = world.Fronts.Create(West, line);
            world.Fronts.AssignIdle(front);
            world.Fronts.SetOrder(front, FrontOrder.Advance);
            return front;
        }

        [Test]
        public void AFrontToldToHold_AttacksNothing()
        {
            world.Militia(West, P(2, 1));
            Front front = world.Fronts.Create(West, new[] { P(2, 1) });
            world.Fronts.AssignIdle(front);

            world.Days(10);

            Assert.AreEqual(East, world.Territory.OwnerOf(P(3, 1)));
            Assert.AreEqual(0, world.Fronts.ProgressOf(P(3, 1)), 1e-9);
        }

        [Test]
        public void AnAdvance_TakesAnUndefendedProvince_AndTheLineMovesUp()
        {
            Front front = Attack(1, P(2, 1));
            MilitaryUnit unit = front.Units[0];

            world.Days(1);
            Assert.AreEqual(0.5, world.Fronts.ProgressOf(P(3, 1)), 1e-9);
            Assert.AreEqual(East, world.Territory.OwnerOf(P(3, 1)));
            Assert.IsTrue(unit.Fighting);
            world.Days(1);

            Assert.AreEqual(West, world.Territory.OwnerOf(P(3, 1)));
            CollectionAssert.AreEqual(new[] { (P(3, 1), East, West) }, taken);
            Assert.AreEqual(P(3, 1), unit.Province, "The unit that took it moves in.");
            CollectionAssert.AreEqual(new[] { P(3, 1) }, front.Line, "The line follows the border.");
            Assert.AreEqual(0, world.Fronts.ProgressOf(P(3, 1)), 1e-9);
            Assert.AreEqual(1, unit.Readiness, 1e-9, "Nothing fought back.");
        }

        [Test]
        public void Defenders_SlowAnAdvance()
        {
            Begin(adjust: settings => settings.battleWear = 0);
            Attack(2, P(2, 1));
            world.Militia(East, P(3, 1));

            // Twenty against ten is two parts in three: a third of the full rate, so six days.
            world.Days(5);
            Assert.AreEqual(East, world.Territory.OwnerOf(P(3, 1)));
            Assert.AreEqual(5.0 / 6, world.Fronts.ProgressOf(P(3, 1)), 1e-9);
            world.Days(1);

            Assert.AreEqual(West, world.Territory.OwnerOf(P(3, 1)));
        }

        [Test]
        public void EveryProvince_DefendsItself()
        {
            Begin(adjust: settings => { settings.battleWear = 0; settings.provinceGarrison = 10; });
            Attack(1, P(2, 0));
            Attack(3, P(2, 2));

            world.Days(4);

            Assert.AreEqual(East, world.Territory.OwnerOf(P(3, 0)), "Ten against a garrison of ten gets nowhere.");
            Assert.AreEqual(0, world.Fronts.ProgressOf(P(3, 0)), 1e-9);
            Assert.AreEqual(10, world.Fronts.DefenceOf(P(3, 0)), 1e-9);
            Assert.AreEqual(West, world.Territory.OwnerOf(P(3, 2)), "Thirty against ten takes it in four days.");
        }

        [Test]
        public void Fortifications_MultiplyTheDefence()
        {
            Begin(adjust: settings => settings.battleWear = 0);
            world.Fortify(East, P(3, 1));
            world.Militia(East, P(3, 1));
            Attack(3, P(2, 1));

            Assert.AreEqual(15, world.Fronts.DefenceOf(P(3, 1)), 1e-9, "Ten, and half as much again for one point of defence.");
            world.Days(5);
            Assert.AreEqual(East, world.Territory.OwnerOf(P(3, 1)));
            world.Days(1);
            Assert.AreEqual(West, world.Territory.OwnerOf(P(3, 1)));
        }

        [Test]
        public void ABattle_WearsBothSidesDown_TheWeakerFaster()
        {
            Front front = Attack(2, P(2, 1));
            MilitaryUnit defender = world.Militia(East, P(3, 1));

            world.Days(1);

            // Two parts in three for the attack: the attackers lose a third of twice the day's wear, the defender two thirds.
            Assert.AreEqual(1 - 0.2 / 3, front.Units[0].Readiness, 1e-9);
            Assert.AreEqual(1 - 0.2 / 3, front.Units[1].Readiness, 1e-9);
            Assert.AreEqual(1 - 0.4 / 3, defender.Readiness, 1e-9);
            Assert.IsTrue(defender.Fighting);
            Assert.IsTrue(front.Units[0].Fighting);
        }

        [Test]
        public void MenLostInBattle_AreCounted()
        {
            Front front = Attack(2, P(2, 1));
            world.Militia(East, P(3, 1));

            world.Days(1);

            // Half the readiness lost, in men: a brigade is a thousand.
            Assert.AreEqual(2 * (0.2 / 3) * 1000 * 0.5, world.Fronts.LossesOf(West), 1e-6);
            Assert.AreEqual((0.4 / 3) * 1000 * 0.5, world.Fronts.LossesOf(East), 1e-6);
            Assert.AreEqual(world.Fronts.LossesOf(West), world.Fronts.LossesToday(West), 1e-6);
            world.Fronts.SetOrder(front, FrontOrder.Hold);
            world.Days(1);
            Assert.AreEqual(0, world.Fronts.LossesToday(West), 1e-9, "A quiet day.");
            Assert.Greater(world.Fronts.LossesOf(West), 0);
        }

        [Test]
        public void AnAttackThatIsTooWeak_GetsNowhere_AndLosesWhatItHadGained()
        {
            Begin(adjust: settings => settings.battleWear = 0);
            Front front = Attack(2, P(2, 1));
            world.Militia(East, P(3, 1));
            world.Days(3);
            Assert.AreEqual(0.5, world.Fronts.ProgressOf(P(3, 1)), 1e-9);

            // Three more defenders arrive: twenty against forty is one part in three.
            for (int i = 0; i < 3; i++) world.Militia(East, P(3, 1));
            world.Days(1);
            Assert.AreEqual(0.5 - 0.5 / 3, world.Fronts.ProgressOf(P(3, 1)), 1e-9);

            // And once nobody attacks at all, the ground is won back at the full rate.
            world.Fronts.SetOrder(front, FrontOrder.Hold);
            world.Days(1);
            Assert.AreEqual(0, world.Fronts.ProgressOf(P(3, 1)), 1e-9);
        }

        [Test]
        public void AWornOutUnit_DoesNotAttack()
        {
            Front front = Attack(1, P(2, 1));
            MilitaryUnit defender = world.Militia(East, P(3, 1));
            for (int i = 0; i < 4; i++) world.Militia(East, P(3, 1));

            // Ten against fifty: the attacker loses a sixth of a point a day and stops below three tenths.
            world.Days(30);

            Assert.Less(front.Units[0].Readiness, 0.3);
            Assert.GreaterOrEqual(front.Units[0].Readiness, 0.1 - 1e-9);
            double before = defender.Readiness;
            world.Days(1);
            Assert.AreEqual(before, defender.Readiness, 1e-9);
            Assert.IsFalse(front.Units[0].Fighting);
        }

        [Test]
        public void Readiness_NeverFallsBelowTheLowest()
        {
            Begin(adjust: settings => settings.attackReadiness = 0);
            Front front = Attack(1, P(2, 1));
            for (int i = 0; i < 9; i++) world.Militia(East, P(3, 1));

            world.Days(60);

            Assert.AreEqual(0.1, front.Units[0].Readiness, 1e-9);
        }

        [Test]
        public void AUnitOnTheMarch_DoesNotAttackUntilItArrives()
        {
            MilitaryUnit unit = world.Militia(West, P(1, 1));
            Front front = world.Fronts.Create(West, new[] { P(2, 1) });
            world.Fronts.Assign(unit, front);
            world.Fronts.SetOrder(front, FrontOrder.Advance);

            world.Days(1);
            Assert.AreEqual(0, world.Fronts.ProgressOf(P(3, 1)), 1e-9);
            world.Days(2);

            Assert.AreEqual(P(2, 1), unit.Province);
            Assert.AreEqual(0.5, world.Fronts.ProgressOf(P(3, 1)), 1e-9, "It arrived on the second day and attacked on the third.");
        }

        [Test]
        public void UnitsOnNoFront_StillDefend()
        {
            Begin(adjust: settings => settings.battleWear = 0);
            Attack(1, P(2, 1));
            world.Militia(East, P(3, 1));
            world.Militia(East, P(3, 1));

            world.Days(10);

            Assert.AreEqual(East, world.Territory.OwnerOf(P(3, 1)));
            Assert.AreEqual(20, world.Fronts.DefenceOf(P(3, 1)), 1e-9);
        }

        [Test]
        public void DefendersFallBack_WhenTheirProvinceIsTaken()
        {
            Begin(adjust: settings => settings.battleWear = 0);
            Attack(3, P(2, 1));
            MilitaryUnit defender = world.Militia(East, P(3, 1));

            world.Days(4);

            Assert.AreEqual(West, world.Territory.OwnerOf(P(3, 1)));
            Assert.AreEqual(UnitStatus.Active, defender.Status);
            Assert.AreEqual(East, world.Territory.OwnerOf(defender.Province), "It is on its own country's land.");
            CollectionAssert.Contains(world.Provinces[P(3, 1)].neighbors, defender.Province);
            Assert.AreEqual(0, lost.Count);
        }

        [Test]
        public void DefendersWithNowhereToGo_AreLost()
        {
            // East holds one province, cut off in the middle of West.
            Begin((x, y) => x == 1 && y == 1 ? East : x < 3 ? West : North, settings => settings.battleWear = 0);
            MilitaryUnit defender = world.Militia(East, P(1, 1));
            Attack(3, P(0, 1));

            world.Days(4);

            Assert.AreEqual(West, world.Territory.OwnerOf(P(1, 1)));
            Assert.AreEqual(UnitStatus.Disbanded, defender.Status);
            CollectionAssert.AreEqual(new[] { defender }, lost);
            Assert.AreEqual(0, world.Forces.CountOf(East));
        }

        [Test]
        public void ACountryThatLosesItsLastProvince_IsDefeated()
        {
            Begin((x, y) => x == 1 && y == 1 ? East : x < 3 ? West : North);
            Front front = Attack(1, P(0, 1));

            world.Days(2);

            CollectionAssert.AreEqual(new[] { (East, West) }, defeated);
            Assert.IsFalse(world.Diplomacy.AtWar(West, East), "The war is over.");
            Assert.AreEqual(FrontOrder.Hold, front.Order, "With nobody left to fight, the front holds.");
        }

        [Test]
        public void AnAdvanceToALine_GoesTowardsIt_AndStopsThere()
        {
            Front front = Attack(1, P(2, 1));

            Assert.IsTrue(world.Fronts.SetOrder(front, FrontOrder.AdvanceToLine, new[] { P(4, 1) }));
            CollectionAssert.AreEqual(new[] { P(4, 1) }, front.Objective);
            world.Days(4);

            Assert.AreEqual(West, world.Territory.OwnerOf(P(3, 1)));
            Assert.AreEqual(West, world.Territory.OwnerOf(P(4, 1)));
            CollectionAssert.AreEqual(new[] { front }, reached);
            Assert.AreEqual(FrontOrder.Hold, front.Order);
            Assert.AreEqual(0, front.Objective.Count);
            CollectionAssert.AreEqual(new[] { P(3, 1), P(4, 1) }, front.Line, "P31 still has the enemy on two sides.");

            world.Days(6);
            Assert.AreEqual(2, taken.Count, "It goes no further.");
        }

        [Test]
        public void AnAdvanceToALine_TakesTheLineAndNoMore()
        {
            Front front = Attack(1, P(2, 0), P(2, 1), P(2, 2));

            world.Fronts.SetOrder(front, FrontOrder.AdvanceToLine, new[] { P(3, 0), P(3, 1), P(3, 2) });
            world.Days(8);

            Assert.AreEqual(3, taken.Count);
            CollectionAssert.AreEquivalent(new[] { P(3, 0), P(3, 1), P(3, 2) }, front.Line);
            Assert.AreEqual(East, world.Territory.OwnerOf(P(4, 1)), "Beyond the line is none of its business.");
            Assert.AreEqual(FrontOrder.Hold, front.Order);
        }

        [Test]
        public void AnAdvanceToALine_AttacksOnlyWhatBringsItNearer()
        {
            Front front = Attack(1, P(2, 1));
            world.Fronts.SetOrder(front, FrontOrder.AdvanceToLine, new[] { P(3, 1) });
            world.Days(2);
            Assert.AreEqual(West, world.Territory.OwnerOf(P(3, 1)));

            // Told to go on to P30, it leaves P41 and P32 alone, though they are just as close to hand.
            world.Fronts.SetOrder(front, FrontOrder.AdvanceToLine, new[] { P(3, 0) });
            world.Days(2);

            Assert.AreEqual(West, world.Territory.OwnerOf(P(3, 0)));
            Assert.AreEqual(East, world.Territory.OwnerOf(P(4, 1)));
            Assert.AreEqual(East, world.Territory.OwnerOf(P(3, 2)));
        }

        [Test]
        public void AnAdvanceToALine_NeedsALine()
        {
            Front front = Attack(1, P(2, 1));

            Assert.IsFalse(world.Fronts.SetOrder(front, FrontOrder.AdvanceToLine));
            Assert.IsFalse(world.Fronts.SetOrder(front, FrontOrder.AdvanceToLine, new[] { -1, 400 }));
            Assert.AreEqual(FrontOrder.Advance, front.Order);
        }

        [Test]
        public void ALine_FallsBack_WhenAProvinceOnItIsLost()
        {
            Begin(adjust: settings => settings.battleWear = 0);
            world.Militia(West, P(2, 1));
            Front holding = world.Fronts.Create(West, new[] { P(2, 1) });
            world.Fronts.AssignIdle(holding);

            for (int i = 0; i < 3; i++) world.Militia(East, P(3, 1));
            Front attack = world.Fronts.Create(East, new[] { P(3, 1) });
            world.Fronts.AssignIdle(attack);
            world.Fronts.SetOrder(attack, FrontOrder.Advance);

            // Thirty against ten: four days.
            world.Days(4);

            Assert.AreEqual(East, world.Territory.OwnerOf(P(2, 1)));
            CollectionAssert.AreEquivalent(new[] { P(1, 1), P(2, 0), P(2, 2) }, holding.Line, "The provinces behind the one that fell.");
            Assert.AreEqual(West, world.Territory.OwnerOf(holding.Units[0].Province));
        }

        [Test]
        public void AFrontLeftWithNoLand_IsDissolved()
        {
            Begin((x, y) => x == 1 && y == 1 ? West : East, settings => settings.battleWear = 0);
            MilitaryUnit defender = world.Militia(West, P(1, 1));
            Front holding = world.Fronts.Create(West, new[] { P(1, 1) });
            world.Fronts.AssignIdle(holding);

            for (int i = 0; i < 3; i++) world.Militia(East, P(0, 1));
            Front attack = world.Fronts.Create(East, new[] { P(0, 1) });
            world.Fronts.AssignIdle(attack);
            world.Fronts.SetOrder(attack, FrontOrder.Advance);
            world.Days(4);

            Assert.IsTrue(holding.IsDissolved);
            Assert.AreEqual(UnitStatus.Disbanded, defender.Status);
            CollectionAssert.AreEqual(new[] { (West, East) }, defeated);
        }

        [Test]
        public void NothingIsAttacked_AtPeace()
        {
            world.Diplomacy.MakePeace(West, East);
            Front front = Attack(1, P(2, 1));

            world.Days(4);

            Assert.AreEqual(East, world.Territory.OwnerOf(P(3, 1)));
            Assert.IsFalse(world.Fronts.InContact(front));
        }

        [Test]
        public void Peace_SetsAdvancingFrontsToHold()
        {
            Front front = Attack(1, P(2, 1));
            world.Days(1);

            world.Diplomacy.MakePeace(West, East);

            Assert.AreEqual(FrontOrder.Hold, front.Order);
            world.Days(3);
            Assert.AreEqual(East, world.Territory.OwnerOf(P(3, 1)));
            Assert.AreEqual(0, world.Fronts.ProgressOf(P(3, 1)), 1e-9);
        }

        [Test]
        public void Peace_StopsTheFightingAtOnce()
        {
            Front front = Attack(2, P(2, 1));
            MilitaryUnit defender = world.Militia(East, P(3, 1));
            world.Days(1);
            Assert.IsTrue(front.Units[0].Fighting && defender.Fighting, "They should have been fighting.");
            CollectionAssert.Contains(world.Fronts.Contested, P(3, 1));

            world.Diplomacy.MakePeace(West, East);

            Assert.IsFalse(front.Units[0].Fighting || front.Units[1].Fighting || defender.Fighting);
            CollectionAssert.IsEmpty(world.Fronts.Contested);
            Assert.AreEqual(0, world.Fronts.ProgressOf(P(3, 1)), 1e-9);
        }

        [Test]
        public void PeaceWithOneEnemy_LeavesTheFightWithAnother()
        {
            // North holds the top of East's first column, so West's line faces them both.
            Begin((x, y) => x < 3 ? West : x == 3 && y == 0 ? North : East);
            world.Diplomacy.DeclareWar(West, North);
            Front front = Attack(2, P(2, 0), P(2, 1));
            MilitaryUnit northern = world.Militia(North, P(3, 0)), eastern = world.Militia(East, P(3, 1));
            world.Days(1);
            CollectionAssert.AreEquivalent(new[] { P(3, 0), P(3, 1) }, world.Fronts.Contested);

            world.Diplomacy.MakePeace(West, East);

            CollectionAssert.AreEquivalent(new[] { P(3, 0) }, world.Fronts.Contested);
            Assert.IsTrue(northern.Fighting);
            Assert.IsFalse(eastern.Fighting);
            Assert.AreEqual(FrontOrder.Advance, front.Order, "It still has an enemy in front of it.");
        }

        [Test]
        public void TwoFrontsOnTheSameProvince_AddTheirStrength()
        {
            Begin(adjust: settings => settings.battleWear = 0);
            world.Militia(East, P(3, 1));
            world.Militia(East, P(3, 1));
            Attack(1, P(2, 1));
            Front second = world.Fronts.Create(West, new[] { P(2, 1) });
            world.Fronts.Assign(world.Militia(West, P(2, 1)), second);
            world.Fronts.Assign(world.Militia(West, P(2, 1)), second);
            world.Fronts.SetOrder(second, FrontOrder.Advance);

            world.Days(1);

            // Thirty against twenty is three parts in five.
            Assert.AreEqual(0.5 * (2 * 0.6 - 1), world.Fronts.ProgressOf(P(3, 1)), 1e-9);
        }

        [Test]
        public void AFront_KnowsItsStrengthAndWhatFacesIt()
        {
            Front front = Attack(2, P(2, 1));
            world.Militia(East, P(3, 1));
            world.Militia(East, P(5, 1));

            Assert.AreEqual(20, world.Fronts.PowerOf(front), 1e-9);
            Assert.AreEqual(10, world.Fronts.EnemyPowerFacing(front), 1e-9, "Only what stands across the line.");
        }

        [Test]
        public void WhatFacesAFront_IsTheArmyOnly()
        {
            Front front = Attack(2, P(2, 1));
            world.Militia(East, P(3, 1));
            world.Build(East, P(3, 1), TestRules.Strip);
            Assert.IsNotNull(world.Forces.Muster(East, P(3, 1), TestRules.Flyers), "It should have been possible to muster the air wing.");

            Assert.AreEqual(10, world.Fronts.EnemyPowerFacing(front), 1e-9, "An air wing holds no ground.");
        }
    }
}
