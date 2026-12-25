using System.Diagnostics;

namespace TrackSim
{
    internal class RotationController
    {
        private float _avoidDirection = 0f;
        private bool _avoidActive = false;

        private struct TrapezoidFunction
        {
            private float a, b, c, d;

            public TrapezoidFunction(float a, float b, float c, float d)
            {
                if (!(a <= b && b <= c && c <= d))
                    throw new ArgumentException("Некорректные параметры трапеции");

                this.a = a;
                this.b = b;
                this.c = c;
                this.d = d;
            }

            public float Calculate(float x)
            {
                if (float.IsNaN(x) || float.IsInfinity(x))
                    throw new ArgumentException("Некорректное значение датчика");

                if (x < a || x > d) return 0f;
                if (x >= b && x <= c) return 1f;
                if (x < b) return (x - a) / (b - a);
                return (d - x) / (d - c);
            }
        }

        private struct DistanceFunctions
        {
            public TrapezoidFunction Near;
            public TrapezoidFunction Medium;
            public TrapezoidFunction Far;

            public DistanceFunctions()
            {
                Near = new TrapezoidFunction(0f, 0f, 0.2f, 0.4f);
                Medium = new TrapezoidFunction(0.2f, 0.4f, 0.7f, 0.9f);
                Far = new TrapezoidFunction(0.7f, 0.9f, 1f, 1f);
            }
        }

        private struct RotateFunctions
        {
            public TrapezoidFunction SharpLeft;
            public TrapezoidFunction Left;
            public TrapezoidFunction Straight;
            public TrapezoidFunction Right;
            public TrapezoidFunction SharpRight;

            public RotateFunctions()
            {
                SharpLeft = new TrapezoidFunction(-90, -90, -60, -30);
                Left = new TrapezoidFunction(-60, -40, -20, 0);
                Straight = new TrapezoidFunction(-20, -10, 10, 20);
                Right = new TrapezoidFunction(0, 20, 40, 60);
                SharpRight = new TrapezoidFunction(30, 60, 90, 90);
            }
        }

        private struct FuzzyDistance
        {
            public float Near;
            public float Medium;
            public float Far;
        }

        private struct SensorsFuzzyDistance
        {
            public FuzzyDistance Left;
            public FuzzyDistance FrontLeftOuter;
            public FuzzyDistance FrontLeftInner;
            public FuzzyDistance Front;
            public FuzzyDistance FrontRightInner;
            public FuzzyDistance FrontRightOuter;
            public FuzzyDistance Right;
        }

        private struct FuzzySteering
        {
            public float SharpLeft;
            public float Left;
            public float Straight;
            public float Right;
            public float SharpRight;
        }

        private enum Sensor
        {
            Left,
            FrontLeftOuter,
            FrontLeftInner,
            Front,
            FrontRightInner,
            FrontRightOuter,
            Right
        }

        private enum DistanceTerm
        {
            Near,
            Medium,
            Far
        }

        private enum SteeringTerm
        {
            SharpLeft,
            Left,
            Straight,
            Right,
            SharpRight
        }

        private enum LogicalOperator
        {
            AND,
            OR
        }

        private struct Condition
        {
            public Sensor Sensor;
            public DistanceTerm Term;

            public Condition(Sensor sensor, DistanceTerm term)
            {
                Sensor = sensor;
                Term = term;
            }
        }

        private class Rule
        {
            public Condition[] Conditions;
            public LogicalOperator Operator;
            public SteeringTerm Conclusion;

            public Rule(
                LogicalOperator logicalOperator,
                SteeringTerm conclusion,
                params Condition[] conditions)
            {
                Conditions = conditions;
                Operator = logicalOperator;
                Conclusion = conclusion;
            }
        }

        private readonly DistanceFunctions distanceFunctions = new();
        private readonly RotateFunctions rotateFunctions = new();

        private readonly List<Rule> rules = new()
        {
            // Впереди (0° и ±22°) свободно => Прямо
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.Straight,
                new Condition(Sensor.Front, DistanceTerm.Far),
                new Condition(Sensor.FrontLeftInner, DistanceTerm.Far),
                new Condition(Sensor.FrontRightInner, DistanceTerm.Far),
                new Condition(Sensor.FrontLeftOuter, DistanceTerm.Far),
                new Condition(Sensor.FrontRightOuter, DistanceTerm.Far)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.Straight,
                new Condition(Sensor.Front, DistanceTerm.Far),
                new Condition(Sensor.FrontLeftInner, DistanceTerm.Far),
                new Condition(Sensor.FrontRightInner, DistanceTerm.Far),
                new Condition(Sensor.FrontLeftOuter, DistanceTerm.Medium),
                new Condition(Sensor.FrontRightOuter, DistanceTerm.Medium)
            ),

            // Внутренний передний левый луч (-22°) видит препятствие => увод вправо
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.Right,
                new Condition(Sensor.FrontLeftInner, DistanceTerm.Medium),
                new Condition(Sensor.FrontRightInner, DistanceTerm.Far)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpRight,
                new Condition(Sensor.FrontLeftInner, DistanceTerm.Near),
                new Condition(Sensor.FrontRightInner, DistanceTerm.Far)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpRight,
                new Condition(Sensor.FrontLeftInner, DistanceTerm.Near),
                new Condition(Sensor.FrontRightInner, DistanceTerm.Medium)
            ),

            // Внутренний передний правый луч (+22°) видит препятствие => увод влево
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.Left,
                new Condition(Sensor.FrontRightInner, DistanceTerm.Medium),
                new Condition(Sensor.FrontLeftInner, DistanceTerm.Far)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpLeft,
                new Condition(Sensor.FrontRightInner, DistanceTerm.Near),
                new Condition(Sensor.FrontLeftInner, DistanceTerm.Far)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpLeft,
                new Condition(Sensor.FrontRightInner, DistanceTerm.Near),
                new Condition(Sensor.FrontLeftInner, DistanceTerm.Medium)
            ),

            // Внешний левый луч (-50°) приближается к борту/препятствию => плавно или резко вправо
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.Right,
                new Condition(Sensor.Front, DistanceTerm.Far),
                new Condition(Sensor.FrontLeftOuter, DistanceTerm.Medium),
                new Condition(Sensor.FrontRightOuter, DistanceTerm.Far)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpRight,
                new Condition(Sensor.FrontLeftOuter, DistanceTerm.Near),
                new Condition(Sensor.FrontRightOuter, DistanceTerm.Far)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.Right,
                new Condition(Sensor.FrontLeftOuter, DistanceTerm.Near),
                new Condition(Sensor.FrontRightOuter, DistanceTerm.Medium)
            ),

            // Внешний правый луч (+50°) приближается к борту/препятствию => плавно или резко влево
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.Left,
                new Condition(Sensor.Front, DistanceTerm.Far),
                new Condition(Sensor.FrontRightOuter, DistanceTerm.Medium),
                new Condition(Sensor.FrontLeftOuter, DistanceTerm.Far)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpLeft,
                new Condition(Sensor.FrontRightOuter, DistanceTerm.Near),
                new Condition(Sensor.FrontLeftOuter, DistanceTerm.Far)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.Left,
                new Condition(Sensor.FrontRightOuter, DistanceTerm.Near),
                new Condition(Sensor.FrontLeftOuter, DistanceTerm.Medium)
            ),

            // Впереди (0°) средняя дистанция: поворачиваем в более свободную сторону
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpLeft,
                new Condition(Sensor.Front, DistanceTerm.Medium),
                new Condition(Sensor.FrontLeftInner, DistanceTerm.Far),
                new Condition(Sensor.FrontLeftOuter, DistanceTerm.Far)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.Left,
                new Condition(Sensor.Front, DistanceTerm.Medium),
                new Condition(Sensor.FrontLeftInner, DistanceTerm.Medium),
                new Condition(Sensor.FrontLeftOuter, DistanceTerm.Far),
                new Condition(Sensor.FrontRightInner, DistanceTerm.Near)
            ),
            new Rule(
                LogicalOperator.AND,
SteeringTerm.SharpRight,
new Condition(Sensor.Front, DistanceTerm.Medium),
new Condition(Sensor.FrontRightInner, DistanceTerm.Far),
new Condition(Sensor.FrontRightOuter, DistanceTerm.Far)
),
new Rule(
LogicalOperator.AND,
SteeringTerm.Right,
new Condition(Sensor.Front, DistanceTerm.Medium),
new Condition(Sensor.FrontRightInner, DistanceTerm.Medium),
new Condition(Sensor.FrontRightOuter, DistanceTerm.Far),
new Condition(Sensor.FrontLeftInner, DistanceTerm.Near)
),
// Близко к левой стене (-85°) => вправо
new Rule(
LogicalOperator.AND,
SteeringTerm.SharpRight,
new Condition(Sensor.Right, DistanceTerm.Far),
new Condition(Sensor.Left, DistanceTerm.Near)
),
new Rule(
LogicalOperator.AND,
SteeringTerm.Right,
new Condition(Sensor.Right, DistanceTerm.Medium),
new Condition(Sensor.Left, DistanceTerm.Near)
),
// Близко к правой стене (+85°) => влево
new Rule(
LogicalOperator.AND,
SteeringTerm.SharpLeft,
new Condition(Sensor.Left, DistanceTerm.Far),
new Condition(Sensor.Right, DistanceTerm.Near)
),
new Rule(
LogicalOperator.AND,
SteeringTerm.Left,
new Condition(Sensor.Left, DistanceTerm.Medium),
new Condition(Sensor.Right, DistanceTerm.Near)
)
};
        /// 
        /// Возвращает целевой угол поворота в градусах [-90..90] по показаниям 7 датчиков.
        /// 
        public float Calculate(SensorData sensors)
        {
            SensorsFuzzyDistance fuzzySensors = Fuzzification(sensors);
            // Активируем экстренный объезд, если препятствие близко по центру (0°)
            // или сразу по обоим внутренним передним лучам (±22°)
            bool frontBlocked = fuzzySensors.Front.Near > 0f ||
            (fuzzySensors.FrontLeftInner.Near > 0.3f && fuzzySensors.FrontRightInner.Near > 0.3f);
            if (frontBlocked)
            {
                return SelectAvoidanceDirection(sensors);
            }
            if (sensors.Front > 0.50f && sensors.FrontLeftInner > 0.45f && sensors.FrontRightInner > 0.45f)
            {
                _avoidActive = false;
                _avoidDirection = 0f;
            }
            FuzzySteering fuzzySteering = Inference(fuzzySensors);
            float angleDeg = Defuzzification(fuzzySteering);
            // Мягкое выравнивание по центру коридора с учётом внутренних и внешних лучей
            float leftSpace = (fuzzySensors.FrontLeftInner.Far + fuzzySensors.FrontLeftOuter.Far) * 0.5f;
            float rightSpace = (fuzzySensors.FrontRightInner.Far + fuzzySensors.FrontRightOuter.Far) * 0.5f;
            float diff = leftSpace - rightSpace;
            if (Math.Abs(diff) > 0.22f && Math.Abs(angleDeg) < 15f)
            {
                angleDeg += -20f * Math.Sign(diff);
                angleDeg = Math.Clamp(angleDeg, -45f, 45f);
            }
            // Жёсткая защита от притирания борта или угла к стене
            const float wallThreshold = 0.20f;
            bool leftWall = sensors.Left < wallThreshold || sensors.FrontLeftOuter < wallThreshold;
            bool rightWall = sensors.Right < wallThreshold || sensors.FrontRightOuter < wallThreshold;
            if (leftWall && !rightWall)
            {
                angleDeg = Math.Max(angleDeg, angleDeg < 0f ? 25f : 15f);
            }
            else if (rightWall && !leftWall)
            {
                angleDeg = Math.Min(angleDeg, angleDeg > 0f ? -25f : -15f);
            }
            return angleDeg;
        }
        private float SelectAvoidanceDirection(SensorData sensors)
        {
            // Взвешенная оценка свободного пространства слева и справа по 3 лучам с каждой стороны
            double leftClearance = sensors.Left * 0.20 + sensors.FrontLeftOuter * 0.35 + sensors.FrontLeftInner * 0.45;
            double rightClearance = sensors.Right * 0.20 + sensors.FrontRightOuter * 0.35 + sensors.FrontRightInner * 0.45;
            bool leftSideBlocked = sensors.Left < 0.16 && sensors.FrontLeftOuter < 0.28;
            bool rightSideBlocked = sensors.Right < 0.16 && sensors.FrontRightOuter < 0.28;
            float minFront = Math.Min(sensors.Front, Math.Min(sensors.FrontLeftInner, sensors.FrontRightInner));
            float urgency = Math.Clamp((0.5f - minFront) / 0.4f, 0f, 1f);
            float sharpAngle = 50f + 25f * urgency;
            if (_avoidActive && _avoidDirection != 0f)
            {
                bool chosenSideBlocked =
                (_avoidDirection < 0 && (leftClearance < 0.25 || leftSideBlocked)) ||
                (_avoidDirection > 0 && (rightClearance < 0.25 || rightSideBlocked));
                bool otherSideMuchBetter =
                (_avoidDirection < 0 && rightClearance > leftClearance + 0.30) ||
                (_avoidDirection > 0 && leftClearance > rightClearance + 0.30);
                bool currentSideTight =
                (_avoidDirection < 0 && leftClearance < 0.30) ||
                (_avoidDirection > 0 && rightClearance < 0.30);
                bool shouldReconsider = chosenSideBlocked ||
                (otherSideMuchBetter && currentSideTight);
                if (!shouldReconsider)
                {
                    float oppositeTight = 0f;
                    float leftNear = Math.Min(sensors.FrontLeftOuter, sensors.FrontLeftInner);
                    float rightNear = Math.Min(sensors.FrontRightOuter, sensors.FrontRightInner);
                    if (_avoidDirection > 0 && leftNear < 0.20f)
                        oppositeTight = (0.20f - leftNear) / 0.20f;
                    else if (_avoidDirection < 0 && rightNear < 0.20f)
                        oppositeTight = (0.20f - rightNear) / 0.20f;
                    float boostedAngle = Math.Min(sharpAngle + 20f * oppositeTight, 85f);
                    return _avoidDirection * boostedAngle;
                }
                _avoidActive = false;
                _avoidDirection = 0f;
            }
            const double margin = 0.08;
            float chosen;
            if (leftSideBlocked && !rightSideBlocked)
                chosen = +1f;
            else if (rightSideBlocked && !leftSideBlocked)
                chosen = -1f;
            else if (leftClearance > rightClearance + margin)
                chosen = -1f;
            else if (rightClearance > leftClearance + margin)
                chosen = +1f;
            else if (sensors.Left > sensors.Right + 0.05)
                chosen = -1f;
            else if (sensors.Right > sensors.Left + 0.05)
                chosen = +1f;
            else
                chosen = (sensors.FrontLeftInner >= sensors.FrontRightInner) ? -1f : +1f;
            _avoidDirection = chosen;
            _avoidActive = true;
            return chosen * sharpAngle;
        }
        private SensorsFuzzyDistance Fuzzification(SensorData sensors) => new()
        {
            Left = FuzzifyDistance(sensors.Left),
            FrontLeftOuter = FuzzifyDistance(sensors.FrontLeftOuter),
            FrontLeftInner = FuzzifyDistance(sensors.FrontLeftInner),
            Front = FuzzifyDistance(sensors.Front),
            FrontRightInner = FuzzifyDistance(sensors.FrontRightInner),
            FrontRightOuter = FuzzifyDistance(sensors.FrontRightOuter),
            Right = FuzzifyDistance(sensors.Right)
        };
        private FuzzyDistance FuzzifyDistance(float distance) => new()
        {
            Near = distanceFunctions.Near.Calculate(distance),
            Medium = distanceFunctions.Medium.Calculate(distance),
            Far = distanceFunctions.Far.Calculate(distance)
        };
        private float GetMembership(SensorsFuzzyDistance sensors, Condition condition)
        {
            var distance = condition.Sensor switch
            {
                Sensor.Left => sensors.Left,
                Sensor.FrontLeftOuter => sensors.FrontLeftOuter,
                Sensor.FrontLeftInner => sensors.FrontLeftInner,
                Sensor.Front => sensors.Front,
                Sensor.FrontRightInner => sensors.FrontRightInner,
                Sensor.FrontRightOuter => sensors.FrontRightOuter,
                Sensor.Right => sensors.Right,
                _ => throw new ArgumentException("Неизвестный датчик")
            };
            return condition.Term switch
            {
                DistanceTerm.Near => distance.Near,
                DistanceTerm.Medium => distance.Medium,
                DistanceTerm.Far => distance.Far,
                _ => throw new ArgumentException("Неизвестный терм расстояния")
            };
        }
        private float EvaluateRule(Rule rule, SensorsFuzzyDistance sensors)
        {
            float result = rule.Operator == LogicalOperator.AND ? 1f : 0f;
            foreach (Condition condition in rule.Conditions)
            {
                float membership = GetMembership(sensors, condition);
                result = rule.Operator == LogicalOperator.AND
                ? Math.Min(result, membership)
                : Math.Max(result, membership);
            }
            return result;
        }
        private FuzzySteering Inference(SensorsFuzzyDistance sensors)
        {
            var result = new FuzzySteering();
            foreach (Rule rule in rules)
            {
                float activation = EvaluateRule(rule, sensors);
                if (activation <= 0f) continue;
                switch (rule.Conclusion)
                {
                    case SteeringTerm.SharpLeft:
                        result.SharpLeft = Math.Max(result.SharpLeft, activation);
                        break;
                    case SteeringTerm.Left:
                        result.Left = Math.Max(result.Left, activation);
                        break;
                    case SteeringTerm.Straight:
                        result.Straight = Math.Max(result.Straight, activation);
                        break;
                    case SteeringTerm.Right:
                        result.Right = Math.Max(result.Right, activation);
                        break;
                    case SteeringTerm.SharpRight:
                        result.SharpRight = Math.Max(result.SharpRight, activation);
                        break;
                }
            }
            return result;
        }
        private float GetSteeringMembership(SteeringTerm term, float angle) => term switch
        {
            SteeringTerm.SharpLeft => rotateFunctions.SharpLeft.Calculate(angle),
            SteeringTerm.Left => rotateFunctions.Left.Calculate(angle),
            SteeringTerm.Straight => rotateFunctions.Straight.Calculate(angle),
            SteeringTerm.Right => rotateFunctions.Right.Calculate(angle),
            SteeringTerm.SharpRight => rotateFunctions.SharpRight.Calculate(angle),
            _ => throw new ArgumentException("Неизвестный терм поворота")
        };
        private float Defuzzification(FuzzySteering fuzzySteering)
        {
            double numerator = 0.0;
            double denominator = 0.0;
            for (float angle = -90f; angle <= 90f; angle += 1f)
            {
                float aggregatedMembership = 0f;
                foreach (SteeringTerm term in Enum.GetValues(typeof(SteeringTerm)))
                {
                    float activation = term switch
                    {
                        SteeringTerm.SharpLeft => fuzzySteering.SharpLeft,
                        SteeringTerm.Left => fuzzySteering.Left,
                        SteeringTerm.Straight => fuzzySteering.Straight,
                        SteeringTerm.Right => fuzzySteering.Right,
                        SteeringTerm.SharpRight => fuzzySteering.SharpRight,
                        _ => 0f
                    };
                    float membership = Math.Min(activation, GetSteeringMembership(term, angle));
                    aggregatedMembership = Math.Max(aggregatedMembership, membership);
                }
                numerator += angle * aggregatedMembership;
                denominator += aggregatedMembership;
            }
            return denominator == 0.0 ? 0f : (float)(numerator / denominator);
        }
    }
}