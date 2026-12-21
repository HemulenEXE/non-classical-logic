using NUnit.Framework;
using TrackSim.Fuzzy;

namespace TrackSim.Tests;

public class FuzzyCoreTests
{
    #region Трапецеидальная функция принадлежности

    [Test]
    public void Trapezoid_FullMembershipOnPlateau()
    {
        Assert.That(MembershipFunctions.Trapezoid(0.3, 0, 0.2, 0.4, 0.6), Is.EqualTo(1.0));
        Assert.That(MembershipFunctions.Trapezoid(0.2, 0, 0.2, 0.4, 0.6), Is.EqualTo(1.0));
        Assert.That(MembershipFunctions.Trapezoid(0.4, 0, 0.2, 0.4, 0.6), Is.EqualTo(1.0));
    }

    [Test]
    public void Trapezoid_ZeroOutsideBounds()
    {
        Assert.That(MembershipFunctions.Trapezoid(-0.1, 0, 0.2, 0.4, 0.6), Is.EqualTo(0.0));
        Assert.That(MembershipFunctions.Trapezoid(0.7, 0, 0.2, 0.4, 0.6), Is.EqualTo(0.0));
    }

    [Test]
    public void Trapezoid_LinearRiseAndFall()
    {
        Assert.That(MembershipFunctions.Trapezoid(0.1, 0, 0.2, 0.4, 0.6), Is.EqualTo(0.5).Within(0.001));
        Assert.That(MembershipFunctions.Trapezoid(0.5, 0, 0.2, 0.4, 0.6), Is.EqualTo(0.5).Within(0.001));
    }

    [Test]
    public void Trapezoid_DegenerateLeftEdge_ReturnsOneAtStart()
    {
        Assert.That(MembershipFunctions.Trapezoid(0.0, 0, 0, 0.2, 0.4), Is.EqualTo(1.0));
        Assert.That(MembershipFunctions.Trapezoid(0.1, 0, 0, 0.2, 0.4), Is.EqualTo(1.0));
    }

    [Test]
    public void Trapezoid_DegenerateRightEdge_ReturnsOneAtEnd()
    {
        Assert.That(MembershipFunctions.Trapezoid(1.0, 0.6, 0.8, 1, 1), Is.EqualTo(1.0));
        Assert.That(MembershipFunctions.Trapezoid(0.9, 0.6, 0.8, 1, 1), Is.EqualTo(1.0));
    }

    #endregion

    #region Лингвистическая переменная и разбиение единицы

    [Test]
    public void LinguisticVariable_SumOfDegrees_EqualsOne_ForPartition()
    {
        var distance = new LinguisticVariable("Distance", 0, 1);
        distance.AddSet("VeryClose", x => MembershipFunctions.Trapezoid(x, 0, 0, 0.10, 0.20));
        distance.AddSet("Close",     x => MembershipFunctions.Trapezoid(x, 0.10, 0.20, 0.35, 0.50));
        distance.AddSet("Medium",    x => MembershipFunctions.Trapezoid(x, 0.35, 0.50, 0.70, 0.85));
        distance.AddSet("Far",       x => MembershipFunctions.Trapezoid(x, 0.70, 0.85, 1, 1));

        foreach (var x in new[] { 0.0, 0.05, 0.15, 0.30, 0.45, 0.60, 0.75, 0.90, 1.0 })
        {
            var sum = distance.SumOfDegrees(x);
            Assert.That(sum, Is.EqualTo(1.0).Within(0.001));
        }
    }

    [Test]
    public void LinguisticVariable_Fuzzify_ReturnsDegreesForAllSets()
    {
        var speed = new LinguisticVariable("Speed", 0, 1);
        speed.AddSet("Slow",  x => MembershipFunctions.Trapezoid(x, 0, 0, 0.30, 0.50));
        speed.AddSet("Fast",  x => MembershipFunctions.Trapezoid(x, 0.40, 0.60, 1, 1));

        var degrees = speed.Fuzzify(0.45);
        Assert.That(degrees.Count, Is.EqualTo(2));
        Assert.That(degrees.ContainsKey("Slow"), Is.True);
        Assert.That(degrees.ContainsKey("Fast"), Is.True);
        Assert.That(degrees["Slow"], Is.GreaterThanOrEqualTo(0));
        Assert.That(degrees["Fast"], Is.GreaterThanOrEqualTo(0));
    }

    #endregion

    #region Логические операции правил

    [Test]
    public void FuzzyRule_And_ReturnsMinimum()
    {
        Assert.That(FuzzyRule.And(0.3, 0.8, 0.5), Is.EqualTo(0.3));
        Assert.That(FuzzyRule.And(0.0, 1.0), Is.EqualTo(0.0));
    }

    [Test]
    public void FuzzyRule_Or_ReturnsMaximum()
    {
        Assert.That(FuzzyRule.Or(0.3, 0.8, 0.5), Is.EqualTo(0.8));
        Assert.That(FuzzyRule.Or(0.0, 1.0), Is.EqualTo(1.0));
    }

    #endregion

    #region Двигатель вывода

    private static InferenceEngine BuildSpeedEngine()
    {
        var engine = new InferenceEngine();

        var distance = new LinguisticVariable("FrontDistance", 0, 1);
        distance.AddSet("VeryClose", x => MembershipFunctions.Trapezoid(x, 0, 0, 0.10, 0.20));
        distance.AddSet("Close",     x => MembershipFunctions.Trapezoid(x, 0.10, 0.20, 0.35, 0.50));
        distance.AddSet("Medium",    x => MembershipFunctions.Trapezoid(x, 0.35, 0.50, 0.70, 0.85));
        distance.AddSet("Far",       x => MembershipFunctions.Trapezoid(x, 0.70, 0.85, 1, 1));

        var speed = new LinguisticVariable("CurrentSpeed", 0, 1);
        speed.AddSet("Slow",  x => MembershipFunctions.Trapezoid(x, 0, 0, 0.30, 0.50));
        speed.AddSet("Fast",  x => MembershipFunctions.Trapezoid(x, 0.40, 0.60, 1, 1));

        var target = new LinguisticVariable("TargetSpeed", 0, 1);
        target.AddSet("Stop",      x => MembershipFunctions.Trapezoid(x, 0, 0, 0.05, 0.15));
        target.AddSet("Slow",      x => MembershipFunctions.Trapezoid(x, 0.10, 0.20, 0.35, 0.45));
        target.AddSet("Medium",    x => MembershipFunctions.Trapezoid(x, 0.35, 0.50, 0.65, 0.75));
        target.AddSet("Fast",      x => MembershipFunctions.Trapezoid(x, 0.60, 0.75, 0.90, 1.0));
        target.AddSet("VeryFast",  x => MembershipFunctions.Trapezoid(x, 0.85, 0.95, 1, 1));

        engine.RegisterInput(distance);
        engine.RegisterInput(speed);
        engine.RegisterOutput(target);

        engine.AddRule(new FuzzyRule(
            "Если очень близко, то стоп",
            inputs => inputs["FrontDistance"]["VeryClose"],
            "TargetSpeed", "Stop"));

        engine.AddRule(new FuzzyRule(
            "Если близко, то медленно",
            inputs => inputs["FrontDistance"]["Close"],
            "TargetSpeed", "Slow"));

        engine.AddRule(new FuzzyRule(
            "Если средне и текущая быстро, то средне",
            inputs => FuzzyRule.And(
                inputs["FrontDistance"]["Medium"],
                inputs["CurrentSpeed"]["Fast"]),
            "TargetSpeed", "Medium"));

        engine.AddRule(new FuzzyRule(
            "Если средне и текущая медленно, то быстро",
            inputs => FuzzyRule.And(
                inputs["FrontDistance"]["Medium"],
                inputs["CurrentSpeed"]["Slow"]),
            "TargetSpeed", "Fast"));

        engine.AddRule(new FuzzyRule(
            "Если далеко, то очень быстро",
            inputs => inputs["FrontDistance"]["Far"],
            "TargetSpeed", "VeryFast"));

        return engine;
    }

    [Test]
    public void InferenceEngine_ExtremeCloseDistance_ResultsInNearZeroSpeed()
    {
        var engine = BuildSpeedEngine();
        var result = engine.Infer(new Dictionary<string, double>
        {
            ["FrontDistance"] = 0.0,
            ["CurrentSpeed"] = 1.0
        });
        Assert.That(result.CrispOutputs["TargetSpeed"], Is.LessThan(0.2));
    }

    [Test]
    public void InferenceEngine_ExtremeFarDistance_ResultsInNearMaxSpeed()
    {
        var engine = BuildSpeedEngine();
        var result = engine.Infer(new Dictionary<string, double>
        {
            ["FrontDistance"] = 1.0,
            ["CurrentSpeed"] = 0.0
        });
        Assert.That(result.CrispOutputs["TargetSpeed"], Is.GreaterThan(0.8));
    }

    [Test]
    public void InferenceEngine_DebugProfiles_ArePopulated()
    {
        var engine = BuildSpeedEngine();
        var result = engine.Infer(new Dictionary<string, double>
        {
            ["FrontDistance"] = 0.5,
            ["CurrentSpeed"] = 0.5
        });
        Assert.That(result.DebugProfiles.ContainsKey("TargetSpeed"), Is.True);
        var profile = result.DebugProfiles["TargetSpeed"];
        Assert.That(profile.Count, Is.GreaterThan(0));
        foreach (var p in profile)
        {
            Assert.That(p.Mu, Is.GreaterThanOrEqualTo(0.0));
            Assert.That(p.Mu, Is.LessThanOrEqualTo(1.0));
        }
    }

    [Test]
    public void InferenceEngine_FuzzifiedInputs_AreReturnedForDebug()
    {
        var engine = BuildSpeedEngine();
        var result = engine.Infer(new Dictionary<string, double>
        {
            ["FrontDistance"] = 0.3,
            ["CurrentSpeed"] = 0.8
        });
        Assert.That(result.FuzzifiedInputs.ContainsKey("FrontDistance"), Is.True);
        Assert.That(result.FuzzifiedInputs.ContainsKey("CurrentSpeed"), Is.True);
        Assert.That(result.FuzzifiedInputs["FrontDistance"].ContainsKey("Close"), Is.True);
        Assert.That(result.FuzzifiedInputs["CurrentSpeed"].ContainsKey("Fast"), Is.True);
    }

    [Test]
    public void InferenceEngine_FiveSeparateSensors_CanBeUsedInOneRule()
    {
        var engine = new InferenceEngine();

        var left = new LinguisticVariable("LeftDistance", 0, 1);
        left.AddSet("Close", x => MembershipFunctions.Trapezoid(x, 0, 0, 0.2, 0.4));
        var right = new LinguisticVariable("RightDistance", 0, 1);
        right.AddSet("Close", x => MembershipFunctions.Trapezoid(x, 0, 0, 0.2, 0.4));
        var target = new LinguisticVariable("TargetAngle", -180, 180);
        target.AddSet("TurnRight", x => MembershipFunctions.Trapezoid(x, -180, -180, -90, 0));

        engine.RegisterInput(left);
        engine.RegisterInput(right);
        engine.RegisterOutput(target);

        engine.AddRule(new FuzzyRule(
            "Если близко слева и близко справа, то поворот вправо",
            inputs => FuzzyRule.And(
                inputs["LeftDistance"]["Close"],
                inputs["RightDistance"]["Close"]),
            "TargetAngle", "TurnRight"));

        var result = engine.Infer(new Dictionary<string, double>
        {
            ["LeftDistance"] = 0.1,
            ["RightDistance"] = 0.1
        });
        Assert.That(result.CrispOutputs["TargetAngle"], Is.LessThan(0));
    }

    [Test]
    public void InferenceEngine_MissingInput_DefaultsToMin()
    {
        var engine = new InferenceEngine();
        var dist = new LinguisticVariable("Distance", 0, 1);
        dist.AddSet("Near", x => MembershipFunctions.Trapezoid(x, 0, 0, 0.5, 1));
        var outVar = new LinguisticVariable("Out", 0, 1);
        outVar.AddSet("High", x => MembershipFunctions.Trapezoid(x, 0, 0.5, 1, 1));

        engine.RegisterInput(dist);
        engine.RegisterOutput(outVar);
        engine.AddRule(new FuzzyRule(
            "test",
            inputs => inputs["Distance"]["Near"],
            "Out", "High"));

        var result = engine.Infer(new Dictionary<string, double>());
        Assert.That(result.CrispOutputs["Out"], Is.GreaterThan(0.5));
    }

    #endregion
}