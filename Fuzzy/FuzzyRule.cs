using System.Collections.Generic;

namespace TrackSim.Fuzzy;

/// <summary>
/// Правило вывода нечёткой логики (стиль Мамдани).
/// Условие (антецедент) вычисляет силу срабатывания α по уже фаззифицированным входам.
/// Выход (консеквент) задаёт целевую переменную и целевое нечёткое множество.
/// </summary>
public sealed class FuzzyRule
{
    public string Description { get; }
    public Func<Dictionary<string, Dictionary<string, double>>, double> Antecedent { get; }
    public string ConsequentVariable { get; }
    public string ConsequentSet { get; }

    public FuzzyRule(
        string description,
        Func<Dictionary<string, Dictionary<string, double>>, double> antecedent,
        string consequentVariable,
        string consequentSet)
    {
        Description = description;
        Antecedent = antecedent;
        ConsequentVariable = consequentVariable;
        ConsequentSet = consequentSet;
    }

    /// <summary>
    /// Нечёткая конъюнкция (AND): минимум.
    /// </summary>
    public static double And(params double[] values) => values.Min();

    /// <summary>
    /// Нечёткая дизъюнкция (OR): максимум.
    /// </summary>
    public static double Or(params double[] values) => values.Max();
}
