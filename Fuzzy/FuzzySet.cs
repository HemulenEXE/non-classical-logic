namespace TrackSim.Fuzzy;

/// <summary>
/// Делегат функции принадлежности: принимает хрустящее значение, возвращает степень 0..1.
/// </summary>
public delegate double MembershipFunction(double x);

/// <summary>
/// Одно нечёткое множество: имя, функция принадлежности и диапазон вселенной дискурса.
/// </summary>
public sealed class FuzzySet
{
    public string Name { get; }
    public MembershipFunction Function { get; }
    public double Min { get; }
    public double Max { get; }

    public FuzzySet(string name, MembershipFunction function, double min, double max)
    {
        Name = name;
        Function = function;
        Min = min;
        Max = max;
    }

    /// <summary>
    /// Степень принадлежности значения x этому множеству.
    /// </summary>
    public double Degree(double x) => Function(x);

    /// <summary>
    /// Создать трапецеидальное множество.
    /// </summary>
    public static FuzzySet Trapezoid(string name, double a, double b, double c, double d, double min, double max) =>
        new(name, x => MembershipFunctions.Trapezoid(x, a, b, c, d), min, max);
}
