using NUnit.Framework;

namespace WpfApp1.Tests;

public class TrackMapTests
{
    private static double PolylineLength(IReadOnlyList<TrackPoint> points)
    {
        var length = 0d;
        for (var i = 1; i < points.Count; i++)
        {
            length += TrackMap.Distance(points[i - 1], points[i]);
        }
        return length;
    }

    /// <summary>
    /// Ломаная не должна пересекать саму себя (несоседние сегменты).
    /// </summary>
    private static void AssertPolylineIsSimple(IReadOnlyList<TrackPoint> points)
    {
        for (var i = 1; i < points.Count; i++)
        {
            for (var j = i + 2; j < points.Count; j++)
            {
                Assert.That(
                    TrackMap.SegmentsIntersect(points[i - 1], points[i], points[j - 1], points[j]),
                    Is.False,
                    $"Сегменты {i - 1}-{i} и {j - 1}-{j} пересекаются.");
            }
        }
    }

    private static void AssertPointsInsideMap(TrackMap map, IEnumerable<TrackPoint> points, double tolerance = 0.5)
    {
        foreach (var point in points)
        {
            Assert.That(point.X, Is.InRange(-tolerance, map.Width + tolerance));
            Assert.That(point.Y, Is.InRange(-tolerance, map.Height + tolerance));
        }
    }

    #region Размер трассы

    [Test]
    public void Generate_LargerMap_ProducesLongerTrack()
    {
        var small = new TrackMap(1000, 600);
        small.Generate(0, new Random(42));

        var large = new TrackMap(3000, 1800);
        large.Generate(0, new Random(42));

        var smallLength = PolylineLength(small.Centerline);
        var largeLength = PolylineLength(large.Centerline);

        Assert.That(largeLength, Is.GreaterThan(smallLength * 2),
            "Трасса на утроенной карте должна быть существенно длиннее.");
        Assert.That(large.Centerline.Count, Is.GreaterThan(small.Centerline.Count),
            "На большой карте должно быть больше изгибов.");
    }

    [Test]
    public void Generate_LargerMap_ScalesObstacleCount()
    {
        var small = new TrackMap(1000, 600);
        small.Generate(40, new Random(7));

        var large = new TrackMap(3000, 1800);
        large.Generate(40, new Random(7));

        Assert.That(large.Obstacles.Count, Is.GreaterThan(small.Obstacles.Count));
    }

    [TestCase(1000, 600)]
    [TestCase(3000, 1800)]
    public void Generate_AnySize_RoadEdgesStayInsideMap(double width, double height)
    {
        var map = new TrackMap(width, height);
        map.Generate(12, new Random(123));

        AssertPointsInsideMap(map, TrackMap.GetRoadEdge(map.Centerline, -1));
        AssertPointsInsideMap(map, TrackMap.GetRoadEdge(map.Centerline, 1));
    }

    [TestCase(1000, 600)]
    [TestCase(3000, 1800)]
    public void Generate_AnySize_RoadEdgesDoNotSelfIntersect(double width, double height)
    {
        var map = new TrackMap(width, height);
        map.Generate(12, new Random(123));

        AssertPolylineIsSimple(TrackMap.GetRoadEdge(map.Centerline, -1));
        AssertPolylineIsSimple(TrackMap.GetRoadEdge(map.Centerline, 1));
    }

    #endregion

    #region Ручная отрисовка: пересечения границ

    [Test]
    public void CanAppendRoadPoint_RejectsSelfIntersection()
    {
        // П-образная дорога; кандидат пересекает первый сегмент
        var points = new List<TrackPoint>
        {
            new(100, 100), new(300, 100), new(300, 300)
        };

        Assert.That(TrackMap.CanAppendRoadPoint(points, new TrackPoint(200, 50)), Is.False);
    }

    [Test]
    public void CanAppendRoadPoint_RejectsLoopBackOntoEarlierRoad()
    {
        // Длинная прямая, затем возврат петлёй вплотную к ней:
        // коридоры дороги перекрылись бы и границы пересеклись
        var points = new List<TrackPoint>();
        for (var x = 100; x <= 700; x += 50)
        {
            points.Add(new TrackPoint(x, 300));
        }
        points.Add(new TrackPoint(760, 360));
        points.Add(new TrackPoint(760, 440));

        Assert.That(TrackMap.CanAppendRoadPoint(points, new TrackPoint(600, 420)), Is.False,
            "Возврат ближе ширины дороги к дальнему участку должен запрещаться.");
    }

    [Test]
    public void CanAppendRoadPoint_AllowsNormalContinuation()
    {
        var points = new List<TrackPoint>();
        for (var x = 100; x <= 500; x += 50)
        {
            points.Add(new TrackPoint(x, 300));
        }

        Assert.That(TrackMap.CanAppendRoadPoint(points, new TrackPoint(560, 330)), Is.True);
        Assert.That(TrackMap.CanAppendRoadPoint(points, new TrackPoint(560, 270)), Is.True);
    }

    [Test]
    public void SetRoad_ClampsDrawnPoints_RoadStaysInsideMap()
    {
        var map = new TrackMap(1000, 600);
        var drawn = new List<TrackPoint>();
        for (var x = 80; x <= 900; x += 20)
        {
            // Точки выходят за пределы карты — дорога обязана остаться внутри
            drawn.Add(new TrackPoint(x, x % 40 == 0 ? -50 : 650));
        }

        map.SetRoad(drawn);

        AssertPointsInsideMap(map, map.Centerline);
        AssertPointsInsideMap(map, TrackMap.GetRoadEdge(map.Centerline, -1));
        AssertPointsInsideMap(map, TrackMap.GetRoadEdge(map.Centerline, 1));
    }

    [Test]
    public void SetRoad_KeepsStartAndFinish()
    {
        var map = new TrackMap(1000, 600);
        map.SetRoad(new[] { new TrackPoint(300, 200), new TrackPoint(600, 400) });

        Assert.That(map.Centerline[0], Is.EqualTo(map.Start));
        Assert.That(map.Centerline[^1], Is.EqualTo(map.Finish));
    }

    private static List<TrackPoint> DrawStaircase()
    {
        var drawn = new List<TrackPoint>();
        for (var x = 80; x <= 300; x += 10) drawn.Add(new TrackPoint(x, 300));
        for (var y = 290; y >= 150; y -= 10) drawn.Add(new TrackPoint(300, y));
        for (var x = 310; x <= 600; x += 10) drawn.Add(new TrackPoint(x, 150));
        for (var y = 160; y <= 300; y += 10) drawn.Add(new TrackPoint(600, y));
        for (var x = 610; x <= 850; x += 10) drawn.Add(new TrackPoint(x, 300));
        return drawn;
    }

    [Test]
    public void SetRoad_StaircaseDrawing_HasNoSelfIntersections()
    {
        var map = new TrackMap(1000, 600);
        map.SetRoad(DrawStaircase());

        AssertPolylineIsSimple(map.Centerline);
        AssertPolylineIsSimple(TrackMap.GetRoadEdge(map.Centerline, -1));
        AssertPolylineIsSimple(TrackMap.GetRoadEdge(map.Centerline, 1));
    }

    [Test]
    public void SetRoad_StaircaseDrawing_SmoothsSharpCorners()
    {
        var map = new TrackMap(1000, 600);
        map.SetRoad(DrawStaircase());

        var centerline = map.Centerline;
        for (var i = 1; i < centerline.Count - 1; i++)
        {
            var d1 = new TrackPoint(centerline[i].X - centerline[i - 1].X, centerline[i].Y - centerline[i - 1].Y);
            var d2 = new TrackPoint(centerline[i + 1].X - centerline[i].X, centerline[i + 1].Y - centerline[i].Y);
            var len1 = Math.Sqrt(d1.X * d1.X + d1.Y * d1.Y);
            var len2 = Math.Sqrt(d2.X * d2.X + d2.Y * d2.Y);
            if (len1 < 1e-6 || len2 < 1e-6) continue;

            var cos = Math.Clamp((d1.X * d2.X + d1.Y * d2.Y) / (len1 * len2), -1, 1);
            var bendDegrees = Math.Acos(cos) * 180.0 / Math.PI;
            Assert.That(bendDegrees, Is.LessThan(45),
                $"Излом в точке {i} слишком резкий: {bendDegrees:0.0}°.");
        }
    }

    [Test]
    public void GetRoadEdge_SharpHairpin_EdgesDoNotSelfIntersect()
    {
        // Резкая «шпилька»: старый алгоритм средней нормали давал
        // пересекающиеся границы на обеих сторонах
        var centerline = new List<TrackPoint>
        {
            new(100, 300), new(500, 300), new(110, 290), new(510, 290)
        };

        AssertPolylineIsSimple(TrackMap.GetRoadEdge(centerline, -1));
        AssertPolylineIsSimple(TrackMap.GetRoadEdge(centerline, 1));
    }

    [Test]
    public void GetRoadEdge_RightAngleCorner_EdgesDoNotSelfIntersect()
    {
        var centerline = new List<TrackPoint>
        {
            new(100, 400), new(400, 400), new(400, 100), new(700, 100)
        };

        AssertPolylineIsSimple(TrackMap.GetRoadEdge(centerline, -1));
        AssertPolylineIsSimple(TrackMap.GetRoadEdge(centerline, 1));
    }

    #endregion
}