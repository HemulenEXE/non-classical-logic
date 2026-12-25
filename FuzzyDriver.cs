using System.Diagnostics;
using TrackSim.Fuzzy;

namespace TrackSim;

internal readonly record struct SensorRay(TrackPoint Start, TrackPoint End, double NormalizedDistance);

internal sealed class FuzzyDriver
{
    public const double MaxSensorRange = 175.0;
    private readonly InferenceEngine _engine;
    private readonly RotationController _rotationController;
    private double _lastSteer = 0.0;

    public FuzzyDriver()
    {
        _engine = BuildEngine();
        _rotationController = new RotationController();
    }

    /// <summary>
    /// Выполняет трассировку 7 лучей: -85°, -50°, -22°, 0°, +22°, +50°, +85°.
    /// </summary>
    public (SensorData Data, SensorRay[] Rays) ReadSensors(VehiclePhysics car, TrackMap map)
    {
        TrackPoint OriginAt(double offsetForward) => new(
            car.Position.X + Math.Cos(car.Heading) * (VehiclePhysics.Length * offsetForward),
            car.Position.Y + Math.Sin(car.Heading) * (VehiclePhysics.Length * offsetForward));

        var originFront = OriginAt(0.35);  // Передний (0°)
        var originInner = OriginAt(0.28);  // Внутренние диагонали (±22°) — у носа
        var originOuter = OriginAt(0.15);  // Внешние диагонали (±50°) — ближе к центру
        var originSide = OriginAt(0.00);   // Боковые (±85°) — центр кузова

        const double degToRad = Math.PI / 180.0;
        double[] relativeAngles =
        [
            -85.0 * degToRad, // Left
            -50.0 * degToRad, // FrontLeftOuter
            -22.0 * degToRad, // FrontLeftInner
             0.0,             // Front
             22.0 * degToRad, // FrontRightInner
             50.0 * degToRad, // FrontRightOuter
             85.0 * degToRad  // Right
        ];

        TrackPoint[] origins =
        [
            originSide,  // Left (-85°)
            originOuter, // FrontLeftOuter (-50°)
            originInner, // FrontLeftInner (-22°)
            originFront, // Front (0°)
            originInner, // FrontRightInner (+22°)
            originOuter, // FrontRightOuter (+50°)
            originSide   // Right (+85°)
        ];

        var rays = new SensorRay[7];
        for (var i = 0; i < 7; i++)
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
            FrontLeftOuter = (float)rays[1].NormalizedDistance,
            FrontLeftInner = (float)rays[2].NormalizedDistance,
            Front = (float)rays[3].NormalizedDistance,
            FrontRightInner = (float)rays[4].NormalizedDistance,
            FrontRightOuter = (float)rays[5].NormalizedDistance,
            Right = (float)rays[6].NormalizedDistance
        };

        return (data, rays);
    }

    /// <summary>
    /// Вычисляет управляющие воздействия (целевая скорость и поворот руля [-1..1]) через нечёткий вывод.
    /// </summary>
    public (double TargetSpeed, double TargetSteer) ComputeControl(SensorData sensors)
    {
        // Эффективная дистанция в переднем конусе (-22°, 0°, +22°)
        var effectiveFront = Math.Min(sensors.Front, Math.Min(sensors.FrontLeftInner, sensors.FrontRightInner) * 1.1f);

        var result = _engine.Infer(new Dictionary<string, double>
        {
            ["FrontDistance"] = effectiveFront
        });

        var speedNorm = result.CrispOutputs["TargetSpeed"];

        // Получаем угол поворота от нечёткого контроллера 7 датчиков
        var steeringAngle = _rotationController.Calculate(sensors);
        var steerNorm = Math.Clamp(steeringAngle / 90.0, -1.0, 1.0);

        // --- Адаптивное сглаживание руля ---
        const double maxDeltaNormal = 0.16;
        double maxDelta = effectiveFront < 0.25f ? 0.38 :
                          effectiveFront < 0.42f ? 0.30 : maxDeltaNormal;

        float minSide = Math.Min(
            Math.Min(sensors.FrontLeftOuter, sensors.FrontRightOuter),
            Math.Min(sensors.Left, sensors.Right));

        if (minSide < 0.16f)
            maxDelta = Math.Max(maxDelta, 0.52);

        var delta = Math.Clamp(steerNorm - _lastSteer, -maxDelta, maxDelta);
        _lastSteer += delta;
        steerNorm = _lastSteer;

        // --- Ограничение скорости при близком препятствии ---
        if (effectiveFront < 0.25f)
            speedNorm = Math.Min(speedNorm, 0.16);
        else if (effectiveFront < 0.42f)
            speedNorm = Math.Min(speedNorm, 0.42);

        if (effectiveFront >= 0.25f)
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
            $"F={sensors.Front:F2} FLi={sensors.FrontLeftInner:F2} FRi={sensors.FrontRightInner:F2} " +
            $"FLo={sensors.FrontLeftOuter:F2} FRo={sensors.FrontRightOuter:F2} " +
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

        var front = new LinguisticVariable("FrontDistance", 0, 1);
        front.AddSet("Close", x => MembershipFunctions.Trapezoid(x, 0, 0, 0.22, 0.42));
        front.AddSet("Medium", x => MembershipFunctions.Trapezoid(x, 0.28, 0.45, 0.65, 0.80));
        front.AddSet("Far", x => MembershipFunctions.Trapezoid(x, 0.68, 0.85, 1, 1));

        var speed = new LinguisticVariable("TargetSpeed", 0, 1);
        speed.AddSet("Slow", x => MembershipFunctions.Trapezoid(x, 0, 0, 0.28, 0.45));
        speed.AddSet("Medium", x => MembershipFunctions.Trapezoid(x, 0.35, 0.52, 0.68, 0.82));
        speed.AddSet("Fast", x => MembershipFunctions.Trapezoid(x, 0.70, 0.85, 1, 1));

        engine.RegisterInput(front);
        engine.RegisterOutput(speed);

        engine.AddRule(new FuzzyRule("Спереди препятствие — медленно",
            i => i["FrontDistance"]["Close"], "TargetSpeed", "Slow"));
        engine.AddRule(new FuzzyRule("Средняя дистанция — средняя скорость",
            i => i["FrontDistance"]["Medium"], "TargetSpeed", "Medium"));
        engine.AddRule(new FuzzyRule("Спереди свободно — быстро",
            i => i["FrontDistance"]["Far"], "TargetSpeed", "Fast"));

        return engine;
    }
}
