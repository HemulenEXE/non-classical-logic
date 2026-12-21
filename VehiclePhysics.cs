namespace TrackSim;

internal sealed class VehiclePhysics
{
    public const double Length = TrackMap.VehicleLength;
    public const double Width = TrackMap.VehicleWidth;
    public const double Wheelbase = 32.0; // Расстояние между передней и задней осью
    public const double MaxSpeed = 165.0; // усл. ед./сек
    public const double ReverseSpeed = -75.0;
    public const double MaxSteerAngle = 50.0 * Math.PI / 180.0; // Максимальный выворот руля (38 град)
    public const double SteerRate = 3.5; // Скорость вращения руля (рад/сек)

    public TrackPoint Position { get; private set; } // Центр автомобиля
    public double Heading { get; private set; } // Угол курса в радианах
    public double Speed { get; private set; } // Текущая линейная скорость
    public double SteerAngle { get; private set; } // Текущий угол поворота передних колёс (рад)
    public bool IsColliding { get; private set; }
    public bool IsFinished { get; private set; }

    public void Reset(TrackPoint startPosition, double heading)
    {
        Position = startPosition;
        Heading = heading;
        Speed = 0;
        SteerAngle = 0;
        IsColliding = false;
        IsFinished = false;
    }

    /// <summary>
    /// Обновляет состояние автомобиля на шаг времени dt.
    /// </summary>
    /// <param name="dt">Шаг времени в секундах.</param>
    /// <param name="targetSpeed">Целевая скорость (применяется мгновенно).</param>
    /// <param name="targetSteerNormalized">Целевой поворот руля в диапазоне [-1..1] (-1 влево, +1 вправо).</param>
    /// <param name="map">Карта трассы для проверки коллизий и финиша.</param>
    public void Update(double dt, double targetSpeed, double targetSteerNormalized, TrackMap map)
    {
        if (dt <= 0) return;

        // 1. Моментальный разгон / торможение
        Speed = Math.Clamp(targetSpeed, ReverseSpeed, MaxSpeed);

        // 2. Плавный поворот передних колёс с ограниченной скоростью
        var desiredSteer = Math.Clamp(targetSteerNormalized, -1.0, 1.0) * MaxSteerAngle;
        var steerDiff = desiredSteer - SteerAngle;
        var maxStep = SteerRate * dt;
        if (Math.Abs(steerDiff) <= maxStep)
        {
            SteerAngle = desiredSteer;
        }
        else
        {
            SteerAngle += Math.Sign(steerDiff) * maxStep;
        }

        // 3. Кинематическая велосипедная модель (расчёт от центра масс / задней оси)
        // Смещаемся к задней оси, делаем шаг, возвращаемся в центр кузова
        var halfWheelbase = Wheelbase * 0.5;
        var rearX = Position.X - Math.Cos(Heading) * halfWheelbase;
        var rearY = Position.Y - Math.Sin(Heading) * halfWheelbase;

        var angularVelocity = (Speed / Wheelbase) * Math.Tan(SteerAngle);
        Heading += angularVelocity * dt;
        rearX += Speed * Math.Cos(Heading) * dt;
        rearY += Speed * Math.Sin(Heading) * dt;

        Position = new TrackPoint(
            rearX + Math.Cos(Heading) * halfWheelbase,
            rearY + Math.Sin(Heading) * halfWheelbase);

        // 4. Проверка столкновений и достижения финиша
        CheckCollisions(map);
        IsFinished = TrackMap.Distance(Position, map.Finish) <= 24.0;
    }

    /// <summary>
    /// Возвращает 4 угла кузова в мировых координатах (FL, FR, RR, RL).
    /// </summary>
    public TrackPoint[] GetCorners()
    {
        var halfL = Length * 0.5;
        var halfW = Width * 0.5;
        var cos = Math.Cos(Heading);
        var sin = Math.Sin(Heading);

        TrackPoint Transform(double localX, double localY) => new(
            Position.X + localX * cos - localY * sin,
            Position.Y + localX * sin + localY * cos);

        return
        [
            Transform(halfL, -halfW),  // Передний левый
            Transform(halfL, halfW),   // Передний правый
            Transform(-halfL, halfW),  // Задний правый
            Transform(-halfL, -halfW)  // Задний левый
        ];
    }

    /// <summary>
    /// Возвращает центры 4 колёс и признак того, является ли колесо поворотным.
    /// </summary>
    public (TrackPoint Center, double Angle, bool IsFront)[] GetWheels()
    {
        var axleOffset = Wheelbase * 0.5;
        var trackHalfWidth = Width * 0.5 + 1.5;
        var cos = Math.Cos(Heading);
        var sin = Math.Sin(Heading);

        TrackPoint Transform(double localX, double localY) => new(
            Position.X + localX * cos - localY * sin,
            Position.Y + localX * sin + localY * cos);

        return
        [
            (Transform(axleOffset, -trackHalfWidth), Heading + SteerAngle, true),
            (Transform(axleOffset, trackHalfWidth), Heading + SteerAngle, true),
            (Transform(-axleOffset, trackHalfWidth), Heading, false),
            (Transform(-axleOffset, -trackHalfWidth), Heading, false)
        ];
    }

    private void CheckCollisions(TrackMap map)
    {
        var corners = GetCorners();
        // Проверяем выход углов кузова за пределы дороги или касание препятствий
        foreach (var corner in corners)
        {
            if (!map.IsPointOnRoad(corner) || map.IsPointInObstacle(corner))
            {
                IsColliding = true;
                return;
            }
        }

        // Дополнительная проверка центра и боковых середин кузова на случай тонких препятствий
        if (!map.IsPointOnRoad(Position) || map.IsPointInObstacle(Position, Width * 0.45))
        {
            IsColliding = true;
            return;
        }

        IsColliding = false;
    }
}