using System;
using System.Collections.Generic;

using System;
using System.Diagnostics;

namespace TrackSim
{
    internal class RotationController
    {
        private float _avoidDirection = 0f;
        private bool _avoidActive = false;   // флаг активного объезда (вместо счётчика тиков)

        // Структура для описания нечёткого множества функцией трапеции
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

            // Вычисление степени принадлежности
            public float Calculate(float x)
            {
                if (float.IsNaN(x) || float.IsInfinity(x))
                    throw new ArgumentException("Некорректное значение датчика");

                if (x < a || x > d)
                    return 0f;

                if (x >= b && x <= c)
                    return 1f;

                if (x < b)
                    return (x - a) / (b - a);

                return (d - x) / (d - c);
            }
        }

        // Три функции принадлежности расстояния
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

        // Функции принадлежности поворотов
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

        // Результат фаззификации одного датчика
        private struct FuzzyDistance
        {
            public float Near;
            public float Medium;
            public float Far;
        }

        // Результат фаззификации всех датчиков
        private struct SensorsFuzzyDistance
        {
            public FuzzyDistance Left;
            public FuzzyDistance FrontLeft;
            public FuzzyDistance Front;
            public FuzzyDistance FrontRight;
            public FuzzyDistance Right;
        }

        // Результат принадлежности к множествам поворотов после применения правил
        private struct FuzzySteering
        {
            public float SharpLeft;
            public float Left;
            public float Straight;
            public float Right;
            public float SharpRight;
        }

        // Датчики, используемые в условиях правил
        private enum Sensor
        {
            Left,
            FrontLeft,
            Front,
            FrontRight,
            Right
        }

        // Термы расстояния
        private enum DistanceTerm
        {
            Near,
            Medium,
            Far
        }

        // Выходные термы поворота
        private enum SteeringTerm
        {
            SharpLeft,
            Left,
            Straight,
            Right,
            SharpRight
        }

        // Логические операторы, используемые в правилах
        private enum LogicalOperator
        {
            AND,
            OR
        }

        // Условие одного правила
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

        // Структура одного правила нечёткого вывода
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

        private readonly DistanceFunctions distanceFunctions =
            new DistanceFunctions();

        private readonly RotateFunctions rotateFunctions =
            new RotateFunctions();

        // Набор правил управления поворотами
        private readonly List<Rule> rules = new List<Rule>
        {
            // Впереди свободно => Прямо
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.Straight,
                new Condition(Sensor.Front, DistanceTerm.Far),
                new Condition(Sensor.FrontLeft, DistanceTerm.Far),
                new Condition(Sensor.FrontRight, DistanceTerm.Far)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.Straight,
                new Condition(Sensor.Front, DistanceTerm.Far),
                new Condition(Sensor.FrontLeft, DistanceTerm.Medium),
                new Condition(Sensor.FrontRight, DistanceTerm.Medium)
            ),

            // Впереди препятствие и слева свободно => Влево
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpLeft,
                new Condition(Sensor.Front, DistanceTerm.Medium),
                new Condition(Sensor.FrontLeft, DistanceTerm.Far),
                new Condition(Sensor.Left, DistanceTerm.Far)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.Left,
                new Condition(Sensor.Front, DistanceTerm.Medium),
                new Condition(Sensor.FrontLeft, DistanceTerm.Far),
                new Condition(Sensor.Left, DistanceTerm.Medium)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpLeft,
                new Condition(Sensor.Front, DistanceTerm.Medium),
                new Condition(Sensor.FrontLeft, DistanceTerm.Medium),
                new Condition(Sensor.Left, DistanceTerm.Far)
            ),

            // Впереди препятствие и слева мало места => Вправо
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpRight,
                new Condition(Sensor.Front, DistanceTerm.Medium),
                new Condition(Sensor.Right, DistanceTerm.Far),
                new Condition(Sensor.FrontRight, DistanceTerm.Far),
                new Condition(Sensor.Left, DistanceTerm.Near)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.Right,
                new Condition(Sensor.Front, DistanceTerm.Medium),
                new Condition(Sensor.Right, DistanceTerm.Medium),
                new Condition(Sensor.FrontRight, DistanceTerm.Far),
                new Condition(Sensor.Left, DistanceTerm.Near)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpRight,
                new Condition(Sensor.Front, DistanceTerm.Medium),
                new Condition(Sensor.Right, DistanceTerm.Far),
                new Condition(Sensor.FrontRight, DistanceTerm.Medium),
                new Condition(Sensor.Left, DistanceTerm.Near)
            ),

            // Впереди препятствие и справа свободно => Вправо
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpRight,
                new Condition(Sensor.Front, DistanceTerm.Medium),
                new Condition(Sensor.FrontRight, DistanceTerm.Far),
                new Condition(Sensor.Right, DistanceTerm.Far)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.Right,
                new Condition(Sensor.Front, DistanceTerm.Medium),
                new Condition(Sensor.FrontRight, DistanceTerm.Far),
                new Condition(Sensor.Right, DistanceTerm.Medium)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpRight,
                new Condition(Sensor.Front, DistanceTerm.Medium),
                new Condition(Sensor.FrontRight, DistanceTerm.Medium),
                new Condition(Sensor.Right, DistanceTerm.Far)
            ),

            // Впереди препятствие и справа мало места => Влево
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpLeft,
                new Condition(Sensor.Front, DistanceTerm.Medium),
                new Condition(Sensor.Left, DistanceTerm.Far),
                new Condition(Sensor.FrontLeft, DistanceTerm.Far),
                new Condition(Sensor.Right, DistanceTerm.Near)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.Left,
                new Condition(Sensor.Front, DistanceTerm.Medium),
                new Condition(Sensor.Left, DistanceTerm.Medium),
                new Condition(Sensor.FrontLeft, DistanceTerm.Far),
                new Condition(Sensor.Right, DistanceTerm.Near)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpLeft,
                new Condition(Sensor.Front, DistanceTerm.Medium),
                new Condition(Sensor.Left, DistanceTerm.Far),
                new Condition(Sensor.FrontLeft, DistanceTerm.Medium),
                new Condition(Sensor.Right, DistanceTerm.Near)
            ),

            // Препятствие слева => Вправо
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.Right,
                new Condition(Sensor.Front, DistanceTerm.Far),
                new Condition(Sensor.FrontLeft, DistanceTerm.Medium),
                new Condition(Sensor.FrontRight, DistanceTerm.Far)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.Right,
                new Condition(Sensor.Front, DistanceTerm.Far),
                new Condition(Sensor.FrontLeft, DistanceTerm.Near),
                new Condition(Sensor.FrontRight, DistanceTerm.Far)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.Right,
                new Condition(Sensor.Front, DistanceTerm.Medium),
                new Condition(Sensor.FrontLeft, DistanceTerm.Near),
                new Condition(Sensor.FrontRight, DistanceTerm.Medium)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.Right,
                new Condition(Sensor.Front, DistanceTerm.Far),
                new Condition(Sensor.FrontLeft, DistanceTerm.Near),
                new Condition(Sensor.FrontRight, DistanceTerm.Medium)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.Right,
                new Condition(Sensor.Front, DistanceTerm.Medium),
                new Condition(Sensor.FrontLeft, DistanceTerm.Near),
                new Condition(Sensor.FrontRight, DistanceTerm.Far)
            ),

            // Препятствие справа => Влево
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.Left,
                new Condition(Sensor.Front, DistanceTerm.Far),
                new Condition(Sensor.FrontRight, DistanceTerm.Medium),
                new Condition(Sensor.FrontLeft, DistanceTerm.Far)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpLeft,
                new Condition(Sensor.Front, DistanceTerm.Far),
                new Condition(Sensor.FrontRight, DistanceTerm.Near),
                new Condition(Sensor.FrontLeft, DistanceTerm.Far)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpLeft,
                new Condition(Sensor.Front, DistanceTerm.Medium),
                new Condition(Sensor.FrontRight, DistanceTerm.Near),
                new Condition(Sensor.FrontLeft, DistanceTerm.Medium)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpLeft,
                new Condition(Sensor.Front, DistanceTerm.Far),
                new Condition(Sensor.FrontRight, DistanceTerm.Near),
                new Condition(Sensor.FrontLeft, DistanceTerm.Medium)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpLeft,
                new Condition(Sensor.Front, DistanceTerm.Medium),
                new Condition(Sensor.FrontRight, DistanceTerm.Near),
                new Condition(Sensor.FrontLeft, DistanceTerm.Far)
            ),

            // Препятствие спереди и слева => Резко вправо
            // Проверяем свободное пространство справа
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpRight,
                new Condition(Sensor.Front, DistanceTerm.Near),
                new Condition(Sensor.FrontRight, DistanceTerm.Far),
                new Condition(Sensor.FrontLeft, DistanceTerm.Near),
                new Condition(Sensor.Right, DistanceTerm.Medium)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpRight,
                new Condition(Sensor.Front, DistanceTerm.Near),
                new Condition(Sensor.FrontRight, DistanceTerm.Far),
                new Condition(Sensor.FrontLeft, DistanceTerm.Near),
                new Condition(Sensor.Right, DistanceTerm.Near)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpRight,
                new Condition(Sensor.Front, DistanceTerm.Near),
                new Condition(Sensor.FrontRight, DistanceTerm.Far),
                new Condition(Sensor.FrontLeft, DistanceTerm.Medium),
                new Condition(Sensor.Right, DistanceTerm.Medium)
            ),

            // Препятствие спереди и справа => Резко влево
            // Проверяем свободное пространство слева
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpLeft,
                new Condition(Sensor.Front, DistanceTerm.Near),
                new Condition(Sensor.FrontLeft, DistanceTerm.Far),
                new Condition(Sensor.FrontRight, DistanceTerm.Near),
                new Condition(Sensor.Left, DistanceTerm.Medium)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpLeft,
                new Condition(Sensor.Front, DistanceTerm.Near),
                new Condition(Sensor.FrontLeft, DistanceTerm.Far),
                new Condition(Sensor.FrontRight, DistanceTerm.Near),
                new Condition(Sensor.Left, DistanceTerm.Near)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpLeft,
                new Condition(Sensor.Front, DistanceTerm.Near),
                new Condition(Sensor.FrontLeft, DistanceTerm.Far),
                new Condition(Sensor.FrontRight, DistanceTerm.Medium),
                new Condition(Sensor.Left, DistanceTerm.Medium)
            ),

            // Близко к левой стене => Вправо
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpRight,
                new Condition(Sensor.Right, DistanceTerm.Far),
                new Condition(Sensor.Left, DistanceTerm.Near)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.Right,
                new Condition(Sensor.Right, DistanceTerm.Far),
                new Condition(Sensor.FrontLeft, DistanceTerm.Near)
            ),

            // Близко к правой стене => Влево
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.SharpLeft,
                new Condition(Sensor.Left, DistanceTerm.Far),
                new Condition(Sensor.Right, DistanceTerm.Near)
            ),
            new Rule(
                LogicalOperator.AND,
                SteeringTerm.Left,
                new Condition(Sensor.Left, DistanceTerm.Far),
                new Condition(Sensor.FrontRight, DistanceTerm.Near)
            )
        };

        /// <summary>
        /// Главный метод, который возвращает результат работы всего контроллера.
        /// Возвращает угол в градусах [-90..90].
        /// </summary>
        public float Calculate(SensorData sensors)
        {
            SensorsFuzzyDistance fuzzySensors = Fuzzification(sensors);

            if (fuzzySensors.Front.Near > 0f)
            {
                return SelectAvoidanceDirection(sensors);
            }
            else
            {
                if (sensors.Front > 0.50f)
                {
                    _avoidActive = false;
                    _avoidDirection = 0f;
                }
            }

            FuzzySteering fuzzySteering = Inference(fuzzySensors);
            float angleDeg = Defuzzification(fuzzySteering);

            float diff = fuzzySensors.FrontLeft.Far - fuzzySensors.FrontRight.Far;
            if (Math.Abs(diff) > 0.25f && Math.Abs(angleDeg) < 15f)
            {
                angleDeg += -20f * Math.Sign(diff);
                angleDeg = Math.Clamp(angleDeg, -45f, 45f);
            }

            // --- Жёсткая защита: бок или диагональ вплотную к стене ---
            // Fuzzy-инференс смотрит на диагонали (FL/FR), но не видит боковые (L/R).
            // Если стена сбоку вплотную, а инференс даёт поворот В ЭТУ сторону —
            // принудительно уводим в противоположную.
            const float wallThreshold = 0.20f;
            bool leftWall = sensors.Left < wallThreshold || sensors.FrontLeft < wallThreshold;
            bool rightWall = sensors.Right < wallThreshold || sensors.FrontRight < wallThreshold;

            if (leftWall && !rightWall)
            {
                angleDeg = Math.Max(angleDeg, angleDeg < 0f ? 25f : 15f);
            }
            else if (rightWall && !leftWall)
            {
                angleDeg = Math.Min(angleDeg, angleDeg > 0f ? -25f : -15f);
            }

            Debug.WriteLine($"CALC: angleDeg={angleDeg:F1} L={sensors.Left:F2} R={sensors.Right:F2} " +
                $"FL={sensors.FrontLeft:F2} FR={sensors.FrontRight:F2} " +
                $"leftWall={leftWall} rightWall={rightWall}");

            return angleDeg;
        }

        /// <summary>
        /// Выбирает направление объезда центрального препятствия
        /// по сравнительной оценке свободного пространства слева и справа.
        /// Возвращает угол в градусах [-90..90].
        /// </summary>
        private float SelectAvoidanceDirection(SensorData sensors)
        {
            double leftClearance = sensors.Left * 0.3 + sensors.FrontLeft * 0.7;
            double rightClearance = sensors.Right * 0.3 + sensors.FrontRight * 0.7;

            bool leftSideBlocked = sensors.Left < 0.15 && sensors.FrontLeft < 0.30;
            bool rightSideBlocked = sensors.Right < 0.15 && sensors.FrontRight < 0.30;

            float urgency = Math.Clamp((0.5f - sensors.Front) / 0.4f, 0f, 1f);
            float sharpAngle = 50f + 25f * urgency;

            // --- Гистерезис ---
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
                    // НОВОЕ: если противоположная диагональ тесная — корпус близко
                    // к препятствию с другой стороны. Усиливаем угол, чтобы быстрее уйти.
                    // При dir=+1 (вправо) и FL<0.20 — слева препятствие близко к корпусу.
                    float oppositeTight = 0f;
                    if (_avoidDirection > 0 && sensors.FrontLeft < 0.20f)
                        oppositeTight = (0.20f - sensors.FrontLeft) / 0.20f;  // 0..1
                    else if (_avoidDirection < 0 && sensors.FrontRight < 0.20f)
                        oppositeTight = (0.20f - sensors.FrontRight) / 0.20f;

                    float boostedAngle = sharpAngle + 20f * oppositeTight;  // до +20°
                    boostedAngle = Math.Min(boostedAngle, 85f);             // не больше 85°

                    return _avoidDirection * boostedAngle;
                }
                _avoidActive = false;
                _avoidDirection = 0f;
            }

            // --- Выбор стороны (без изменений) ---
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
                chosen = (sensors.FrontLeft >= sensors.FrontRight) ? -1f : +1f;

            _avoidDirection = chosen;
            _avoidActive = true;

            Debug.WriteLine(
                $"AVOID: F={sensors.Front:F2} FL={sensors.FrontLeft:F2} FR={sensors.FrontRight:F2} " +
                $"L={sensors.Left:F2} R={sensors.Right:F2} dir={chosen} angle={chosen * sharpAngle:F1} " +
                $"LC={leftClearance:F2} RC={rightClearance:F2} LB={leftSideBlocked} RB={rightSideBlocked}");

            return chosen * sharpAngle;
        }

        // Фаззификация всех датчиков
        private SensorsFuzzyDistance Fuzzification(SensorData sensors)
        {
            return new SensorsFuzzyDistance
            {
                Left = FuzzifyDistance(sensors.Left),
                FrontLeft = FuzzifyDistance(sensors.FrontLeft),
                Front = FuzzifyDistance(sensors.Front),
                FrontRight = FuzzifyDistance(sensors.FrontRight),
                Right = FuzzifyDistance(sensors.Right)
            };
        }

        // Фаззификация одного расстояния
        private FuzzyDistance FuzzifyDistance(float distance)
        {
            return new FuzzyDistance
            {
                Near = distanceFunctions.Near.Calculate(distance),
                Medium = distanceFunctions.Medium.Calculate(distance),
                Far = distanceFunctions.Far.Calculate(distance)
            };
        }

        // Получение степени принадлежности конкретного датчика
        // к указанному терму расстояния
        private float GetMembership(
            SensorsFuzzyDistance sensors,
            Condition condition)
        {
            FuzzyDistance distance;

            // Выбираем результат фаззификации нужного датчика
            switch (condition.Sensor)
            {
                case Sensor.Left:
                    distance = sensors.Left;
                    break;

                case Sensor.FrontLeft:
                    distance = sensors.FrontLeft;
                    break;

                case Sensor.Front:
                    distance = sensors.Front;
                    break;

                case Sensor.FrontRight:
                    distance = sensors.FrontRight;
                    break;

                case Sensor.Right:
                    distance = sensors.Right;
                    break;

                default:
                    throw new ArgumentException("Неизвестный датчик");
            }

            // Возвращаем степень принадлежности к нужному терму
            switch (condition.Term)
            {
                case DistanceTerm.Near:
                    return distance.Near;

                case DistanceTerm.Medium:
                    return distance.Medium;

                case DistanceTerm.Far:
                    return distance.Far;

                default:
                    throw new ArgumentException("Неизвестный терм расстояния");
            }
        }

        // Вычисление степени активации одного правила
        private float EvaluateRule(
            Rule rule,
            SensorsFuzzyDistance sensors)
        {
            float result;

            // Для AND используется минимум, для OR — максимум
            if (rule.Operator == LogicalOperator.AND)
                result = 1f;
            else
                result = 0f;

            // Вычисляем степени принадлежности всех условий правила
            foreach (Condition condition in rule.Conditions)
            {
                float membership =
                    GetMembership(sensors, condition);

                if (rule.Operator == LogicalOperator.AND)
                    result = Math.Min(result, membership);
                else
                    result = Math.Max(result, membership);
            }

            return result;
        }

        // Выполнение логического вывода по всей базе правил
        private FuzzySteering Inference(
            SensorsFuzzyDistance sensors)
        {
            FuzzySteering result = new FuzzySteering();

            // Проверяем каждое правило и определяем степень его активации
            foreach (Rule rule in rules)
            {
                float activation =
                    EvaluateRule(rule, sensors);

                if (activation > 0f)
                {
                    Debug.WriteLine(
                        $"Rule: {rule.Conclusion}, activation={activation:F3}");
                }

                // Если несколько правил приводят к одному выходному терму,
                // объединяем их результаты с помощью операции MAX
                switch (rule.Conclusion)
                {
                    case SteeringTerm.SharpLeft:
                        result.SharpLeft =
                            Math.Max(result.SharpLeft, activation);
                        break;

                    case SteeringTerm.Left:
                        result.Left =
                            Math.Max(result.Left, activation);
                        break;

                    case SteeringTerm.Straight:
                        result.Straight =
                            Math.Max(result.Straight, activation);
                        break;

                    case SteeringTerm.Right:
                        result.Right =
                            Math.Max(result.Right, activation);
                        break;

                    case SteeringTerm.SharpRight:
                        result.SharpRight =
                            Math.Max(result.SharpRight, activation);
                        break;
                }
            }

            return result;
        }

        // Получение функции принадлежности выходного терма
        // для конкретного значения угла поворота
        private float GetSteeringMembership(
            SteeringTerm term,
            float angle)
        {
            switch (term)
            {
                case SteeringTerm.SharpLeft:
                    return rotateFunctions.SharpLeft.Calculate(angle);

                case SteeringTerm.Left:
                    return rotateFunctions.Left.Calculate(angle);

                case SteeringTerm.Straight:
                    return rotateFunctions.Straight.Calculate(angle);

                case SteeringTerm.Right:
                    return rotateFunctions.Right.Calculate(angle);

                case SteeringTerm.SharpRight:
                    return rotateFunctions.SharpRight.Calculate(angle);

                default:
                    throw new ArgumentException("Неизвестный терм поворота");
            }
        }

        // Дефаззификация методом центра тяжести
        private float Defuzzification(FuzzySteering fuzzySteering)
        {
            double numerator = 0.0;
            double denominator = 0.0;

            // Перебираем все возможные значения угла поворота с шагом в один градус
            for (float angle = -90f; angle <= 90f; angle += 1f)
            {
                float aggregatedMembership = 0f;

                // Получаем степень активации каждого выходного терма
                // и объединяем функции принадлежности с помощью MAX
                foreach (SteeringTerm term in
                    Enum.GetValues(typeof(SteeringTerm)))
                {
                    float activation = 0f;

                    switch (term)
                    {
                        case SteeringTerm.SharpLeft:
                            activation = fuzzySteering.SharpLeft;
                            break;

                        case SteeringTerm.Left:
                            activation = fuzzySteering.Left;
                            break;

                        case SteeringTerm.Straight:
                            activation = fuzzySteering.Straight;
                            break;

                        case SteeringTerm.Right:
                            activation = fuzzySteering.Right;
                            break;

                        case SteeringTerm.SharpRight:
                            activation = fuzzySteering.SharpRight;
                            break;
                    }

                    // Ограничиваем функцию принадлежности
                    // степенью активации соответствующего правила
                    float membership = Math.Min(
                        activation,
                        GetSteeringMembership(term, angle));

                    // Агрегируем выходные множества
                    aggregatedMembership = Math.Max(
                        aggregatedMembership,
                        membership);
                }

                // Накапливаем числитель и знаменатель
                // для вычисления координаты центра тяжести
                numerator += angle * aggregatedMembership;
                denominator += aggregatedMembership;
            }

            // Если ни одно правило не активировалось, возвращаем нулевой угол поворота
            if (denominator == 0.0)
                return 0f;

            // Вычисляем координату центра тяжести
            return (float)(numerator / denominator);
        }
    }
}