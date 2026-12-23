using GrandStrat.EditorTools;
using GrandStrat.Map;
using NUnit.Framework;

namespace GrandStrat.Tests
{
    public sealed class GameViewDensityTests
    {
        const float Tolerance = 0.001f;

        [Test]
        public void AnOrdinaryScreenDrawsOnePixelToThePoint()
        {
            Assert.AreEqual(1f, GameViewDensity.RatioFor(1f, false, false), Tolerance);
        }

        [Test]
        public void AHighDensityScreenDrawsAtItsOwnDensity()
        {
            Assert.AreEqual(2f, GameViewDensity.RatioFor(2f, false, false), Tolerance);
        }

        [Test]
        public void AFractionalDensityIsKept()
        {
            // Windows at 150 percent.
            Assert.AreEqual(1.5f, GameViewDensity.RatioFor(1.5f, false, false), Tolerance);
        }

        [Test]
        public void LowResolutionDrawsOnePixelToThePoint()
        {
            // Low Resolution Aspect Ratios, which a Mac's Game view starts with: half the pixels, each drawn twice the size.
            Assert.AreEqual(1f, GameViewDensity.RatioFor(2f, false, true), Tolerance);
        }

        [Test]
        public void AFixedResolutionStandsInForAnOrdinaryMonitor()
        {
            // "Full HD (1920x1080)" shows what a monitor of that size shows, however dense the Editor's own screen is.
            Assert.AreEqual(1f, GameViewDensity.RatioFor(2f, true, false), Tolerance);
            Assert.AreEqual(1f, GameViewDensity.RatioFor(2f, true, true), Tolerance);
        }

        [TestCase(0f)]
        [TestCase(-2f)]
        [TestCase(float.NaN)]
        public void ADensityThatMakesNoSenseIsTreatedAsOrdinary(float pixelsPerPoint)
        {
            Assert.AreEqual(1f, GameViewDensity.RatioFor(pixelsPerPoint, false, false), Tolerance);
        }

        [Test]
        public void AnAbsurdDensityIsCapped()
        {
            Assert.AreEqual(DisplayScale.MaxPixelRatio, GameViewDensity.RatioFor(50f, false, false), Tolerance);
        }

        [Test]
        public void TheGameViewsSettingsAreWhereThisVersionOfTheEditorKeepsThem()
        {
            // They are read from parts of the Editor that are not public, and so may move in a new version.
            Assert.IsTrue(GameViewDensity.CanRead, "the Game view's resolution settings were not found: GameViewDensity needs updating for this version of Unity");
        }

        [Test]
        public void TheGameAssumesAnOrdinaryScreenUntilToldOtherwise()
        {
            float before = DisplayScale.EditorPixelRatio;
            try
            {
                DisplayScale.EditorPixelRatio = 0f;
                Assert.AreEqual(1f, DisplayScale.PixelRatio, Tolerance);

                DisplayScale.EditorPixelRatio = 2f;
                Assert.AreEqual(2f, DisplayScale.PixelRatio, Tolerance);
            }
            finally
            {
                DisplayScale.EditorPixelRatio = before;
            }
        }
    }
}
