namespace TrackSim.Fuzzy;

/// <summary>
/// Функции принадлежности для нечётких множеств.
/// </summary>
public static class MembershipFunctions
{
    /// <summary>
    /// Трапецеидальная функция принадлежности.
    /// a — начало нарастания, b — конец нарастания (начало плато),
    /// c — конец плато (начало спада), d — конец спада.
    /// Если a == b или c == d, соответствующий участок вырождается в точку.
    /// </summary>
    public static double Trapezoid(double x, double a, double b, double c, double d)
    {
        if (x < a || x > d) return 0.0;
        if (x >= b && x <= c) return 1.0;

        if (x > a && x < b)
        {
            var denom = b - a;
            return denom > 1e-12 ? (x - a) / denom : 1.0;
        }

        if (x > c && x < d)
        {
            var denom = d - c;
            return denom > 1e-12 ? (d - x) / denom : 1.0;
        }

        return 0.0;
    }

    /// <summary>
    /// Треугольная функция принадлежности (частный случай трапеции с b == c).
    /// </summary>
    public static double Triangle(double x, double a, double b, double c) =>
        Trapezoid(x, a, b, b, c);
}
