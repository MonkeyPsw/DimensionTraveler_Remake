using DimensionTraveler.World;
using NUnit.Framework;
using UnityEngine;

namespace DimensionTraveler.Tests
{
    public class ProjectionContactFilterTests
    {
        [TestCase("overlapMin", true)]
        [TestCase("overlapMax", true)]
        [TestCase("touching", true)]
        [TestCase("gap", false)]
        [TestCase("step", false)]
        [TestCase("outerEdge", false)]
        [TestCase("coincidentOuter", false)]
        [TestCase("wall", false)]
        [TestCase("underside", false)]
        [TestCase("xCorner", false)]
        [TestCase("lowPoint", false)]
        [TestCase("outsideCommonWidth", false)]
        [TestCase("flatSupport", false)]
        [TestCase("offEdge", false)]
        [TestCase("nonFinite", false)]
        [TestCase("interiorNeighbor", false)]
        public void OnlyConfirmedInternalTopCornersAreCorrected(string condition, bool expected)
        {
            var shape = new Bounds(new Vector3(0f, -.5f, 0f), new Vector3(1f, 1f, 4f));
            var neighbor = new Bounds(new Vector3(0f, -.5f, -3f), new Vector3(1f, 1f, 4f));
            var point = new Vector3(0f, .01f, -2f);
            var normal = new Vector3(0f, .98f, -.2f).normalized;
            if (condition == "overlapMax")
            {
                neighbor.center = new Vector3(0f, -.5f, 3f);
                point.z = 2f;
                normal.z = -normal.z;
            }
            if (condition == "touching") neighbor.center = new Vector3(0f, -.5f, -4f);
            if (condition == "gap") neighbor.center = new Vector3(0f, -.5f, -4.0001f);
            if (condition == "step") neighbor.center += Vector3.up * .0001f;
            if (condition == "outerEdge") neighbor.center = new Vector3(0f, -.5f, 3f);
            if (condition == "coincidentOuter") neighbor = shape;
            if (condition == "wall") normal = Vector3.back;
            if (condition == "underside") normal = -normal;
            if (condition == "xCorner") normal.x = .1f;
            if (condition == "lowPoint") point.y = -.5f;
            if (condition == "outsideCommonWidth") neighbor.center += Vector3.right;
            if (condition == "flatSupport") normal = Vector3.up;
            if (condition == "offEdge") point.z = 0f;
            if (condition == "nonFinite") point.z = float.NaN;
            if (condition == "interiorNeighbor") neighbor = new Bounds(new Vector3(0f, -.5f, -1f), Vector3.one);
            var changed = ProjectionContactFilter.TryCorrectTopNormal(shape, neighbor, point, normal, .02001f, out var result);
            Assert.That(changed, Is.EqualTo(expected));
            Assert.That(result, Is.EqualTo(expected ? Vector3.up : normal));
        }
    }
}
