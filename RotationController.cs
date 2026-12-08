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

            public TrapezoidFunction(
                float a, float b, float c, float d)
            {
                if (!(a <= b && b <= c && c <= d))
                    throw new ArgumentException(
                        "Некорректные параметры трапеции");

                this.a = a;
                this.b = b;
                this.c = c;
                this.d = d;
            }

            // Вычисление степени принадлежности
            public float Calculate(float x)
            {
                if (float.IsNaN(x) || float.IsInfinity(x))
                    throw new ArgumentException(
                        "Некорректное значение датчика");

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
        //Функции принадлежности поворотов
        private struct RotateFunctions
        {
            public TrapezoidFunction SharpLeft; //Резко влево
            public TrapezoidFunction Left;
            public TrapezoidFunction Straight; //прямо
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
        //результат принадлежности к мн-вам поворотов после применения правил
        private struct FuzzySteering
        {
            public float SharpLeft;
            public float Left;
            public float Straight;
            public float Right;
            public float SharpRight;
        }
        private readonly DistanceFunctions distanceFunctions =
            new DistanceFunctions();

        /// <summary>
        /// Главный метод, который возвращает результат работы всего контроллера
        /// </summary>
        /// <param name="sensors"></param>
        /// <returns></returns>
        public float Calculate(SensorData sensors)
        {
            SensorsFuzzyDistance fuzzySensors =
                Fuzzification(sensors);

            // Здесь далее будет механизм логического вывода

            return 0f;
        }
        // Фаззификация всех датчиков
        private SensorsFuzzyDistance Fuzzification(
            SensorData sensors)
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

    }
}
