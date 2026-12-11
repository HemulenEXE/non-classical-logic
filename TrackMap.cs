namespace WpfApp1;

internal readonly record struct TrackPoint(double X, double Y);

internal readonly record struct TrackObstacle(TrackPoint Center, double Radius);

internal sealed record TrackPath(IReadOnlyList<TrackPoint> Points, double Length);

internal sealed class TrackMap
{
    public const double VehicleWidth = 28;
    public const double VehicleLength = 46;
    public const double VehicleHalfWidth = VehicleWidth / 2;
    private const double MaximumLateralOffset = (RoadWidth - VehicleWidth) / 2;
    private const double ObstacleRadius = 13;
    private readonly List<TrackPoint> _centerline = new();
    private readonly List<TrackObstacle> _obstacles = new();

    public TrackMap(double width, double height)
    {
        Width = width;
        Height = height;
        Start = new TrackPoint(RoadHalfWidth + 4, height / 2);
        Finish = new TrackPoint(width - RoadHalfWidth - 4, height / 2);
        _centerline.Add(Start);
        _centerline.Add(Finish);
    }

    public const double RoadWidth = 136;
    public const double RoadHalfWidth = RoadWidth / 2;
    public double Width { get; }
    public double Height { get; }
    public TrackPoint Start { get; private set; }
    public TrackPoint Finish { get; private set; }
    public IReadOnlyList<TrackPoint> Centerline => _centerline;
    public IReadOnlyList<TrackObstacle> Obstacles => _obstacles;

    /// <summary>
    /// Начальный угол направления дороги в точке А (в радианах).
    /// </summary>
    public double GetStartHeading()
    {
        if (_centerline.Count < 2) return 0;
        return Math.Atan2(_centerline[1].Y - _centerline[0].Y, _centerline[1].X - _centerline[0].X);
    }

    /// <summary>
    /// Проверяет, находится ли точка в пределах дорожного полотна.
    /// </summary>
    public bool IsPointOnRoad(TrackPoint point) => DistanceToCenterline(point) <= RoadHalfWidth;

    /// <summary>
    /// Проверяет, пересекает ли точка какое-либо препятствие.
    /// </summary>
    public bool IsPointInObstacle(TrackPoint point, double padding = 0) =>
        _obstacles.Any(o => Distance(point, o.Center) <= o.Radius + padding);

    public void Generate(int obstaclePercent, Random random)
    {
        Start = new TrackPoint(RoadHalfWidth + 4, Height / 2);
        Finish = new TrackPoint(Width - RoadHalfWidth - 4, Height / 2);
        _centerline.Clear();
        _centerline.Add(Start);

        var y = Height / 2;
        const int bendCount = 8;
        for (var i = 1; i <= bendCount; i++)
        {
            y = Math.Clamp(y + random.Next(-65, 66), 180, (int)Height - 180);
            var x = Start.X + (Finish.X - Start.X) * i / (bendCount + 1);
            _centerline.Add(new TrackPoint(x, y));
        }

        _centerline.Add(Finish);
        _obstacles.Clear();

        var obstacleCount = (int)Math.Round(obstaclePercent / 40d * 6);
        var totalLength = GetTotalLength();
        var side = random.Next(2) == 0 ? -1 : 1;
        for (var i = 0; i < obstacleCount; i++)
        {
            var distance = totalLength * (i + 1) / (obstacleCount + 1);
            var center = GetRoadPosition(distance, side * (RoadHalfWidth - ObstacleRadius - 7));
            _obstacles.Add(new TrackObstacle(center, ObstacleRadius));
            side = -side;
        }

        while (_obstacles.Count > 0 && FindPath() is null)
        {
            _obstacles.RemoveAt(_obstacles.Count - 1);
        }
    }

    public void SetRoad(IEnumerable<TrackPoint> drawnPoints)
    {
        var points = new List<TrackPoint> { Start };
        foreach (var drawnPoint in drawnPoints)
        {
            var point = ClampToMap(drawnPoint);
            if (Distance(points[^1], point) >= 6 && Distance(point, Finish) >= 6)
            {
                points.Add(point);
            }
        }

        points.Add(Finish);
        _centerline.Clear();
        _centerline.AddRange(points);
    }

    public bool MoveStart(TrackPoint point)
    {
        point = ClampToMap(point);
        if (Distance(point, Finish) < 30) return false;
        Start = point;
        _centerline[0] = point;
        return true;
    }

    public bool MoveFinish(TrackPoint point)
    {
        point = ClampToMap(point);
        if (Distance(point, Start) < 30) return false;
        Finish = point;
        _centerline[^1] = point;
        return true;
    }

    public bool AddObstacle(TrackPoint center)
    {
        center = ClampToMap(center);
        if (DistanceToCenterline(center) > RoadHalfWidth - ObstacleRadius) return false;
        _obstacles.Add(new TrackObstacle(center, ObstacleRadius));
        return true;
    }

    public bool RemoveNearestObstacle(TrackPoint point)
    {
        if (_obstacles.Count == 0) return false;

        var nearestIndex = 0;
        var nearestDistance = double.MaxValue;
        for (var i = 0; i < _obstacles.Count; i++)
        {
            var distance = Distance(point, _obstacles[i].Center);
            if (distance < nearestDistance)
            {
                nearestDistance = distance;
                nearestIndex = i;
            }
        }

        if (nearestDistance > ObstacleRadius + 18) return false;
        _obstacles.RemoveAt(nearestIndex);
        return true;
    }

    public static IReadOnlyList<TrackPoint> GetRoadEdge(IReadOnlyList<TrackPoint> centerline, int side)
    {
        var edge = new List<TrackPoint>(centerline.Count);
        for (var i = 0; i < centerline.Count; i++)
        {
            var previous = centerline[Math.Max(0, i - 1)];
            var next = centerline[Math.Min(centerline.Count - 1, i + 1)];
            var dx = next.X - previous.X;
            var dy = next.Y - previous.Y;
            var length = Math.Sqrt(dx * dx + dy * dy);
            if (length < 0.001)
            {
                edge.Add(centerline[i]);
                continue;
            }

            var offset = RoadHalfWidth * side;
            edge.Add(new TrackPoint(
                centerline[i].X - dy / length * offset,
                centerline[i].Y + dx / length * offset));
        }

        return edge;
    }

    public TrackPath? FindPath()
    {
        if (_centerline.Count < 2) return null;

        var cumulativeLengths = GetCumulativeLengths();
        var totalLength = cumulativeLengths[^1];
        if (totalLength < 1) return null;

        const double longitudinalStep = 10;
        const int laneCount = 13;
        var rowCount = Math.Max(2, (int)Math.Ceiling(totalLength / longitudinalStep) + 1);
        var positions = new TrackPoint[rowCount, laneCount];
        var safe = new bool[rowCount, laneCount];
        var lateralStep = MaximumLateralOffset * 2 / (laneCount - 1);

        for (var row = 0; row < rowCount; row++)
        {
            var distance = totalLength * row / (rowCount - 1);
            for (var lane = 0; lane < laneCount; lane++)
            {
                var lateralOffset = -MaximumLateralOffset + lane * lateralStep;
                var position = GetRoadPosition(distance, lateralOffset, cumulativeLengths);
                positions[row, lane] = position;
                safe[row, lane] = IsPositionSafe(position);
            }
        }

        var centerLane = laneCount / 2;
        if (!safe[0, centerLane] || !safe[rowCount - 1, centerLane]) return null;

        var visited = new bool[rowCount, laneCount];
        var parentRow = new int[rowCount, laneCount];
        var parentLane = new int[rowCount, laneCount];
        var queue = new Queue<(int Row, int Lane)>();
        visited[0, centerLane] = true;
        parentRow[0, centerLane] = -1;
        queue.Enqueue((0, centerLane));

        var neighbors = new (int Row, int Lane)[]
        {
            (0, -1), (0, 1),
            (1, -1), (1, 0), (1, 1)
        };

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (current.Row == rowCount - 1 && current.Lane == centerLane)
            {
                var path = new List<TrackPoint>();
                var row = current.Row;
                var lane = current.Lane;
                while (row >= 0)
                {
                    path.Add(positions[row, lane]);
                    var previousRow = parentRow[row, lane];
                    var previousLane = parentLane[row, lane];
                    row = previousRow;
                    lane = previousLane;
                }

                path.Reverse();
                var pathLength = 0d;
                for (var i = 1; i < path.Count; i++)
                {
                    pathLength += Distance(path[i - 1], path[i]);
                }

                return new TrackPath(path, pathLength);
            }

            foreach (var neighbor in neighbors)
            {
                var nextRow = current.Row + neighbor.Row;
                var nextLane = current.Lane + neighbor.Lane;
                if (nextRow >= rowCount || nextLane < 0 || nextLane >= laneCount ||
                    visited[nextRow, nextLane] || !safe[nextRow, nextLane] ||
                    !IsSegmentClear(positions[current.Row, current.Lane], positions[nextRow, nextLane]))
                {
                    continue;
                }

                visited[nextRow, nextLane] = true;
                parentRow[nextRow, nextLane] = current.Row;
                parentLane[nextRow, nextLane] = current.Lane;
                queue.Enqueue((nextRow, nextLane));
            }
        }

        return null;
    }

    private bool IsPositionSafe(TrackPoint point)
    {
        if (point.X < VehicleHalfWidth || point.X > Width - VehicleHalfWidth ||
            point.Y < VehicleHalfWidth || point.Y > Height - VehicleHalfWidth)
        {
            return false;
        }

        return _obstacles.All(obstacle =>
            Distance(point, obstacle.Center) > obstacle.Radius + VehicleHalfWidth);
    }

    private bool IsSegmentClear(TrackPoint start, TrackPoint end)
    {
        return _obstacles.All(obstacle =>
        DistanceToSegment(obstacle.Center, start, end) > obstacle.Radius + VehicleHalfWidth);
    }
    private TrackPoint GetRoadPosition(double distance, double lateralOffset, double[]? cumulativeLengths = null)
    {
        cumulativeLengths ??= GetCumulativeLengths();
        var clampedDistance = Math.Clamp(distance, 0, cumulativeLengths[^1]);
        var center = PointAtDistance(clampedDistance, cumulativeLengths);
        var before = PointAtDistance(Math.Max(0, clampedDistance - 4), cumulativeLengths);
        var after = PointAtDistance(Math.Min(cumulativeLengths[^1], clampedDistance + 4), cumulativeLengths);
        var dx = after.X - before.X;
        var dy = after.Y - before.Y;
        var length = Math.Sqrt(dx * dx + dy * dy);
        if (length < 0.001) return center;
        return new TrackPoint(
        center.X - dy / length * lateralOffset,
        center.Y + dx / length * lateralOffset);
    }
    private TrackPoint PointAtDistance(double distance, double[] cumulativeLengths)
    {
        for (var i = 1; i < cumulativeLengths.Length; i++)
        {
            if (cumulativeLengths[i] < distance) continue;
            var segmentLength = cumulativeLengths[i] - cumulativeLengths[i - 1];
            var progress = segmentLength < 0.001 ? 0 : (distance - cumulativeLengths[i - 1]) / segmentLength;
            var start = _centerline[i - 1];
            var end = _centerline[i];
            return new TrackPoint(
            start.X + (end.X - start.X) * progress,
            start.Y + (end.Y - start.Y) * progress);
        }
        return _centerline[^1];
    }
    private double[] GetCumulativeLengths()
    {
        var lengths = new double[_centerline.Count];
        for (var i = 1; i < _centerline.Count; i++)
        {
            lengths[i] = lengths[i - 1] + Distance(_centerline[i - 1], _centerline[i]);
        }
        return lengths;
    }
    private double GetTotalLength() => GetCumulativeLengths()[^1];
    public double DistanceToCenterline(TrackPoint point)
    {
        var nearestDistance = double.MaxValue;
        for (var i = 1; i < _centerline.Count; i++)
        {
            nearestDistance = Math.Min(nearestDistance,
            DistanceToSegment(point, _centerline[i - 1], _centerline[i]));
        }
        return nearestDistance;
    }
    private TrackPoint ClampToMap(TrackPoint point)
    {
        return new TrackPoint(
        Math.Clamp(point.X, RoadHalfWidth + 2, Width - RoadHalfWidth - 2),
        Math.Clamp(point.Y, RoadHalfWidth + 2, Height - RoadHalfWidth - 2));
    }
    public static double Distance(TrackPoint first, TrackPoint second)
    {
        var dx = first.X - second.X;
        var dy = first.Y - second.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
    private static double DistanceToSegment(TrackPoint point, TrackPoint start, TrackPoint end)
    {
        var dx = end.X - start.X;
        var dy = end.Y - start.Y;
        var lengthSquared = dx * dx + dy * dy;
        if (lengthSquared < 0.001) return Distance(point, start);
        var progress = Math.Clamp(
        ((point.X - start.X) * dx + (point.Y - start.Y) * dy) / lengthSquared, 0, 1);
        return Distance(point, new TrackPoint(start.X + progress * dx, start.Y + progress * dy));
    }
}