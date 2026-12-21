using System.Linq;
using GrandStrat.EditorTools;
using NUnit.Framework;

namespace GrandStrat.Tests
{
    /// <summary>How a country's people and output are shared out among its provinces when the map is baked.</summary>
    public class ProvinceEconomyModelTests
    {
        static ProvinceEconomyModel.Province Province(int country, double areaKm2, double settlement = 0, double latitude = 0)
        {
            return new ProvinceEconomyModel.Province { country = country, areaKm2 = areaKm2, settlement = settlement, latitude = latitude };
        }

        static ProvinceEconomyModel.Result Estimate(
            long population, double gdp, ProvinceEconomyOptions options, params ProvinceEconomyModel.Province[] provinces)
        {
            return ProvinceEconomyModel.Estimate(new[] { population }, new[] { gdp }, provinces, options);
        }

        /// <summary>
        /// Settings that make the sums easy to follow: the countryside's people are shared out by the
        /// square root of (land × townspeople), land without towns holds nobody, and nothing is capped.
        /// </summary>
        static ProvinceEconomyOptions Plain()
        {
            return new ProvinceEconomyOptions
            {
                maxUrbanShare = 1,
                landExponent = 0.5,
                townExponent = 0.5,
                emptyLandShare = 0,
                ruralDensityCap = double.MaxValue,
            };
        }

        [Test]
        public void Provinces_AddUpToTheirCountry()
        {
            ProvinceEconomyModel.Result result = Estimate(1000003, 7000, null,
                Province(0, 5000, settlement: 400000),
                Province(0, 9000, settlement: 30000),
                Province(0, 700));

            Assert.AreEqual(1000003, result.population.Sum(), "People are whole, and none may go missing in the rounding.");
            Assert.AreEqual(7000, result.gdpMillionsUsd.Sum(), 1e-6);
            Assert.IsTrue(result.population.All(p => p > 0));
            Assert.IsTrue(result.gdpMillionsUsd.All(g => g > 0));
            Assert.Greater(result.population[0], result.population[1]);
            Assert.Greater(result.population[1], result.population[2]);
        }

        [Test]
        public void EachCountry_IsSharedOutOnItsOwn()
        {
            ProvinceEconomyModel.Result result = ProvinceEconomyModel.Estimate(
                new long[] { 900, 0, 50 },
                new double[] { 90, 0, 5 },
                new[] { Province(0, 100), Province(2, 100), Province(0, 100), Province(1, 100) });

            CollectionAssert.AreEqual(new long[] { 450, 50, 450, 0 }, result.population);
            CollectionAssert.AreEqual(new double[] { 45, 5, 45, 0 }, result.gdpMillionsUsd);
        }

        [Test]
        public void TownsDrawTheCountrysideToo()
        {
            // 400,000 of the million live in the listed towns, nine in ten of them in the first province.
            // The other 600,000 live around the towns: with equal land, three to one.
            ProvinceEconomyModel.Result result = Estimate(1000000, 100, Plain(),
                Province(0, 5000, settlement: 360000),
                Province(0, 5000, settlement: 40000));

            CollectionAssert.AreEqual(new long[] { 360000 + 450000, 40000 + 150000 }, result.population);
        }

        [Test]
        public void MoreLand_HoldsMoreOfTheCountryside()
        {
            // The same towns, but the second province has nine times the land: now the countryside is split evenly.
            ProvinceEconomyModel.Result result = Estimate(1000000, 100, Plain(),
                Province(0, 1000, settlement: 360000),
                Province(0, 9000, settlement: 40000));

            CollectionAssert.AreEqual(new long[] { 360000 + 300000, 40000 + 300000 }, result.population);
        }

        [Test]
        public void LandWithoutATown_StillHoldsPeople()
        {
            // Land counts as if it held townspeople at a hundredth of the country's density: here 100
            // people per km², so 5,000 for each province. That sets the weights at √(405,000) to √(5,000): nine to one.
            ProvinceEconomyOptions options = Plain();
            options.emptyLandShare = 0.01;
            ProvinceEconomyModel.Result result = Estimate(1000000, 100, options,
                Province(0, 5000, settlement: 400000),
                Province(0, 5000));

            CollectionAssert.AreEqual(new long[] { 400000 + 540000, 60000 }, result.population);
        }

        [Test]
        public void ACountryWithNoListedPlaces_IsSpreadOverItsLand()
        {
            ProvinceEconomyOptions options = Plain();
            options.emptyLandShare = 0.01;
            ProvinceEconomyModel.Result result = Estimate(3000, 30, options, Province(0, 2000), Province(0, 1000));

            CollectionAssert.AreEqual(new long[] { 2000, 1000 }, result.population);
            Assert.AreEqual(20, result.gdpMillionsUsd[0], 1e-9);
        }

        [Test]
        public void ByDefault_SizeMattersLessThanTowns()
        {
            // Sixteen times the land, but not sixteen times the people.
            ProvinceEconomyModel.Result land = Estimate(1000000, 100, null, Province(0, 16000), Province(0, 1000));
            Assert.Greater(land.population[0], 8 * land.population[1]);
            Assert.Less(land.population[0], 16 * land.population[1]);

            // A sixteenth of the land with four times the townspeople still comes out ahead.
            ProvinceEconomyModel.Result towns = Estimate(1000000, 100, null,
                Province(0, 1000, settlement: 200000),
                Province(0, 16000, settlement: 50000));
            Assert.Greater(towns.population[0], towns.population[1]);
        }

        [Test]
        public void ListedPlaces_CannotHoldMoreThanMostOfTheCountry()
        {
            // The places list counts whole urban areas, sometimes twice, so it can add up to more people
            // than the country has. It is scaled back to 85% of them: 765,000 and 85,000 here. The
            // remaining 150,000 follow the towns three to one.
            ProvinceEconomyOptions options = Plain();
            options.maxUrbanShare = 0.85;
            ProvinceEconomyModel.Result result = Estimate(1000000, 100, options,
                Province(0, 5000, settlement: 1800000),
                Province(0, 5000, settlement: 200000));

            CollectionAssert.AreEqual(new long[] { 765000 + 112500, 85000 + 37500 }, result.population);
        }

        [Test]
        public void TheCountryside_OnlyHoldsSoMany()
        {
            // A city district of 10 km² would draw most of the countryside's 600,000 people by its
            // townspeople alone. But countryside holds 1,500 to the square kilometre at most, which is
            // 15,000 here: the rest live in the province around it.
            ProvinceEconomyOptions options = new ProvinceEconomyOptions { maxUrbanShare = 1 };
            ProvinceEconomyModel.Result result = Estimate(1000000, 100, options,
                Province(0, 10, settlement: 400000),
                Province(0, 10000));

            CollectionAssert.AreEqual(new long[] { 400000 + 15000, 585000 }, result.population);
        }

        [Test]
        public void ACountryThatIsAllCity_HoldsItsPeopleAnyway()
        {
            ProvinceEconomyOptions options = new ProvinceEconomyOptions { maxUrbanShare = 0.5 };
            ProvinceEconomyModel.Result result = Estimate(1000000, 100, options,
                Province(0, 10, settlement: 900000),
                Province(0, 30, settlement: 900000));

            // Half the people are townspeople, split evenly. The countryside's limit leaves room for
            // 15,000 and 45,000 of the others; with nowhere else to go, the rest are shared out the same way.
            Assert.AreEqual(1000000, result.population.Sum());
            Assert.AreEqual(250000 + 125000, result.population[0]);
            Assert.AreEqual(250000 + 375000, result.population[1]);
        }

        [Test]
        public void TheFarNorth_HoldsFewPeople()
        {
            // Beyond 62 degrees, land counts for a fiftieth of what it does in the temperate zone.
            ProvinceEconomyOptions options = Plain();
            options.emptyLandShare = 0.01;

            ProvinceEconomyModel.Result north = Estimate(5100, 51, options, Province(0, 1000, latitude: 72), Province(0, 1000, latitude: 40));
            CollectionAssert.AreEqual(new long[] { 100, 5000 }, north.population);

            ProvinceEconomyModel.Result south = Estimate(5100, 51, options, Province(0, 1000, latitude: -72), Province(0, 1000, latitude: -40));
            CollectionAssert.AreEqual(new long[] { 100, 5000 }, south.population);

            // Halfway between 50 and 62 degrees it counts for a little over half.
            ProvinceEconomyModel.Result between = Estimate(1510, 15, options, Province(0, 1000, latitude: 56), Province(0, 1000, latitude: 40));
            CollectionAssert.AreEqual(new long[] { 510, 1000 }, between.population);
        }

        [Test]
        public void ATownsman_ProducesTwiceWhatACountrymanDoes()
        {
            // Half the people live in the first province's town. The other half live in the countryside,
            // and all of that is in the second province, since polar land is set to count for nothing here.
            var options = new ProvinceEconomyOptions { maxUrbanShare = 1, polarHabitability = 0 };
            ProvinceEconomyModel.Result result = Estimate(1000000, 900, options,
                Province(0, 1000, settlement: 500000, latitude: 80),
                Province(0, 1000, latitude: 10));

            CollectionAssert.AreEqual(new long[] { 500000, 500000 }, result.population);
            Assert.AreEqual(600, result.gdpMillionsUsd[0], 1e-9);
            Assert.AreEqual(300, result.gdpMillionsUsd[1], 1e-9);
        }

        [Test]
        public void ACountryWithNothing_GivesItsProvincesNothing()
        {
            ProvinceEconomyModel.Result result = Estimate(0, 0, null, Province(0, 1000, settlement: 5000), Province(0, 1000));

            CollectionAssert.AreEqual(new long[] { 0, 0 }, result.population);
            CollectionAssert.AreEqual(new double[] { 0, 0 }, result.gdpMillionsUsd);
        }

        [Test]
        public void OutputWithoutPeople_FollowsTheLand()
        {
            // Some territories have an economy on record but no population figure.
            ProvinceEconomyModel.Result result = Estimate(0, 30, null, Province(0, 2000), Province(0, 1000));

            Assert.AreEqual(20, result.gdpMillionsUsd[0], 1e-9);
            Assert.AreEqual(10, result.gdpMillionsUsd[1], 1e-9);
        }

        [Test]
        public void ShapelessProvinces_ShareEqually()
        {
            ProvinceEconomyModel.Result result = Estimate(900, 9, null, Province(0, 0), Province(0, 0), Province(0, 0));

            CollectionAssert.AreEqual(new long[] { 300, 300, 300 }, result.population);
            Assert.AreEqual(3, result.gdpMillionsUsd[1], 1e-9);
        }
    }
}
