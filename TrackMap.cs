namespace TrackSim;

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
    private const double MinimumCurveRadius = RoadHalfWidth + 8;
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
        var bendCount = Math.Max(4, (int)Math.Round(8 * Width / 1000d));
        var xSpacing = (Finish.X - Start.X) / (bendCount + 1);
        var maxYStep = Math.Max(20, (int)Math.Round(Math.Min(Height * 0.11, xSpacing * 0.6)));
        var yMargin = Math.Max(RoadHalfWidth + 2, Height * 0.3);
        for (var i = 1; i <= bendCount; i++)
        {
            y = Math.Clamp(y + random.Next(-maxYStep, maxYStep + 1), yMargin, Height - yMargin);
            var x = Start.X + (Finish.X - Start.X) * i / (bendCount + 1);
            _centerline.Add(new TrackPoint(x, y));
        }

        _centerline.Add(Finish);

        // Сгенерированная дорога строится строго — с обрезкой петель
        // при сглаживании, чтобы полотно гарантированно не пересекалось
        var smoothedCenterline = SmoothRoad(new List<TrackPoint>(_centerline), trimOnSelfIntersection: true);
        _centerline.Clear();
        _centerline.AddRange(smoothedCenterline);
        _obstacles.Clear();

        var obstacleCount = (int)Math.Round(obstaclePercent / 40d * 6 * Width / 1000d);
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
        var points = BuildRoadPoints(drawnPoints);
        _centerline.Clear();
        _centerline.AddRange(points);
    }

    /// <summary>
    /// Строит полную осевую дороги от А до Б из нарисованных точек.
    /// Во время рисования точки принимаются свободно; здесь выполняется
    /// «причёсывание»:
    ///   1) устранение самопересечений нарисованной дороги (петли
    ///      схлопываются в точку пересечения, лишние вершины удаляются);
    ///   2) подключение Finish — если прямой отрезок до Б пересекает
    ///      дорогу, отбрасываем хвостовые точки до свободного соединения;
    ///   3) сглаживание без дополнительной обрезки.
    /// </summary>
    public IReadOnlyList<TrackPoint> BuildRoadPoints(IEnumerable<TrackPoint> drawnPoints)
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

        // 1. Устраняем самопересечения нарисованной дороги
        points = TrimCenterlineSelfIntersections(points);

        // 2. Подключаем точку Б: если прямой отрезок до Б мешает
        //    нарисованной дороге — отбрасываем последние точки
        while (points.Count > 1 && !CanAppendRoadPoint(points, Finish))
        {
            points.RemoveAt(points.Count - 1);
        }
        points.Add(Finish);

        // 3. Сглаживание. Вход уже без самопересечений, поэтому
        //    дополнительная обрезка при сглаживании не нужна.
        return SmoothRoad(points, trimOnSelfIntersection: false);
    }

    /// <summary>
    /// Предпросмотр во время рисования: все нарисованные точки
    /// принимаются без проверок пересечений, без принудительного
    /// подключения к Б и без обрезки.
    /// </summary>
    public IReadOnlyList<TrackPoint> BuildDraftPreview(IEnumerable<TrackPoint> drawnPoints)
    {
        var points = new List<TrackPoint> { Start };
        foreach (var drawnPoint in drawnPoints)
        {
            var point = ClampToMap(drawnPoint);
            if (Distance(points[^1], point) >= 6)
            {
                points.Add(point);
            }
        }

        return SmoothRoad(points, trimOnSelfIntersection: false);
    }

    /// <summary>
    /// Устраняет самопересечения ломаной: при пересечении несоседних
    /// сегментов петля схлопывается в точку пересечения, вершины между
    /// пересекающимися сегментами удаляются. Конечные точки сохраняются.
    /// Проверяются пересечения как с более поздними, так и с более
    /// ранними сегментами.
    /// </summary>
    private static List<TrackPoint> TrimCenterlineSelfIntersections(List<TrackPoint> points)
    {
        if (points.Count < 4) return points;

        var result = new List<TrackPoint>(points);
        var i = 0;
        while (i < result.Count - 1)
        {
            var cut = -1;
            for (var j = 0; j < result.Count - 1; j++)
            {
                // Пропускаем соседние сегменты (общие вершины)
                if (j == i || j == i - 1 || j == i + 1) continue;
                if (SegmentsIntersect(result[i], result[i + 1], result[j], result[j + 1]))
                {
                    cut = j;
                    break;
                }
            }

            if (cut < 0)
            {
                i++;
                continue;
            }

            // Схлопываем петлю между i и cut в точку пересечения
            var intersection = LineIntersection(result[i], result[i + 1], result[cut], result[cut + 1]);
            var lo = Math.Min(i, cut);
            var hi = Math.Max(i, cut);
            result[lo + 1] = intersection;
            result.RemoveRange(lo + 2, hi - lo - 1);
            // Перепроверяем с начала схлопнутого участка
            i = Math.Max(0, lo);
        }

        return result;
    }

    /// <summary>
    /// Сглаживает осевую: резкие изломы заменяются плавными дугами радиуса
    /// не меньше MinimumCurveRadius.
    /// trimOnSelfIntersection=true — страховка от петель, созданных
    /// сглаживанием (используется для сгенерированных дорог).
    /// trimOnSelfIntersection=false — сглаженные точки не выбрасываются
    /// (используется для нарисованных дорог: вход уже очищен
    /// TrimCenterlineSelfIntersections, а визуальные петли на границах
    /// обрабатывает GetRoadEdge).
    /// </summary>
    private List<TrackPoint> SmoothRoad(List<TrackPoint> points, bool trimOnSelfIntersection = true)
    {
        if (points.Count < 3) return new List<TrackPoint>(points);

        var resampled = Resample(points, 6);
        var smoothed = EnforceMinimumRadius(resampled, MinimumCurveRadius);

        for (var i = 1; i < smoothed.Count - 1; i++)
        {
            smoothed[i] = ClampToMap(smoothed[i]);
        }

        var result = new List<TrackPoint> { smoothed[0] };
        var truncated = false;
        for (var i = 1; i < smoothed.Count - 1; i++)
        {
            if (!trimOnSelfIntersection)
            {
                result.Add(smoothed[i]);
                continue;
            }

            if (!truncated && CanAppendRoadPoint(result, smoothed[i], checkProximity: false))
            {
                result.Add(smoothed[i]);
            }
            else
            {
                truncated = true;
            }
        }

        // Концы сохраняем: Start и последняя точка (Finish)
        result[0] = points[0];
        result.Add(points[^1]);
        return result;
    }

    /// <summary>
    /// Пересэмплирует ломаную с равномерным шагом (концы сохраняются).
    /// </summary>
    private static List<TrackPoint> Resample(List<TrackPoint> points, double step)
    {
        var result = new List<TrackPoint> { points[0] };
        var carry = 0d;
        for (var i = 1; i < points.Count; i++)
        {
            var start = points[i - 1];
            var end = points[i];
            var segmentLength = Distance(start, end);
            if (segmentLength < 1e-9) continue;

            var t = step - carry;
            while (t <= segmentLength)
            {
                var progress = t / segmentLength;
                result.Add(new TrackPoint(
                    start.X + (end.X - start.X) * progress,
                    start.Y + (end.Y - start.Y) * progress));
                t += step;
            }

            carry = segmentLength - (t - step);
        }

        var tailDistance = Distance(result[^1], points[^1]);
        if (tailDistance > step / 2)
        {
            result.Add(points[^1]);
        }
        else if (tailDistance > 1e-6)
        {
            result[^1] = points[^1];
        }

        return result;
    }

    /// <summary>
    /// Итеративно сглаживает участки, где локальный радиус кривизны меньше
    /// заданного: локальное биномиальное сглаживание «растаскивает» угол
    /// по дуге, пока кривизна не станет допустимой.
    /// </summary>
    private static List<TrackPoint> EnforceMinimumRadius(List<TrackPoint> points, double minimumRadius)
    {
        var current = points;
        for (var iteration = 0; iteration < 2000; iteration++)
        {
            var needsSmoothing = new bool[current.Count];
            var any = false;
            for (var i = 1; i < current.Count - 1; i++)
            {
                if (LocalCurveRadius(current[i - 1], current[i], current[i + 1]) >= minimumRadius) continue;
                needsSmoothing[i - 1] = true;
                needsSmoothing[i] = true;
                needsSmoothing[i + 1] = true;
                any = true;
            }

            if (!any) break;

            var next = new List<TrackPoint>(current.Count);
            for (var i = 0; i < current.Count; i++)
            {
                if (i == 0 || i == current.Count - 1 || !needsSmoothing[i])
                {
                    next.Add(current[i]);
                }
                else
                {
                    next.Add(new TrackPoint(
                        (current[i - 1].X + 2 * current[i].X + current[i + 1].X) / 4,
                        (current[i - 1].Y + 2 * current[i].Y + current[i + 1].Y) / 4));
                }
            }

            current = next;
        }

        return current;
    }

    private static double LocalCurveRadius(TrackPoint a, TrackPoint b, TrackPoint c)
    {
        var twiceArea = Math.Abs((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X));
        if (twiceArea < 1e-9) return double.MaxValue;
        return Distance(a, b) * Distance(b, c) * Distance(c, a) / (2 * twiceArea);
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
        var edge = new List<TrackPoint>(centerline.Count * 2);
        if (centerline.Count == 0) return edge;
        if (centerline.Count == 1)
        {
            edge.Add(centerline[0]);
            return edge;
        }

        for (var i = 0; i < centerline.Count; i++)
        {
            var vertex = centerline[i];
            var hasPrevious = i > 0 && Distance(centerline[i - 1], vertex) > 0.001;
            var hasNext = i < centerline.Count - 1 && Distance(vertex, centerline[i + 1]) > 0.001;
            if (!hasPrevious && !hasNext)
            {
                edge.Add(vertex);
                continue;
            }

            var incoming = hasPrevious ? Direction(centerline[i - 1], vertex) : Direction(vertex, centerline[i + 1]);
            var outgoing = hasNext ? Direction(vertex, centerline[i + 1]) : incoming;
            var n1 = new TrackPoint(-incoming.Y, incoming.X);
            var n2 = new TrackPoint(-outgoing.Y, outgoing.X);
            var cross = incoming.X * outgoing.Y - incoming.Y * outgoing.X;
            var dot = incoming.X * outgoing.X + incoming.Y * outgoing.Y;

            if (Math.Abs(cross) < 1e-6 && dot > 0)
            {
                edge.Add(Offset(vertex, n1, side * RoadHalfWidth));
            }
            else if (cross * side > 0)
            {
                var mx = n1.X + n2.X;
                var my = n1.Y + n2.Y;
                var miterLength = Math.Sqrt(mx * mx + my * my);
                if (miterLength < 1e-6)
                {
                    edge.Add(Offset(vertex, n1, side * RoadHalfWidth));
                    edge.Add(Offset(vertex, n2, side * RoadHalfWidth));
                }
                else
                {
                    var cosHalf = Math.Sqrt(Math.Max(0.05, (1 + dot) / 2));
                    var magnitude = Math.Min(RoadHalfWidth / cosHalf, RoadHalfWidth * 2);
                    edge.Add(new TrackPoint(
                        vertex.X + mx / miterLength * magnitude * side,
                        vertex.Y + my / miterLength * magnitude * side));
                }
            }
            else
            {
                var sweep = Math.Atan2(cross, dot);
                var startAngle = Math.Atan2(n1.Y, n1.X);
                var steps = Math.Max(1, (int)Math.Ceiling(Math.Abs(sweep) / (Math.PI / 8)));
                for (var k = 0; k <= steps; k++)
                {
                    var angle = startAngle + sweep * k / steps;
                    edge.Add(new TrackPoint(
                        vertex.X + Math.Cos(angle) * RoadHalfWidth * side,
                        vertex.Y + Math.Sin(angle) * RoadHalfWidth * side));
                }
            }
        }

        // Финальная обрезка возможных петель офсет-кривой
        return TrimEdgeSelfIntersections(edge);
    }

    /// <summary>
    /// Обрезает петли самопересечения офсет-кривой («рыбьи хвосты»):
    /// при пересечении несоседних сегментов петля схлопывается
    /// в точку пересечения, лишние вершины удаляются.
    /// </summary>
    private static List<TrackPoint> TrimEdgeSelfIntersections(List<TrackPoint> edge)
    {
        var i = 0;
        while (i < edge.Count - 1)
        {
            var cut = -1;
            for (var j = edge.Count - 2; j > i + 1; j--)
            {
                if (SegmentsIntersect(edge[i], edge[i + 1], edge[j], edge[j + 1]))
                {
                    cut = j;
                    break;
                }
            }

            if (cut < 0)
            {
                i++;
                continue;
            }

            edge[i + 1] = LineIntersection(edge[i], edge[i + 1], edge[cut], edge[cut + 1]);
            edge.RemoveRange(i + 2, cut - i - 1);
        }

        return edge;
    }

    private static TrackPoint LineIntersection(TrackPoint a1, TrackPoint a2, TrackPoint b1, TrackPoint b2)
    {
        var d1 = new TrackPoint(a2.X - a1.X, a2.Y - a1.Y);
        var d2 = new TrackPoint(b2.X - b1.X, b2.Y - b1.Y);
        var denominator = d1.X * d2.Y - d1.Y * d2.X;
        if (Math.Abs(denominator) < 1e-9) return b1;
        var t = ((b1.X - a1.X) * d2.Y - (b1.Y - a1.Y) * d2.X) / denominator;
        return new TrackPoint(a1.X + d1.X * t, a1.Y + d1.Y * t);
    }

    private static TrackPoint Direction(TrackPoint from, TrackPoint to)
    {
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        var length = Math.Sqrt(dx * dx + dy * dy);
        return new TrackPoint(dx / length, dy / length);
    }

    private static TrackPoint Offset(TrackPoint point, TrackPoint normal, double distance) =>
        new(point.X + normal.X * distance, point.Y + normal.Y * distance);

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
                // Точка должна быть не только безопасна (не препятствие, не за
                // границей карты), но и физически лежать на дорожном полотне:
                // параметрическая сетка на самопересекающейся дороге может
                // дать точку вне полотна
                safe[row, lane] = IsPositionSafe(position) && IsPointOnRoad(position);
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
        // Проверяем, что отрезок не выходит за полотно: на резком
        // повороте или петле сегмент между соседними точками сетки
        // может «срезать» угол и пройти вне дороги
        const int samples = 4;
        for (var k = 1; k < samples; k++)
        {
            var t = k / (double)samples;
            var mid = new TrackPoint(
                start.X + (end.X - start.X) * t,
                start.Y + (end.Y - start.Y) * t);
            if (!IsPointOnRoad(mid)) return false;
        }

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
    public TrackPoint ClampToMap(TrackPoint point)
    {
        return new TrackPoint(
        Math.Clamp(point.X, RoadHalfWidth + 2, Width - RoadHalfWidth - 2),
        Math.Clamp(point.Y, RoadHalfWidth + 2, Height - RoadHalfWidth - 2));
    }

    /// <summary>
    /// Проверяет, можно ли подключить candidate к дороге points:
    /// новый отрезок не пересекает нарисованную дорогу и не проходит
    /// вплотную к её далёким по длине пути участкам.
    /// Используется для подключения Finish в BuildRoadPoints
    /// и для страховки сгенерированных дорог в SmoothRoad.
    /// </summary>
    public static bool CanAppendRoadPoint(IReadOnlyList<TrackPoint> points, TrackPoint candidate,
        bool checkProximity = true)
    {
        if (points.Count == 0) return true;
        var last = points[^1];
        if (Distance(last, candidate) < 0.001) return false;

        var lengths = new double[points.Count];
        for (var i = 1; i < points.Count; i++)
        {
            lengths[i] = lengths[i - 1] + Distance(points[i - 1], points[i]);
        }
        var totalLength = lengths[^1];

        for (var i = 1; i < points.Count; i++)
        {
            var start = points[i - 1];
            var end = points[i];
            var isAdjacent = i == points.Count - 1;

            if (!isAdjacent && SegmentsIntersect(last, candidate, start, end))
            {
                return false;
            }

            if (checkProximity &&
                totalLength - lengths[i] > RoadWidth * Math.PI / 2 &&
                SegmentDistance(last, candidate, start, end) < RoadWidth)
            {
                return false;
            }
        }

        return true;
    }

    public static bool SegmentsIntersect(TrackPoint a1, TrackPoint a2, TrackPoint b1, TrackPoint b2)
    {
        var d1 = Cross(b1, b2, a1);
        var d2 = Cross(b1, b2, a2);
        var d3 = Cross(a1, a2, b1);
        var d4 = Cross(a1, a2, b2);

        if (((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) &&
            ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0)))
        {
            return true;
        }

        return (Math.Abs(d1) < 1e-9 && IsOnSegment(b1, b2, a1)) ||
               (Math.Abs(d2) < 1e-9 && IsOnSegment(b1, b2, a2)) ||
               (Math.Abs(d3) < 1e-9 && IsOnSegment(a1, a2, b1)) ||
               (Math.Abs(d4) < 1e-9 && IsOnSegment(a1, a2, b2));
    }

    private static double SegmentDistance(TrackPoint a1, TrackPoint a2, TrackPoint b1, TrackPoint b2)
    {
        if (SegmentsIntersect(a1, a2, b1, b2)) return 0;
        return Math.Min(
            Math.Min(DistanceToSegment(a1, b1, b2), DistanceToSegment(a2, b1, b2)),
            Math.Min(DistanceToSegment(b1, a1, a2), DistanceToSegment(b2, a1, a2)));
    }

    private static double Cross(TrackPoint origin, TrackPoint end, TrackPoint point) =>
        (end.X - origin.X) * (point.Y - origin.Y) - (end.Y - origin.Y) * (point.X - origin.X);

    private static bool IsOnSegment(TrackPoint start, TrackPoint end, TrackPoint point) =>
        point.X >= Math.Min(start.X, end.X) - 1e-9 && point.X <= Math.Max(start.X, end.X) + 1e-9 &&
        point.Y >= Math.Min(start.Y, end.Y) - 1e-9 && point.Y <= Math.Max(start.Y, end.Y) + 1e-9;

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