namespace WpfApp1;

internal readonly record struct TrackPoint(double X, double Y);

internal readonly record struct TrackObstacle(TrackPoint Center, double Radius);

internal sealed record TrackPath(IReadOnlyList<TrackPoint> Points, double Length);

/// <summary>
/// Представляет непрерывную модель дороги с границами, препятствиями и точками
/// начала и конца, а также выполняет генерацию трассы и поиск пути для автомобиля.
/// </summary>
internal sealed class TrackMap
{
    private const double VehicleWidth = 28;
    private const double VehicleHalfWidth = VehicleWidth / 2;
    private const double MaximumLateralOffset = (RoadWidth - VehicleWidth) / 2;
    private const double ObstacleRadius = 13;
    private readonly List<TrackPoint> _centerline = new();
    private readonly List<TrackObstacle> _obstacles = new();

    /// <summary>
    /// Создаёт карту заданного размера с прямой дорогой между точками А и Б.
    /// </summary>
    /// <param name="width">Ширина карты в условных единицах.</param>
    /// <param name="height">Высота карты в условных единицах.</param>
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
    /// Генерирует извилистую дорогу и размещает на ней препятствия указанной плотности.
    /// При необходимости убирает препятствия, мешающие проезду от А до Б.
    /// </summary>
    /// <param name="obstaclePercent">Плотность препятствий в диапазоне от 0 до 40.</param>
    /// <param name="random">Генератор случайных чисел.</param>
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

    /// <summary>
    /// Заменяет центральную линию дороги точками пользовательского маршрута.
    /// </summary>
    /// <param name="drawnPoints">Точки нарисованной пользователем линии.</param>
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

    /// <summary>
    /// Перемещает точку А и начало центральной линии дороги.
    /// </summary>
    /// <param name="point">Новая позиция точки А.</param>
    /// <returns><see langword="true"/>, если точка перемещена; иначе <see langword="false"/>.</returns>
    public bool MoveStart(TrackPoint point)
    {
        point = ClampToMap(point);
        if (Distance(point, Finish) < 30)
        {
            return false;
        }

        Start = point;
        _centerline[0] = point;
        return true;
    }

    /// <summary>
    /// Перемещает точку Б и конец центральной линии дороги.
    /// </summary>
    /// <param name="point">Новая позиция точки Б.</param>
    /// <returns><see langword="true"/>, если точка перемещена; иначе <see langword="false"/>.</returns>
    public bool MoveFinish(TrackPoint point)
    {
        point = ClampToMap(point);
        if (Distance(point, Start) < 30)
        {
            return false;
        }

        Finish = point;
        _centerline[^1] = point;
        return true;
    }

    /// <summary>
    /// Добавляет препятствие фиксированного размера, если оно помещается на дорожном полотне.
    /// </summary>
    /// <param name="center">Центр препятствия.</param>
    /// <returns><see langword="true"/>, если препятствие добавлено; иначе <see langword="false"/>.</returns>
    public bool AddObstacle(TrackPoint center)
    {
        center = ClampToMap(center);
        if (DistanceToCenterline(center) > RoadHalfWidth - ObstacleRadius)
        {
            return false;
        }

        _obstacles.Add(new TrackObstacle(center, ObstacleRadius));
        return true;
    }

    /// <summary>
    /// Удаляет ближайшее к указанной позиции препятствие, если оно находится достаточно близко.
    /// </summary>
    /// <param name="point">Позиция, относительно которой выполняется поиск.</param>
    /// <returns><see langword="true"/>, если препятствие удалено; иначе <see langword="false"/>.</returns>
    public bool RemoveNearestObstacle(TrackPoint point)
    {
        if (_obstacles.Count == 0)
        {
            return false;
        }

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

        if (nearestDistance > ObstacleRadius + 18)
        {
            return false;
        }

        _obstacles.RemoveAt(nearestIndex);
        return true;
    }

    /// <summary>
    /// Вычисляет точки одной из боковых границ дороги для заданной центральной линии.
    /// </summary>
    /// <param name="centerline">Центральная линия дороги.</param>
    /// <param name="side">Сторона смещения: отрицательное значение — одна сторона, положительное — другая.</param>
    /// <returns>Точки боковой границы дороги.</returns>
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

    /// <summary>
    /// Ищет траекторию автомобиля от точки А до точки Б с учётом ширины машины,
    /// препятствий и доступного пространства на дороге.
    /// </summary>
    /// <returns>Найденная траектория или <see langword="null"/>, если проезд невозможен.</returns>
    public TrackPath? FindPath()
    {
        if (_centerline.Count < 2)
        {
            return null;
        }

        var cumulativeLengths = GetCumulativeLengths();
        var totalLength = cumulativeLengths[^1];
        if (totalLength < 1)
        {
            return null;
        }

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
        if (!safe[0, centerLane] || !safe[rowCount - 1, centerLane])
        {
            return null;
        }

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

    /// <summary>
    /// Проверяет, помещается ли автомобиль в заданной позиции без столкновения с препятствиями.
    /// </summary>
    /// <param name="point">Проверяемая позиция центра автомобиля.</param>
    /// <returns><see langword="true"/>, если позиция безопасна.</returns>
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

    /// <summary>
    /// Проверяет, свободен ли от препятствий отрезок траектории автомобиля.
    /// </summary>
    /// <param name="start">Начало отрезка.</param>
    /// <param name="end">Конец отрезка.</param>
    /// <returns><see langword="true"/>, если отрезок не пересекает препятствия.</returns>
    private bool IsSegmentClear(TrackPoint start, TrackPoint end)
    {
        return _obstacles.All(obstacle =>
            DistanceToSegment(obstacle.Center, start, end) > obstacle.Radius + VehicleHalfWidth);
    }

    /// <summary>
    /// Возвращает точку на дороге с заданным продольным расстоянием и боковым смещением.
    /// </summary>
    /// <param name="distance">Расстояние от начала центральной линии.</param>
    /// <param name="lateralOffset">Смещение относительно центральной линии.</param>
    /// <param name="cumulativeLengths">Заранее вычисленные длины сегментов или <see langword="null"/>.</param>
    /// <returns>Координаты точки на дорожном полотне.</returns>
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
        if (length < 0.001)
        {
            return center;
        }

        return new TrackPoint(
            center.X - dy / length * lateralOffset,
            center.Y + dx / length * lateralOffset);
    }

    /// <summary>
    /// Находит точку центральной линии на заданном расстоянии от её начала.
    /// </summary>
    /// <param name="distance">Расстояние вдоль центральной линии.</param>
    /// <param name="cumulativeLengths">Накопленные длины сегментов линии.</param>
    /// <returns>Координаты найденной точки.</returns>
    private TrackPoint PointAtDistance(double distance, double[] cumulativeLengths)
    {
        for (var i = 1; i < cumulativeLengths.Length; i++)
        {
            if (cumulativeLengths[i] < distance)
            {
                continue;
            }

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

    /// <summary>
    /// Вычисляет накопленную длину центральной линии в каждой её точке.
    /// </summary>
    /// <returns>Массив накопленных расстояний от начала линии.</returns>
    private double[] GetCumulativeLengths()
    {
        var lengths = new double[_centerline.Count];
        for (var i = 1; i < _centerline.Count; i++)
        {
            lengths[i] = lengths[i - 1] + Distance(_centerline[i - 1], _centerline[i]);
        }

        return lengths;
    }

    /// <summary>
    /// Возвращает общую длину центральной линии дороги.
    /// </summary>
    /// <returns>Длина дороги в условных единицах.</returns>
    private double GetTotalLength() => GetCumulativeLengths()[^1];

    /// <summary>
    /// Находит минимальное расстояние от точки до центральной линии дороги.
    /// </summary>
    /// <param name="point">Проверяемая точка.</param>
    /// <returns>Расстояние до ближайшего сегмента центральной линии.</returns>
    private double DistanceToCenterline(TrackPoint point)
    {
        var nearestDistance = double.MaxValue;
        for (var i = 1; i < _centerline.Count; i++)
        {
            nearestDistance = Math.Min(nearestDistance,
                DistanceToSegment(point, _centerline[i - 1], _centerline[i]));
        }

        return nearestDistance;
    }

    /// <summary>
    /// Ограничивает координаты точки областью, в которой помещается дорожное полотно.
    /// </summary>
    /// <param name="point">Исходная точка.</param>
    /// <returns>Точка с координатами, ограниченными размерами карты.</returns>
    private TrackPoint ClampToMap(TrackPoint point)
    {
        return new TrackPoint(
            Math.Clamp(point.X, RoadHalfWidth + 2, Width - RoadHalfWidth - 2),
            Math.Clamp(point.Y, RoadHalfWidth + 2, Height - RoadHalfWidth - 2));
    }

    /// <summary>
    /// Вычисляет евклидово расстояние между двумя точками.
    /// </summary>
    /// <param name="first">Первая точка.</param>
    /// <param name="second">Вторая точка.</param>
    /// <returns>Расстояние между точками.</returns>
    private static double Distance(TrackPoint first, TrackPoint second)
    {
        var dx = first.X - second.X;
        var dy = first.Y - second.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>
    /// Вычисляет минимальное расстояние от точки до отрезка.
    /// </summary>
    /// <param name="point">Точка, расстояние от которой вычисляется.</param>
    /// <param name="start">Начало отрезка.</param>
    /// <param name="end">Конец отрезка.</param>
    /// <returns>Минимальное расстояние от точки до отрезка.</returns>
    private static double DistanceToSegment(TrackPoint point, TrackPoint start, TrackPoint end)
    {
        var dx = end.X - start.X;
        var dy = end.Y - start.Y;
        var lengthSquared = dx * dx + dy * dy;
        if (lengthSquared < 0.001)
        {
            return Distance(point, start);
        }

        var progress = Math.Clamp(
            ((point.X - start.X) * dx + (point.Y - start.Y) * dy) / lengthSquared, 0, 1);
        return Distance(point, new TrackPoint(start.X + progress * dx, start.Y + progress * dy));
    }
}
