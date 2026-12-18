using System;
using System.Collections.Generic;

using System;

namespace WpfApp1
{
    internal class RotationController
    {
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
            // Фаззификация показаний датчиков
            SensorsFuzzyDistance fuzzySensors =
                Fuzzification(sensors);

            // Если препятствие находится прямо перед машиной,
            // выбираем направление по свободному пространству сбоку
            if (fuzzySensors.Front.Near > 0f)
            {
                return SelectAvoidanceDirection(sensors);
            }

            // Применение правил нечёткого вывода
            FuzzySteering fuzzySteering =
                Inference(fuzzySensors);

            // Определение итогового угла поворота
            float angleDeg = Defuzzification(fuzzySteering);

            // === НОВОЕ: коррекция по диагоналям ===
            // Если диагонали сильно различаются, а инференс дал ~0
            // (симметричные правила погасили друг друга) — подруливаем
            // в сторону более свободной диагонали.
            // f.FrontLeft.Far - f.FrontRight.Far > 0 => слева свободнее => влево (отрицательный)
            float diff = fuzzySensors.FrontLeft.Far - fuzzySensors.FrontRight.Far;
            if (Math.Abs(diff) > 0.25f && Math.Abs(angleDeg) < 15f)
            {
                // Корректируем на ±20° в сторону свободной диагонали
                angleDeg += -20f * Math.Sign(diff);
                angleDeg = Math.Clamp(angleDeg, -45f, 45f);
            }

            return angleDeg;
        }

        /// <summary>
        /// Выбирает направление объезда центрального препятствия
        /// по сравнительной оценке свободного пространства слева и справа.
        /// Возвращает угол в градусах [-90..90].
        /// </summary>
        private float SelectAvoidanceDirection(SensorData sensors)
        {
            // Жёсткие запреты по сырым датчикам
            bool leftBlocked = sensors.FrontLeft < 0.30f || sensors.Left < 0.40f;
            bool rightBlocked = sensors.FrontRight < 0.30f || sensors.Right < 0.40f;

            // Чем ближе препятствие впереди — тем круче нужен поворот.
            // F = 0.4 (Medium) -> 40°; F = 0.1 (Near) -> 70°
            float urgency = Math.Clamp((0.4f - sensors.Front) / 0.3f, 0f, 1f); // 0..1
            float sharpAngle = 40f + 30f * urgency;   // 40°..70°

            if (leftBlocked && !rightBlocked) return sharpAngle;
            if (rightBlocked && !leftBlocked) return -sharpAngle;
            if (leftBlocked && rightBlocked) return 0f;

            double leftClearance = Math.Min(
                sensors.Left * 0.7 + sensors.FrontLeft * 0.3,
                sensors.FrontLeft * 1.15);
            double rightClearance = Math.Min(
                sensors.Right * 0.7 + sensors.FrontRight * 0.3,
                sensors.FrontRight * 1.15);

            if (rightClearance >= leftClearance)
                return sharpAngle;
            return -sharpAngle;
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