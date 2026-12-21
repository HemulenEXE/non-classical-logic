using System.Collections.Generic;
using System.Linq;

namespace TrackSim.Fuzzy;

/// <summary>
/// Лингвистическая переменная: имя, вселенная дискурса и набор нечётких множеств.
/// </summary>
public sealed class LinguisticVariable
{
    public string Name { get; }
    public (double Min, double Max) Universe { get; }
    public Dictionary<string, FuzzySet> Sets { get; } = new();

    public LinguisticVariable(string name, double min, double max)
    {
        Name = name;
        Universe = (min, max);
    }

    public void AddSet(string name, MembershipFunction function) =>
        Sets[name] = new FuzzySet(name, function, Universe.Min, Universe.Max);

    /// <summary>
    /// Фаззификация: хрустящее значение -> степени принадлежности ко всем множествам переменной.
    /// </summary>
    public Dictionary<string, double> Fuzzify(double x)
    {
        var clamped = Math.Clamp(x, Universe.Min, Universe.Max);
        return Sets.ToDictionary(kv => kv.Key, kv => kv.Value.Degree(clamped));
    }

    /// <summary>
    /// Сумма степеней принадлежности по всем множествам переменной для заданного x.
    /// Для разбиения единицы должна быть равна 1.
    /// </summary>
    public double SumOfDegrees(double x)
    {
        var clamped = Math.Clamp(x, Universe.Min, Universe.Max);
        return Sets.Values.Sum(s => s.Degree(clamped));
    }
}
