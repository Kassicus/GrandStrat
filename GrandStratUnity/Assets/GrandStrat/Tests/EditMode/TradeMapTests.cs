using System.Collections.Generic;
using GrandStrat.Map;
using NUnit.Framework;
using UnityEngine;

namespace GrandStrat.Tests
{
    /// <summary>The curved lines trade routes are drawn as.</summary>
    public class RouteArcTests
    {
        readonly List<Vector2> points = new List<Vector2>();

        static void AssertPoint(float x, float y, Vector2 point)
        {
            Assert.AreEqual(x, point.x, 1e-3f);
            Assert.AreEqual(y, point.y, 1e-3f);
        }

        [Test]
        public void AnArc_RunsFromOneEndToTheOther()
        {
            RouteArc.Build(new Vector2(0, 0), new Vector2(40, 0), 16, 0.2f, points);

            Assert.AreEqual(17, points.Count);
            AssertPoint(0, 0, points[0]);
            AssertPoint(40, 0, points[16]);
        }

        [Test]
        public void AnArc_BowsNorthwards_ByAShareOfItsLength()
        {
            // A fifth of forty.
            RouteArc.Build(new Vector2(0, 0), new Vector2(40, 0), 16, 0.2f, points);
            AssertPoint(20, 8, points[8]);

            // The same whichever way it runs.
            RouteArc.Build(new Vector2(40, 0), new Vector2(0, 0), 16, 0.2f, points);
            AssertPoint(20, 8, points[8]);
        }

        [Test]
        public void AnArcDueNorth_BowsEastwards()
        {
            RouteArc.Build(new Vector2(0, 0), new Vector2(0, 40), 16, 0.2f, points);
            AssertPoint(8, 20, points[8]);
        }

        [Test]
        public void AnArcAcrossTheEdgeOfTheMap_GoesTheShortWay()
        {
            RouteArc.Build(new Vector2(170, 10), new Vector2(-170, 10), 8, 0.2f, points);

            AssertPoint(170, 10, points[0]);
            AssertPoint(190, 10, points[8]);
            foreach (Vector2 point in points) Assert.That(point.x, Is.InRange(170f, 190f));
        }

        [Test]
        public void AnArcFromAPointToItself_IsNothing()
        {
            RouteArc.Build(new Vector2(5, 5), new Vector2(5, 5), 8, 0.2f, points);

            Assert.AreEqual(0, points.Count);
        }

        [Test]
        public void BuildingAnArc_ReplacesWhatWasInTheList()
        {
            points.Add(new Vector2(99, 99));

            RouteArc.Build(new Vector2(0, 0), new Vector2(10, 0), 2, 0f, points);

            Assert.AreEqual(3, points.Count);
            AssertPoint(5, 0, points[1]);
        }
    }
}
