using TrackSim.Fuzzy;
using System.Diagnostics;
namespace TrackSim;

internal readonly record struct SensorRay(TrackPoint Start, TrackPoint End, double NormalizedDistance);

internal sealed class FuzzyDriver
{
    public const double MaxSensorRange = 175.0;
    private readonly InferenceEngine _engine;
    private readonly RotationController _rotationController; //Контроллер поворотов
    private double _lastSteer = 0.0;
    public FuzzyDriver()
    {
        _engine = BuildEngine();
        _rotationController = new RotationController();
    }

    /// <summary>
    /// Выполняет трассировку 5 лучей (Left, FrontLeft, Front, FrontRight, Right).
    /// </summary>
    public (SensorData Data, SensorRay[] Rays) ReadSensors(VehiclePhysics car, TrackMap map)
    {
        // Вспомогательная функция: точка на продольной оси машины
        // на смещении offsetForward от центра (в долях Length)
        TrackPoint OriginAt(double offsetForward) => new TrackPoint(
            car.Position.X + Math.Cos(car.Heading) * (VehiclePhysics.Length * offsetForward),
            car.Position.Y + Math.Sin(car.Heading) * (VehiclePhysics.Length * offsetForward));

        // Точки крепления:
        //  - Front (0°) — у носа (как было), чтобы раньше видеть препятствие
        //  - Диагонали (45°) — чуть позади носа, чтобы меньше «скользили» по стене
        //  - Боковые (90°) — у середины кузова, чтобы смотрели вбок от центра
        var originFront = OriginAt(0.35);   // было 0.35 для всех
        var originDiag = OriginAt(0.15);   // диагонали — ближе к центру
        var originSide = OriginAt(0.00);   // боковые — ровно центр кузова

        double[] relativeAngles =
        [
            -Math.PI / 2,  // Left (-90°)
        -Math.PI / 4,  // FrontLeft (-45°)
        0.0,           // Front (0°)
        Math.PI / 4,   // FrontRight (+45°)
        Math.PI / 2    // Right (+90°)
        ];

        TrackPoint[] origins =
        [
            originSide,   // Left
        originDiag,   // FrontLeft
        originFront,  // Front
        originDiag,   // FrontRight
        originSide    // Right
        ];

        var rays = new SensorRay[5];
        for (var i = 0; i < 5; i++)
        {
            var angle = car.Heading + relativeAngles[i];
            var dist = CastRay(origins[i], angle, map);
            var end = new TrackPoint(
                origins[i].X + Math.Cos(angle) * dist,
                origins[i].Y + Math.Sin(angle) * dist);
            rays[i] = new SensorRay(origins[i], end, dist / MaxSensorRange);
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

        // Получаем угол поворота от отдельного контроллера
        var steeringAngle = _rotationController.Calculate(sensors);

        // Преобразуем градусы из [-90..90] в [-1..1]
        var steerNorm = Math.Clamp(steeringAngle / 90.0, -1.0, 1.0);

        // --- Сглаживание руля ---
        const double maxDeltaNormal = 0.15;
        double maxDelta = sensors.Front < 0.25f ? 0.35 :
                          sensors.Front < 0.40f ? 0.30 : maxDeltaNormal;
        // НОВОЕ: если противоположная диагональ тесная — корпус близко к препятствию.
        // Руль должен доворачиваться быстрее, чтобы уйти.
        float minSide = Math.Min(
            Math.Min(sensors.FrontLeft, sensors.FrontRight),
            Math.Min(sensors.Left, sensors.Right));

        if (minSide < 0.15f)
            maxDelta = Math.Max(maxDelta, 0.50);   // быстрее доворачиваем при стене вплотную

        var delta = Math.Clamp(steerNorm - _lastSteer, -maxDelta, maxDelta);
        _lastSteer += delta;
        steerNorm = _lastSteer;

        // ---Ограничение скорости при близком препятствии ---
        if (sensors.Front < 0.25f)
            speedNorm = Math.Min(speedNorm, 0.15);
        else if (sensors.Front < 0.40f)
            speedNorm = Math.Min(speedNorm, 0.40);

        // Чем сильнее поворот, тем ниже скорость — НО только если Front не критический.
        // При Front < 0.25 скорость уже минимальна (0.15), и машине нужно ДВИГАТЬСЯ,
        // чтобы выйти из зоны. Умножать 0.15 на turnFactor = 0.71 → 0.107 — машина встаёт.
        if (sensors.Front >= 0.25f)
        {
            double turnFactor = 1.0 - 0.35 * Math.Abs(steerNorm);
            speedNorm *= turnFactor;
        }

        if (minSide < 0.20f)
            speedNorm = Math.Min(speedNorm, 0.30);
        if (minSide < 0.15f)
            speedNorm = Math.Min(speedNorm, 0.20);

        Debug.WriteLine(
        $"steer={steerNorm:F2} spd={speedNorm * VehiclePhysics.MaxSpeed:F0} " +
        $"F={sensors.Front:F2} FL={sensors.FrontLeft:F2} FR={sensors.FrontRight:F2} " +
        $"L={sensors.Left:F2} R={sensors.Right:F2}");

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

        engine.RegisterInput(front);
        engine.RegisterInput(frontLeft);
        engine.RegisterInput(frontRight);
        engine.RegisterInput(diff);
        engine.RegisterOutput(speed);

        // Правила скорости
        engine.AddRule(new FuzzyRule("Спереди препятствие — медленно",
            i => i["FrontDistance"]["Close"], "TargetSpeed", "Slow"));
        engine.AddRule(new FuzzyRule("Средняя дистанция — средняя скорость",
            i => i["FrontDistance"]["Medium"], "TargetSpeed", "Medium"));
        engine.AddRule(new FuzzyRule("Спереди свободно — быстро",
            i => i["FrontDistance"]["Far"], "TargetSpeed", "Fast"));

        return engine;
    }
}
