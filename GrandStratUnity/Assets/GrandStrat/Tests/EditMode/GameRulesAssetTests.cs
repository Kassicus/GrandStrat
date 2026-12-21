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
