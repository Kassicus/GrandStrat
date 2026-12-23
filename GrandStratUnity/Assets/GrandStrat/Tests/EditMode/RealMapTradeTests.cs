using System;
using System.Collections.Generic;
using System.Linq;
using GrandStrat.EditorTools;
using GrandStrat.Map;
using GrandStrat.Simulation;
using NUnit.Framework;
using UnityEditor;

namespace GrandStrat.Tests
{
    /// <summary>
    /// Checks resources and trade as a game starts them: the rules asset on the baked map, with
    /// trade settled, the standing armies raised, and trade settled again for what the armies burn.
    /// </summary>
    public class RealMapTradeTests
    {
        WorldMapData data;
        RuleSet rules;
        Territory territory;
        WorldEconomy economy;
        Trade trade;
        readonly List<string> problems = new List<string>();

        [OneTimeSetUp]
        public void Load()
        {
            data = AssetDatabase.LoadAssetAtPath<WorldMapData>(NaturalEarthImporter.DataAssetPath);
            Assert.IsNotNull(data, "No baked map. Run GrandStrat > World Map > Rebuild Map Data.");

            var asset = AssetDatabase.LoadAssetAtPath<GameRules>(WorldMapSceneBuilder.RulesPath);
            Assert.IsNotNull(asset, "No rules asset. Run GrandStrat > Rules > Create Game Rules Asset.");
            rules = asset.Rules;

            economy = NewWorld(out territory, problems);
            trade = economy.Trade;
        }

        [OneTimeTearDown]
        public void Unload()
        {
            economy?.Dispose();
        }

        /// <summary>The world as a game starts it.</summary>
        WorldEconomy NewWorld(out Territory land, List<string> found = null)
        {
            land = data.CreateTerritory(data.LoadGeometry());
            ResourceMap map = ResourceMap.Create(rules, data.provinces, data.countries, found);
            var world = new WorldEconomy(data.provinces, land, new EconomySettings(), rules, map);
            world.SettleTrade();
            if (world.MusterStandingArmies() > 0) world.SettleTrade();
            return world;
        }

        int Country(string id)
        {
            int index = data.IndexOf(id);
            Assert.GreaterOrEqual(index, 0, $"{id} is not on the map.");
            return index;
        }

        int Resource(string id)
        {
            int index = rules.IndexOfResource(id);
            Assert.GreaterOrEqual(index, 0, $"The rules asset has no resource '{id}'. Run GrandStrat > Rules > Create Game Rules Asset.");
            return index;
        }

        IEnumerable<int> CountriesWithLand()
        {
            return Enumerable.Range(0, data.Count).Where(c => territory.ProvincesOf(c).Count > 0);
        }

        [Test]
        public void TheRulesAsset_HasResourcesAndTheWorksThatRaiseThem()
        {
            Assert.Greater(rules.resources.Count, 0, "The asset has no resources. Run GrandStrat > Rules > Create Game Rules Asset.");
            Assert.IsTrue(trade.Active);
            Assert.IsTrue(rules.buildings.Any(b => b.effects.Any(e => e.kind == EffectKind.Extraction)),
                "Nothing that can be built raises what a province yields.");
        }

        [Test]
        public void EveryDeposit_IsSomewhereOnTheMap()
        {
            CollectionAssert.IsEmpty(problems);
        }

        [Test]
        public void TheWorld_MakesAtLeastWhatItNeeds()
        {
            for (int r = 0; r < trade.ResourceCount; r++)
            {
                double made = CountriesWithLand().Sum(c => trade.ProductionOf(c, r));
                double needed = CountriesWithLand().Sum(c => trade.NeedOf(c, r));
                Assert.Greater(needed, 0, rules.resources[r].name);
                Assert.GreaterOrEqual(made, needed, rules.resources[r].name);
            }
        }

        [Test]
        public void AsAGameStarts_NobodyIsShortOfAnything()
        {
            var shortOf = new List<string>();
            foreach (int c in CountriesWithLand())
            {
                for (int r = 0; r < trade.ResourceCount; r++)
                {
                    if (trade.IsShort(c, r)) shortOf.Add($"{data[c].name}: {rules.resources[r].name} {trade.SupplyOf(c, r):0.00}");
                }
            }

            CollectionAssert.IsEmpty(shortOf);
        }

        [Test]
        public void Oil_IsSoldByThoseWhoHaveIt_AndBoughtByThoseWhoDoNot()
        {
            int oil = Resource("oil");
            Assert.Greater(trade.ExportsOf(Country("SAU"), oil), 0, "Saudi Arabia");
            Assert.Greater(trade.ExportsOf(Country("RUS"), oil), 0, "Russia");

            foreach (string id in new[] { "JPN", "DEU" })
            {
                int buyer = Country(id);
                Assert.Greater(trade.ImportsOf(buyer, oil), 0.9 * trade.NeedOf(buyer, oil), id);
                Assert.AreEqual(0, trade.ExportsOf(buyer, oil), 1e-9, id);
            }
        }

        [Test]
        public void TheGreatProducers_SellWhatTheyAreKnownFor()
        {
            Assert.Greater(trade.ExportsOf(Country("CHN"), Resource("rare")), 0, "China, rare earths");
            Assert.Greater(trade.ExportsOf(Country("AUS"), Resource("metals")), 0, "Australia, metals");
            Assert.Greater(trade.ExportsOf(Country("UKR"), Resource("grain")), 0, "Ukraine, grain");
        }

        [Test]
        public void Nobody_SpendsMoreThanAQuarterOfItsIncomeOnWhatItBuys()
        {
            var spenders = new List<string>();
            foreach (int c in CountriesWithLand())
            {
                double income = economy.MonthlyIncomeOf(c), spent = -trade.BalanceOf(c);
                if (income > 0 && spent > 0.25 * income) spenders.Add($"{data[c].name}: {spent / income:P0}");
            }

            CollectionAssert.IsEmpty(spenders);
        }

        [Test]
        public void WhatBuyersPay_IsWhatSellersEarn()
        {
            double paid = 0, sum = 0;
            for (int c = 0; c < data.Count; c++)
            {
                double balance = trade.BalanceOf(c);
                sum += balance;
                if (balance < 0) paid -= balance;
            }

            Assert.Greater(paid, 0);
            Assert.AreEqual(0, sum, paid * 1e-9);
        }

        [Test]
        public void EveryRoute_RunsBetweenTwoCountriesWithLand_AndNoneRunsBothWays()
        {
            var seen = new HashSet<(int, int, int)>();
            foreach (TradeRoute route in trade.Routes)
            {
                Assert.AreNotEqual(route.Exporter, route.Importer);
                Assert.Greater(territory.ProvincesOf(route.Exporter).Count, 0, data[route.Exporter].name);
                Assert.Greater(territory.ProvincesOf(route.Importer).Count, 0, data[route.Importer].name);
                Assert.IsTrue(seen.Add((route.Exporter, route.Importer, route.Resource)), "The same route twice.");
                Assert.GreaterOrEqual(route.Amount, 0);
            }

            Assert.Greater(seen.Count, 0);
        }

        [Test]
        public void AWarWithItsSupplier_SendsABuyerElsewhere()
        {
            WorldEconomy world = NewWorld(out _);
            try
            {
                Trade market = world.Trade;
                int oil = Resource("oil"), japan = Country("JPN");

                TradeRoute biggest = market.Routes
                    .Where(route => route.Importer == japan && route.Resource == oil)
                    .OrderByDescending(route => route.Amount)
                    .First();
                int supplier = biggest.Exporter;
                Assert.Greater(biggest.Amount, 0);

                Assert.IsTrue(world.Diplomacy.DeclareWar(japan, supplier));
                world.SettleTrade();

                Assert.IsNull(market.Find(supplier, japan, oil), "Japan still buys from the country it is at war with.");
                Assert.IsFalse(market.Routes.Any(route => route.Importer == supplier && route.Exporter == japan), "And still sells to it.");
                Assert.Greater(market.SupplyOf(japan, oil), Trade.ShortBelow, "Japan found no other seller.");
            }
            finally
            {
                world.Dispose();
            }
        }
    }
}
