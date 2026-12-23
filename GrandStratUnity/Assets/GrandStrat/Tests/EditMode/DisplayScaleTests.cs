using GrandStrat.Map;
using NUnit.Framework;

namespace GrandStrat.Tests
{
    public sealed class DisplayScaleTests
    {
        const float Tolerance = 0.001f;

        [Test]
        public void AFullHdMonitorIsDrawnOneUnitToThePixel()
        {
            Assert.AreEqual(1f, DisplayScale.For(1920f, 1080f, 1f), Tolerance);
        }

        [Test]
        public void ALargeHighDensityViewIsDrawnAtTheDisplaysOwnRatio()
        {
            // A 16-inch laptop screen, full screen: 1728 x 1117 points at two pixels to the point.
            Assert.AreEqual(2f, DisplayScale.For(3456f, 2234f, 2f), Tolerance);
        }

        [Test]
        public void ASmallHighDensityViewShrinksOnlyAsFarAsTheMinimumCanvasNeeds()
        {
            // A Game view docked in the Editor on that laptop. Too narrow for two pixels to the unit.
            float scale = DisplayScale.For(1606f, 1067f, 2f);

            Assert.AreEqual(1606f / DisplayScale.MinCanvasWidth, scale, Tolerance);
            Assert.Greater(scale, 1f, "still larger than one unit to the pixel, which is half size on this display");
        }

        [Test]
        public void AShortViewIsLimitedByItsHeight()
        {
            Assert.AreEqual(500f / DisplayScale.MinCanvasHeight, DisplayScale.For(1600f, 500f, 1f), Tolerance);
        }

        [Test]
        public void ASmallWindowShrinksToKeepTheMinimumCanvas()
        {
            Assert.AreEqual(800f / DisplayScale.MinCanvasWidth, DisplayScale.For(800f, 450f, 1f), Tolerance);
        }

        [Test]
        public void AVeryLargeMonitorGrowsTheHudRatherThanShowingEverMore()
        {
            // 4K at one pixel to the point: 2160 units of height would leave the HUD tiny.
            Assert.AreEqual(2160f / DisplayScale.MaxCanvasHeight, DisplayScale.For(3840f, 2160f, 1f), Tolerance);
        }

        [Test]
        public void NeverGoesBelowTheSmallestScale()
        {
            Assert.AreEqual(DisplayScale.MinScale, DisplayScale.For(200f, 100f, 1f), Tolerance);
        }

        [TestCase(0f, 0f, 1f)]
        [TestCase(-5f, 1080f, 1f)]
        [TestCase(float.NaN, 1080f, 1f)]
        public void ASizeThatMakesNoSenseIsDrawnOneToOne(float width, float height, float ratio)
        {
            Assert.AreEqual(1f, DisplayScale.For(width, height, ratio), Tolerance);
        }

        [TestCase(0f)]
        [TestCase(-2f)]
        [TestCase(float.NaN)]
        public void ARatioThatMakesNoSenseCountsAsOne(float ratio)
        {
            Assert.AreEqual(1f, DisplayScale.For(1920f, 1080f, ratio), Tolerance);
        }

        [Test]
        public void TheCanvasIsNeverSmallerThanTheMinimum()
        {
            // Every size large enough that the smallest scale isn't what decides it.
            for (float width = 600f; width <= 5200f; width += 230f)
            {
                for (float height = 340f; height <= 2900f; height += 170f)
                {
                    foreach (float ratio in new[] { 1f, 1.5f, 2f, 3f })
                    {
                        float scale = DisplayScale.For(width, height, ratio);
                        string where = $"{width} x {height} at {ratio}";

                        Assert.GreaterOrEqual(width / scale, DisplayScale.MinCanvasWidth - 0.01f, where);
                        Assert.GreaterOrEqual(height / scale, DisplayScale.MinCanvasHeight - 0.01f, where);
                    }
                }
            }
        }

        [Test]
        public void TheHudIsNeverSmallerThanTheDisplaysOwnRatioWhileThereIsRoom()
        {
            // Twice the minimum canvas at two pixels to the point is exactly enough room.
            Assert.AreEqual(2f, DisplayScale.For(DisplayScale.MinCanvasWidth * 2f, DisplayScale.MinCanvasHeight * 2f, 2f), Tolerance);
        }

        // ---- Pixels to the point, from what a player reports about its display ----

        [TestCase(96f, 1f)]
        [TestCase(120f, 1.25f)]
        [TestCase(144f, 1.5f)]
        [TestCase(192f, 2f)]
        public void ADisplayThatReportsItsScalingAsDotsPerInchIsReadAgainst96(float dpi, float expected)
        {
            Assert.AreEqual(expected, DisplayScale.PixelRatioFor(dpi, false), Tolerance);
        }

        [TestCase(109f, 1f)]   // a 27-inch 1440p monitor
        [TestCase(218f, 2f)]   // a 27-inch 5K display
        [TestCase(254f, 2f)]   // a laptop's built-in display
        public void ADisplayThatReportsItsTrueDensityIsEitherOneOrTwo(float dpi, float expected)
        {
            Assert.AreEqual(expected, DisplayScale.PixelRatioFor(dpi, true), Tolerance);
        }

        [TestCase(0f, false)]
        [TestCase(0f, true)]
        [TestCase(-1f, false)]
        [TestCase(float.NaN, true)]
        public void ADisplayThatReportsNothingCountsAsOne(float dpi, bool trueDensity)
        {
            Assert.AreEqual(1f, DisplayScale.PixelRatioFor(dpi, trueDensity), Tolerance);
        }

        [Test]
        public void AnAbsurdDensityIsCapped()
        {
            Assert.AreEqual(DisplayScale.MaxPixelRatio, DisplayScale.PixelRatioFor(2000f, false), Tolerance);
        }
    }
}
