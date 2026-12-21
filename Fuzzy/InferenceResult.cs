using System.Collections.Generic;

namespace TrackSim.Fuzzy;

/// <summary>
/// Результат вывода ядра.
/// CrispOutputs — итоговые числа после дефаззификации.
/// DebugProfiles — нечёткие профили выходов (y, μ(y)) для будущей визуализации.
/// FuzzifiedInputs — промежуточные степени принадлежности входов (для отладки).
/// </summary>
public sealed class InferenceResult
{
    public Dictionary<string, double> CrispOutputs { get; }
    public Dictionary<string, List<(double Y, double Mu)>> DebugProfiles { get; }
    public Dictionary<string, Dictionary<string, double>> FuzzifiedInputs { get; }

    public InferenceResult(
        Dictionary<string, double> crispOutputs,
        Dictionary<string, List<(double Y, double Mu)>> debugProfiles,
        Dictionary<string, Dictionary<string, double>> fuzzifiedInputs)
    {
        CrispOutputs = crispOutputs;
        DebugProfiles = debugProfiles;
        FuzzifiedInputs = fuzzifiedInputs;
    }
}
