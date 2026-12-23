using GrandStrat.Map;
using NUnit.Framework;
using UnityEngine;

namespace GrandStrat.Tests
{
    public sealed class MapFramingTests
    {
        const float Tolerance = 0.0001f;
        const float Aspect = 16f / 9f;

        static readonly Rect WholeView = new Rect(0f, 0f, 1f, 1f);

        /// <summary>Where a map point shows in the view, as fractions from the bottom left, for a camera at a centre and size.</summary>
        static Vector2 Shown(Vector2 point, Vector2 center, float size, float aspect)
        {
            return new Vector2(
                0.5f + (point.x - center.x) / (2f * size * aspect),
                0.5f + (point.y - center.y) / (2f * size));
        }

        [Test]
        public void WithNothingInTheWayAPointGoesInTheMiddleOfTheView()
        {
            Vector2 center = MapFraming.CenterFor(new Vector2(12f, -7f), 10f, Aspect, WholeView);

            Assert.AreEqual(12f, center.x, Tolerance);
            Assert.AreEqual(-7f, center.y, Tolerance);
        }

        [Test]
        public void WithTheLeftHalfCoveredAPointGoesInTheMiddleOfTheRightHalf()
        {
            var point = new Vector2(12f, -7f);
            Vector2 center = MapFraming.CenterFor(point, 10f, Aspect, new Rect(0.5f, 0f, 0.5f, 1f));

            Vector2 shown = Shown(point, center, 10f, Aspect);
            Assert.AreEqual(0.75f, shown.x, Tolerance);
            Assert.AreEqual(0.5f, shown.y, Tolerance);
            Assert.Less(center.x, point.x, "the camera sits to the left of the point, so the point shows to the right");
        }

        [Test]
        public void WithTheTopCoveredAPointGoesInTheMiddleOfWhatIsLeftBelow()
        {
            var point = new Vector2(0f, 40f);
            Vector2 center = MapFraming.CenterFor(point, 10f, Aspect, new Rect(0f, 0f, 1f, 0.6f));

            Vector2 shown = Shown(point, center, 10f, Aspect);
            Assert.AreEqual(0.5f, shown.x, Tolerance);
            Assert.AreEqual(0.3f, shown.y, Tolerance);
        }

        [Test]
        public void APointLandsInTheMiddleOfTheClearPartWhereverThatIs()
        {
            var point = new Vector2(-33f, 21f);
            for (float x = 0f; x <= 0.6f; x += 0.2f)
            {
                for (float y = 0f; y <= 0.6f; y += 0.2f)
                {
                    var clear = new Rect(x, y, 0.4f, 0.4f);
                    foreach (float aspect in new[] { 1f, Aspect, 2.4f })
                    {
                        Vector2 center = MapFraming.CenterFor(point, 7f, aspect, clear);
                        Vector2 shown = Shown(point, center, 7f, aspect);

                        Assert.AreEqual(clear.center.x, shown.x, Tolerance, $"across, clear part {clear}, aspect {aspect}");
                        Assert.AreEqual(clear.center.y, shown.y, Tolerance, $"up, clear part {clear}, aspect {aspect}");
                    }
                }
            }
        }

        [Test]
        public void WithNothingInTheWayATallAreaFillsTheHeightOfTheView()
        {
            // 10 high, shown with half as much room again: the view is 15 high, so its half-height is 7.5.
            Assert.AreEqual(7.5f, MapFraming.SizeToFit(new Rect(0f, 0f, 2f, 10f), 1.5f, Aspect, WholeView), Tolerance);
        }

        [Test]
        public void WithNothingInTheWayAWideAreaFillsTheWidthOfTheView()
        {
            // 32 wide in a view 16:9: the view is 32 wide when it is 18 high.
            Assert.AreEqual(9f, MapFraming.SizeToFit(new Rect(0f, 0f, 32f, 1f), 1f, Aspect, WholeView), Tolerance);
        }

        [Test]
        public void AWideAreaNeedsTwiceTheViewToFitInHalfItsWidth()
        {
            Assert.AreEqual(18f, MapFraming.SizeToFit(new Rect(0f, 0f, 32f, 1f), 1f, Aspect, new Rect(0.5f, 0f, 0.5f, 1f)), Tolerance);
        }

        [Test]
        public void ATallAreaNeedsMoreOfTheViewToFitUnderWhatCoversTheTop()
        {
            Assert.AreEqual(10f, MapFraming.SizeToFit(new Rect(0f, 0f, 1f, 10f), 1f, Aspect, new Rect(0f, 0f, 1f, 0.5f)), Tolerance);
        }

        [Test]
        public void AnAreaFramedInTheClearPartFitsInsideIt()
        {
            var area = new Rect(100f, 30f, 14f, 9f);
            var clear = new Rect(0.62f, 0.1f, 0.36f, 0.78f);

            float size = MapFraming.SizeToFit(area, 1f, Aspect, clear);
            Vector2 center = MapFraming.CenterFor(area.center, size, Aspect, clear);
            Vector2 bottomLeft = Shown(area.min, center, size, Aspect);
            Vector2 topRight = Shown(area.max, center, size, Aspect);

            Assert.GreaterOrEqual(bottomLeft.x, clear.xMin - Tolerance);
            Assert.GreaterOrEqual(bottomLeft.y, clear.yMin - Tolerance);
            Assert.LessOrEqual(topRight.x, clear.xMax + Tolerance);
            Assert.LessOrEqual(topRight.y, clear.yMax + Tolerance);
        }

        [Test]
        public void AClearPartTooSmallToAimForIsIgnored()
        {
            // A sliver between two panels: better to frame things in the middle of the view than to squeeze them into it.
            var sliver = new Rect(0.6f, 0f, 0.02f, 1f);

            Assert.AreEqual(WholeView, MapFraming.Usable(sliver));
            Assert.AreEqual(12f, MapFraming.CenterFor(new Vector2(12f, 0f), 10f, Aspect, sliver).x, Tolerance);
            Assert.AreEqual(9f, MapFraming.SizeToFit(new Rect(0f, 0f, 32f, 1f), 1f, Aspect, sliver), Tolerance);
        }

        [Test]
        public void AClearPartIsKeptInsideTheView()
        {
            Rect usable = MapFraming.Usable(new Rect(-0.5f, 0.25f, 1f, 2f));

            Assert.AreEqual(0f, usable.xMin, Tolerance);
            Assert.AreEqual(0.5f, usable.xMax, Tolerance);
            Assert.AreEqual(0.25f, usable.yMin, Tolerance);
            Assert.AreEqual(1f, usable.yMax, Tolerance);
        }

        [TestCase(float.NaN, 0f, 1f, 1f)]
        [TestCase(0f, 0f, float.NaN, 1f)]
        [TestCase(0f, 0f, -1f, 1f)]
        [TestCase(2f, 0f, 1f, 1f)]
        public void AClearPartThatMakesNoSenseIsIgnored(float x, float y, float width, float height)
        {
            Assert.AreEqual(WholeView, MapFraming.Usable(new Rect(x, y, width, height)));
        }
    }
}
