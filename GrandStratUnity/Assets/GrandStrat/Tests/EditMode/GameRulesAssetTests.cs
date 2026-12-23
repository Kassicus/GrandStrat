using System.Collections.Generic;
using System.Linq;
using GrandStrat.EditorTools;
using GrandStrat.Map;
using GrandStrat.Simulation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GrandStrat.Tests
{
    /// <summary>Checks the rules asset the game ships with.</summary>
    public class GameRulesAssetTests
    {
        [Test]
        public void TheRulesAsset_IsThereAndSound()
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameRules>(WorldMapSceneBuilder.RulesPath);
            Assert.IsNotNull(asset, "No rules asset. Run GrandStrat > Rules > Create Game Rules Asset.");

            CollectionAssert.IsEmpty(asset.Rules.Validate());
            Assert.Greater(asset.Rules.technologies.Count, 0);
            Assert.Greater(asset.Rules.buildings.Count, 0);
            Assert.Greater(asset.Rules.units.Count, 0, "The asset has no units. Run GrandStrat > Rules > Create Game Rules Asset.");
        }

        [Test]
        public void Rules_SurviveBeingSaved()
        {
            var asset = ScriptableObject.CreateInstance<GameRules>();
            var copy = ScriptableObject.CreateInstance<GameRules>();
            try
            {
                asset.ResetToDefaults();
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(asset), copy);

                RuleSet saved = copy.Rules, original = DefaultRules.Create();
                CollectionAssert.IsEmpty(saved.Validate());
                Assert.AreEqual(original.technologies.Count, saved.technologies.Count);
                Assert.AreEqual(original.buildings.Count, saved.buildings.Count);
                Assert.AreEqual(original.units.Count, saved.units.Count);

                for (int u = 0; u < original.units.Count; u++)
                {
                    UnitType was = original.units[u], now = saved.units[u];
                    Assert.AreEqual(was.id, now.id);
                    Assert.AreEqual(was.name, now.name);
                    Assert.AreEqual(was.service, now.service);
                    Assert.AreEqual(was.technology, now.technology);
                    Assert.AreEqual(was.men, now.men);
                    Assert.AreEqual(was.cost, now.cost);
                    Assert.AreEqual(was.upkeep, now.upkeep);
                    Assert.AreEqual(was.months, now.months);
                    Assert.AreEqual(was.power, now.power);
                    Assert.AreEqual(was.coastal, now.coastal);
                }

                for (int t = 0; t < original.technologies.Count; t++)
                {
                    Assert.AreEqual(original.technologies[t].id, saved.technologies[t].id);
                    Assert.AreEqual(original.technologies[t].cost, saved.technologies[t].cost);
                    Assert.AreEqual(original.technologies[t].branch, saved.technologies[t].branch);
                    CollectionAssert.AreEqual(original.technologies[t].requires, saved.technologies[t].requires);
                }

                for (int b = 0; b < original.buildings.Count; b++)
                {
                    BuildingType was = original.buildings[b], now = saved.buildings[b];
                    Assert.AreEqual(was.id, now.id);
                    Assert.AreEqual(was.technology, now.technology);
                    Assert.AreEqual(was.cost, now.cost);
                    Assert.AreEqual(was.costShare, now.costShare);
                    Assert.AreEqual(was.months, now.months);
                    Assert.AreEqual(was.maxLevel, now.maxLevel);
                    Assert.AreEqual(was.countryLimit, now.countryLimit);
                    Assert.AreEqual(was.coastal, now.coastal);
                    CollectionAssert.AreEqual(was.effects.Select(e => (e.kind, e.amount)), now.effects.Select(e => (e.kind, e.amount)));
                }
            }
            finally
            {
                Object.DestroyImmediate(asset);
                Object.DestroyImmediate(copy);
            }
        }
    }

    /// <summary>Checks that the rules and the economy's numbers make a playable start on the real map.</summary>
    public class RealMapEconomyTests
    {
        WorldMapData data;
        Territory territory;
        RuleSet rules;
        WorldEconomy economy;

        [OneTimeSetUp]
        public void Load()
        {
            data = AssetDatabase.LoadAssetAtPath<WorldMapData>(NaturalEarthImporter.DataAssetPath);
            Assert.IsNotNull(data, "No baked map. Run GrandStrat > World Map > Rebuild Map Data.");

            var asset = AssetDatabase.LoadAssetAtPath<GameRules>(WorldMapSceneBuilder.RulesPath);
            Assert.IsNotNull(asset, "No rules asset. Run GrandStrat > Rules > Create Game Rules Asset.");
            rules = asset.Rules;

            territory = data.CreateTerritory(data.LoadGeometry());
            economy = new WorldEconomy(data.provinces, territory, new EconomySettings(), rules);
        }

        [OneTimeTearDown]
        public void Unload()
        {
            economy?.Dispose();
        }

        int Country(string id)
        {
            int index = data.IndexOf(id);
            Assert.GreaterOrEqual(index, 0, $"{id} is not on the map.");
            return index;
        }

        int RichestProvinceOf(int country)
        {
            return territory.ProvincesOf(country).OrderByDescending(p => data.provinces[p].gdpMillionsUsd).First();
        }

        [Test]
        public void EveryCountryWithLand_DoesResearch()
        {
            for (int c = 0; c < data.Count; c++)
            {
                bool hasLand = territory.ProvincesOf(c).Count > 0;
                Assert.AreEqual(hasLand, economy.ResearchRateOf(c) > 0, data[c].name);
            }
        }

        [Test]
        public void RicherCountries_StartFurtherAlong()
        {
            Research research = economy.Research;
            int america = research.ResearchedCount(Country("USA"));
            int france = research.ResearchedCount(Country("FRA"));
            int burundi = research.ResearchedCount(Country("BDI"));

            Assert.Greater(america, france);
            Assert.Greater(france, burundi);
            Assert.GreaterOrEqual(france, 4, "A large economy should start with the first tier behind it.");

            for (int c = 0; c < data.Count; c++)
            {
                Assert.Less(research.ResearchedCount(c), research.TechnologyCount, $"{data[c].name} has nothing left to research.");
            }
        }

        [Test]
        public void NobodyStartsWithAnythingBuilt()
        {
            for (int p = 0; p < data.provinces.Count; p++)
            {
                Assert.IsFalse(economy.Infrastructure.HasAny(p), data.provinces[p].name);
            }
        }

        [TestCase("USA")]
        [TestCase("CHN")]
        [TestCase("FRA")]
        [TestCase("BRA")]
        [TestCase("NGA")]
        public void ALargeCountry_CanBuildFromTheFirstDay(string id)
        {
            int country = Country(id);
            int province = RichestProvinceOf(country);

            foreach (string building in new[] { "roads", "university", "armybase" })
            {
                Assert.AreEqual(BuildBlock.None, economy.CheckBuild(country, province, rules.IndexOfBuilding(building)),
                    $"{building} in {data.provinces[province].name}");
            }
        }

        [Test]
        public void TheCostliestBuildings_AreOutOfReachOfTheSmallest()
        {
            int country = Country("BDI");
            int province = RichestProvinceOf(country);

            Assert.AreEqual(BuildBlock.CannotAfford, economy.CheckBuild(country, province, rules.IndexOfBuilding("armybase")));
        }

        // ---- Forces ----

        int Unit(string id)
        {
            int index = rules.IndexOfUnit(id);
            Assert.GreaterOrEqual(index, 0, $"The rules have no unit '{id}'.");
            return index;
        }

        [TestCase("USA")]
        [TestCase("CHN")]
        [TestCase("FRA")]
        [TestCase("IND")]
        [TestCase("NGA")]
        [TestCase("BDI")]
        public void AnyCountryOfSomeSize_CanRaiseAndKeepADivision(string id)
        {
            int country = Country(id), infantry = Unit("infantry");
            int province = RichestProvinceOf(country);

            Assert.AreEqual(RaiseBlock.None, economy.CheckRaise(country, province, infantry), data.provinces[province].name);
            Assert.Less(economy.UpkeepOfType(country, infantry), economy.MonthlyIncomeOf(country) / 4,
                "One division should take well under a quarter of a month's income.");
        }

        [TestCase("CHN", 50, 80)]
        [TestCase("USA", 25, 40)]
        [TestCase("RUS", 18, 30)]
        [TestCase("FRA", 12, 20)]
        [TestCase("BEL", 6, 12)]
        [TestCase("LUX", 4, 6)]
        public void RoomForTheArmy_IsInKeepingWithACountrysPeople(string id, int least, int most)
        {
            Assert.That(economy.Forces.CapacityOf(Country(id), Service.Army), Is.InRange((double)least, (double)most));
        }

        [TestCase("USA")]
        [TestCase("CHN")]
        [TestCase("RUS")]
        [TestCase("BRA")]
        public void TheArmyALargeCountryStartsWith_IsSpreadAcrossIt(string id)
        {
            var settings = new EconomySettings();
            var fresh = new WorldEconomy(data.provinces, data.CreateTerritory(data.LoadGeometry()), settings, rules);
            try
            {
                fresh.MusterStandingArmies();

                int country = Country(id);
                List<MilitaryUnit> units = fresh.Forces.Units.Where(unit => unit.Country == country).ToList();
                int provinces = fresh.Territory.ProvincesOf(country).Count;

                Assert.GreaterOrEqual(units.Count, 15, "A large country starts with an army to match.");
                Assert.AreEqual(System.Math.Min(units.Count, provinces), units.Select(unit => unit.Province).Distinct().Count(),
                    "One to a province while there are provinces to spare.");
                Assert.LessOrEqual(fresh.UpkeepOf(country), fresh.MonthlyIncomeOf(country) * settings.standingArmyBudget + 1e-6);
            }
            finally
            {
                fresh.Dispose();
            }
        }

        [Test]
        public void ASoldier_CostsFarMoreInARichCountry()
        {
            int infantry = Unit("infantry");

            double rich = economy.UpkeepOfType(Country("USA"), infantry);
            double poor = economy.UpkeepOfType(Country("BDI"), infantry);

            Assert.That(rich, Is.InRange(100.0, 250.0), "A US infantry division, $M a month.");
            Assert.That(poor, Is.InRange(0.5, 5.0), "A Burundian one.");
        }

        [TestCase("USA")]
        [TestCase("FRA")]
        [TestCase("IND")]
        [TestCase("BDI")]
        public void ACountrysWholeIncome_KeepsAnArmyInKeepingWithItsPeople(string id)
        {
            int country = Country(id);

            double divisions = economy.MonthlyIncomeOf(country) / economy.UpkeepOfType(country, Unit("infantry"));
            double millions = economy.PopulationOf(country) / 1e6;

            // Pay follows output per head, so the number comes out near one division for each million people.
            Assert.That(divisions / millions, Is.InRange(0.3, 3.0), $"{divisions:0} divisions for {millions:0} million people.");
        }

        [Test]
        public void TheSmallestCountries_HaveNotTheMenForADivision()
        {
            int country = Country("LUX");

            Assert.AreEqual(RaiseBlock.NoManpower,
                economy.CheckRaise(country, RichestProvinceOf(country), Unit("infantry")));
        }

        [Test]
        public void HeavierUnits_CostMoreToKeep_AndTheNavyAndAirForceNeedBases()
        {
            int usa = Country("USA");
            int province = territory.ProvincesOf(usa).Where(p => data.provinces[p].coastal)
                .OrderByDescending(p => data.provinces[p].gdpMillionsUsd).First();

            Assert.Less(economy.UpkeepOfType(usa, Unit("infantry")), economy.UpkeepOfType(usa, Unit("mechanised")));
            Assert.Less(economy.UpkeepOfType(usa, Unit("mechanised")), economy.UpkeepOfType(usa, Unit("armoured")));
            Assert.Less(economy.UpkeepOfType(usa, Unit("squadron")), economy.UpkeepOfType(usa, Unit("carriergroup")));

            foreach (string unit in new[] { "squadron", "airwing" })
            {
                RaiseBlock block = economy.CheckRaise(usa, province, Unit(unit));
                Assert.That(block, Is.EqualTo(RaiseBlock.NoCapacity).Or.EqualTo(RaiseBlock.NotResearched), unit);
            }
        }

        [Test]
        public void ADivisionOnLeave_SavesMoneyAndIsWeakerForIt()
        {
            var fresh = new WorldEconomy(data.provinces, data.CreateTerritory(data.LoadGeometry()), new EconomySettings(), rules);
            try
            {
                int country = Country("FRA"), infantry = Unit("infantry");
                MilitaryUnit unit = fresh.TryRaise(country, RichestProvinceOf(country), infantry);
                Assert.IsNotNull(unit);
                for (int month = 0; month < rules.units[infantry].months; month++) fresh.AdvanceMonth();
                Assert.AreEqual(UnitStatus.Active, unit.Status);

                double full = fresh.UpkeepOf(unit), power = fresh.Forces.PowerOf(unit);
                Assert.IsTrue(fresh.SetLeave(unit, true));
                for (int month = 0; month < 12; month++) fresh.AdvanceMonth();

                Assert.Less(fresh.UpkeepOf(unit), full * 0.5);
                Assert.Less(fresh.Forces.PowerOf(unit), power * 0.5);
                Assert.Greater(fresh.Forces.PowerOf(unit), 0);

                // Leave is a saving, never a bargain: it gives up more strength than money.
                Assert.Less(fresh.Forces.PowerOf(unit) / power, fresh.UpkeepOf(unit) / full);
            }
            finally
            {
                fresh.Dispose();
            }
        }

        [Test]
        public void ARoadNetwork_PaysForItselfInGoodTime()
        {
            var fresh = new WorldEconomy(data.provinces, data.CreateTerritory(data.LoadGeometry()), new EconomySettings(), rules);
            try
            {
                int country = Country("FRA");
                int province = RichestProvinceOf(country);
                int roads = rules.IndexOfBuilding("roads");

                double before = fresh.IncomeOf(country);
                double cost = fresh.Infrastructure.CostOf(province, roads);
                Assert.IsTrue(fresh.TryBuild(country, province, roads));
                for (int month = 0; month < rules.buildings[roads].months; month++) fresh.AdvanceMonth();

                Assert.AreEqual(1, fresh.Infrastructure.LevelOf(province, roads));
                double gain = fresh.IncomeOf(country) - before;
                Assert.Greater(gain, 0);
                Assert.That(cost / gain, Is.InRange(2.0, 12.0), "Years for the first level to pay for itself.");
            }
            finally
            {
                fresh.Dispose();
            }
        }
    }
}
