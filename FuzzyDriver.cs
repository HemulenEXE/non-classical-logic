using WpfApp1.Fuzzy;

namespace WpfApp1;

internal readonly record struct SensorRay(TrackPoint Start, TrackPoint End, double NormalizedDistance);

internal sealed class FuzzyDriver
{
    public const double MaxSensorRange = 175.0;
    private readonly InferenceEngine _engine;

    public FuzzyDriver()
    {
        _engine = BuildEngine();
    }

    /// <summary>
    /// Выполняет трассировку 5 лучей (Left, FrontLeft, Front, FrontRight, Right).
    /// </summary>
    public (SensorData Data, SensorRay[] Rays) ReadSensors(VehiclePhysics car, TrackMap map)
    {
        // Смещаем точку крепления датчиков ближе к переднему бамперу
        var origin = new TrackPoint(
            car.Position.X + Math.Cos(car.Heading) * (VehiclePhysics.Length * 0.35),
            car.Position.Y + Math.Sin(car.Heading) * (VehiclePhysics.Length * 0.35));

        double[] relativeAngles =
        [
            -Math.PI / 2,  // Left (-90°)
            -Math.PI / 4,  // FrontLeft (-45°)
            0.0,           // Front (0°)
            Math.PI / 4,   // FrontRight (+45°)
            Math.PI / 2    // Right (+90°)
        ];

        var rays = new SensorRay[5];
        for (var i = 0; i < 5; i++)
        {
            var angle = car.Heading + relativeAngles[i];
            var dist = CastRay(origin, angle, map);
            var end = new TrackPoint(
                origin.X + Math.Cos(angle) * dist,
                origin.Y + Math.Sin(angle) * dist);
            rays[i] = new SensorRay(origin, end, dist / MaxSensorRange);
        }

        var data = new SensorData
        {
            Left = (float)rays[0].NormalizedDistance,
            FrontLeft = (float)rays[1].NormalizedDistance,
            Front = (float)rays[2].NormalizedDistance,
            FrontRight = (float)rays[3].NormalizedDistance,
            Right = (float)rays[4].NormalizedDistance
        };

        return (data, rays);
    }

    /// <summary>
    /// Вычисляет управляющие воздействия (целевая скорость и поворот руля [-1..1]) через нечёткий вывод.
    /// </summary>
    public (double TargetSpeed, double TargetSteer) ComputeControl(SensorData sensors)
    {
        // Комбинируем боковые и диагональные датчики для оценки свободного пространства слева и справа
        var leftClearance = Math.Min(sensors.Left * 0.7 + sensors.FrontLeft * 0.3, sensors.FrontLeft * 1.15);
        var rightClearance = Math.Min(sensors.Right * 0.7 + sensors.FrontRight * 0.3, sensors.FrontRight * 1.15);
        var lateralDiff = Math.Clamp(rightClearance - leftClearance, -1.0, 1.0); // >0 свободнее справа -> руль вправо (+)

        var result = _engine.Infer(new Dictionary<string, double>
        {
            ["FrontDistance"] = sensors.Front,
            ["FrontLeft"] = sensors.FrontLeft,
            ["FrontRight"] = sensors.FrontRight,
            ["LateralDiff"] = lateralDiff
        });

        var speedNorm = result.CrispOutputs["TargetSpeed"];
        var steerNorm = result.CrispOutputs["TargetSteer"];

        return (speedNorm * VehiclePhysics.MaxSpeed, steerNorm);
    }

    private static double CastRay(TrackPoint origin, double angle, TrackMap map)
    {
        const double step = 3.0;
        var dx = Math.Cos(angle) * step;
        var dy = Math.Sin(angle) * step;
        var x = origin.X;
        var y = origin.Y;

        for (double dist = step; dist <= MaxSensorRange; dist += step)
        {
            x += dx;
            y += dy;
            var pt = new TrackPoint(x, y);
            if (!map.IsPointOnRoad(pt) || map.IsPointInObstacle(pt, padding: 4.0))
            {
                return dist;
            }
        }

        return MaxSensorRange;
    }

    private static InferenceEngine BuildEngine()
    {
        var engine = new InferenceEngine();

        // Вход 1: Передний датчик [0..1]
        var front = new LinguisticVariable("FrontDistance", 0, 1);
        front.AddSet("Close", x => MembershipFunctions.Trapezoid(x, 0, 0, 0.22, 0.42));
        front.AddSet("Medium", x => MembershipFunctions.Trapezoid(x, 0.28, 0.45, 0.65, 0.80));
        front.AddSet("Far", x => MembershipFunctions.Trapezoid(x, 0.68, 0.85, 1, 1));

        // Вход 2 и 3: Диагональные датчики [0..1]
        var frontLeft = new LinguisticVariable("FrontLeft", 0, 1);
        frontLeft.AddSet("Danger", x => MembershipFunctions.Trapezoid(x, 0, 0, 0.25, 0.48));
        frontLeft.AddSet("Safe", x => MembershipFunctions.Trapezoid(x, 0.35, 0.55, 1, 1));

        var frontRight = new LinguisticVariable("FrontRight", 0, 1);
        frontRight.AddSet("Danger", x => MembershipFunctions.Trapezoid(x, 0, 0, 0.25, 0.48));
        frontRight.AddSet("Safe", x => MembershipFunctions.Trapezoid(x, 0.35, 0.55, 1, 1));

        // Вход 4: Разница свободного места (Right - Left) [-1..1]
        var diff = new LinguisticVariable("LateralDiff", -1, 1);
        diff.AddSet("MoreLeft", x => MembershipFunctions.Trapezoid(x, -1, -1, -0.25, -0.04));
        diff.AddSet("Balanced", x => MembershipFunctions.Triangle(x, -0.15, 0, 0.15));
        diff.AddSet("MoreRight", x => MembershipFunctions.Trapezoid(x, 0.04, 0.25, 1, 1));

        // Выход 1: Целевая скорость [0..1]
        var speed = new LinguisticVariable("TargetSpeed", 0, 1);
        speed.AddSet("Slow", x => MembershipFunctions.Trapezoid(x, 0, 0, 0.28, 0.45));
        speed.AddSet("Medium", x => MembershipFunctions.Trapezoid(x, 0.35, 0.52, 0.68, 0.82));
        speed.AddSet("Fast", x => MembershipFunctions.Trapezoid(x, 0.70, 0.85, 1, 1));

        // Выход 2: Целевой поворот руля [-1..1] (-1 влево, +1 вправо)
        var steer = new LinguisticVariable("TargetSteer", -1, 1);
        steer.AddSet("HardLeft", x => MembershipFunctions.Trapezoid(x, -1, -1, -0.75, -0.45));
        steer.AddSet("SoftLeft", x => MembershipFunctions.Triangle(x, -0.60, -0.30, -0.02));
        steer.AddSet("Straight", x => MembershipFunctions.Triangle(x, -0.10, 0, 0.10));
        steer.AddSet("SoftRight", x => MembershipFunctions.Triangle(x, 0.02, 0.30, 0.60));
        steer.AddSet("HardRight", x => MembershipFunctions.Trapezoid(x, 0.45, 0.75, 1, 1));

        engine.RegisterInput(front);
        engine.RegisterInput(frontLeft);
        engine.RegisterInput(frontRight);
        engine.RegisterInput(diff);
        engine.RegisterOutput(speed);
        engine.RegisterOutput(steer);

        // Правила скорости
        engine.AddRule(new FuzzyRule("Спереди препятствие — медленно",
            i => i["FrontDistance"]["Close"], "TargetSpeed", "Slow"));
        engine.AddRule(new FuzzyRule("Средняя дистанция — средняя скорость",
            i => i["FrontDistance"]["Medium"], "TargetSpeed", "Medium"));
        engine.AddRule(new FuzzyRule("Спереди свободно — быстро",
            i => i["FrontDistance"]["Far"], "TargetSpeed", "Fast"));

        // Правила руления
        engine.AddRule(new FuzzyRule("Опасность спереди-слева — резкий поворот вправо",
            i => i["FrontLeft"]["Danger"], "TargetSteer", "HardRight"));
        engine.AddRule(new FuzzyRule("Опасность спереди-справа — резкий поворот влево",
            i => i["FrontRight"]["Danger"], "TargetSteer", "HardLeft"));
        engine.AddRule(new FuzzyRule("Справа свободнее — плавно вправо",
            i => FuzzyRule.And(i["LateralDiff"]["MoreRight"], i["FrontLeft"]["Safe"]), "TargetSteer", "SoftRight"));
        engine.AddRule(new FuzzyRule("Слева свободнее — плавно влево",
            i => FuzzyRule.And(i["LateralDiff"]["MoreLeft"], i["FrontRight"]["Safe"]), "TargetSteer", "SoftLeft"));
        engine.AddRule(new FuzzyRule("Коридор ровный — ехать прямо",
            i => FuzzyRule.And(i["LateralDiff"]["Balanced"], i["FrontDistance"]["Far"]), "TargetSteer", "Straight"));

        return engine;
    }
}
