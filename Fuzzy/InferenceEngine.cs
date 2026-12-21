using System.Collections.Generic;
using System.Linq;

namespace TrackSim.Fuzzy;

/// <summary>
/// Двигатель нечёткого вывода (Mamdani).
/// Фаззификация входов -> вычисление α по правилам -> отсечение (clipping)
/// выходовых функций на уровне α -> агрегация максимумом -> дефаззификация
/// centre of gravity по дискретной сумме.
/// </summary>
public sealed class InferenceEngine
{
    private readonly Dictionary<string, LinguisticVariable> _inputs = new();
    private readonly Dictionary<string, LinguisticVariable> _outputs = new();
    private readonly List<FuzzyRule> _rules = new();

    public IReadOnlyDictionary<string, LinguisticVariable> Inputs => _inputs;
    public IReadOnlyDictionary<string, LinguisticVariable> Outputs => _outputs;
    public IReadOnlyList<FuzzyRule> Rules => _rules;

    public void RegisterInput(LinguisticVariable variable) => _inputs[variable.Name] = variable;
    public void RegisterOutput(LinguisticVariable variable) => _outputs[variable.Name] = variable;
    public void AddRule(FuzzyRule rule) => _rules.Add(rule);

    /// <summary>
    /// Выполнить полный цикл нечёткого вывода.
    /// </summary>
    /// <param name="crispInputs">Хрустящие входы: имя переменной -> значение.</param>
    /// <param name="outputResolution">Разрешение дискретной сетки для поиска центра масс.</param>
    public InferenceResult Infer(Dictionary<string, double> crispInputs, int outputResolution = 200)
    {
        // 1. Фаззификация всех входов
        var fuzzified = new Dictionary<string, Dictionary<string, double>>();
        foreach (var (name, variable) in _inputs)
        {
            var value = crispInputs.TryGetValue(name, out var v) ? v : variable.Universe.Min;
            fuzzified[name] = variable.Fuzzify(value);
        }

        // 2. Для каждой выходной переменной: агрегация правил + дефаззификация
        var crispOutputs = new Dictionary<string, double>();
        var debugProfiles = new Dictionary<string, List<(double Y, double Mu)>>();

        foreach (var (outName, outputVar) in _outputs)
        {
            var (min, max) = outputVar.Universe;
            var step = (max - min) / outputResolution;
            var points = new List<(double Y, double Mu)>(outputResolution + 1);

            double sumMu = 0.0;
            double sumYMu = 0.0;

            for (var i = 0; i <= outputResolution; i++)
            {
                var y = min + i * step;
                var muMax = 0.0;

                foreach (var rule in _rules.Where(r => r.ConsequentVariable == outName))
                {
                    var alpha = rule.Antecedent(fuzzified);
                    var mu = outputVar.Sets[rule.ConsequentSet].Degree(y);
                    muMax = Math.Max(muMax, Math.Min(alpha, mu));
                }

                points.Add((y, muMax));
                sumMu += muMax;
                sumYMu += y * muMax;
            }

            var crisp = sumMu > 1e-12 ? sumYMu / sumMu : min;
            crispOutputs[outName] = crisp;
            debugProfiles[outName] = points;
        }

        return new InferenceResult(crispOutputs, debugProfiles, fuzzified);
    }
}
