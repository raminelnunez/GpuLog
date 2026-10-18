namespace GpuLog.Core;

public static class SuspicionKind
{
    public const string Quiet = "quiet";
    public const string Compute = "compute";
    public const string Graphics = "graphics";
}

public sealed record SustainedUse(string Name, string? Path, EngineClass Engine, double Percent, TimeSpan Duration);

public sealed record SuspicionReport(string Text, string Kind);

public static class SuspicionSummary
{
    public static SuspicionReport Describe(IReadOnlyList<SustainedUse> uses, WatchSettings settings)
    {
        var flag = TimeSpan.FromMinutes(settings.FlagMinutes);
        var compute = Pick(uses, EngineClass.Compute, settings.FlagGpuPercent, flag);
        if (compute is not null)
        {
            return new SuspicionReport(
                $"{compute.Name} has held GPU Compute at about {Rounded(compute.Percent)}% for {DurationFormat.Format(compute.Duration)}. Mining usually looks like sustained Compute. {PathSentence(compute.Path)}",
                SuspicionKind.Compute);
        }

        var graphics = Pick(uses, EngineClass.ThreeD, settings.FlagGpuPercent, flag);
        if (graphics is not null)
        {
            return new SuspicionReport(
                $"{graphics.Name} has been using 3D graphics heavily for {DurationFormat.Format(graphics.Duration)}, around {Rounded(graphics.Percent)}%. Games do this. Mining sometimes does too. {PathSentence(graphics.Path)}",
                SuspicionKind.Graphics);
        }

        return new SuspicionReport("No program has held the GPU that hard.", SuspicionKind.Quiet);
    }

    private static SustainedUse? Pick(
        IReadOnlyList<SustainedUse> uses,
        EngineClass engine,
        double percent,
        TimeSpan duration) =>
        uses
            .Where(use => use.Engine == engine && use.Percent >= percent && use.Duration >= duration)
            .OrderByDescending(use => use.Duration)
            .ThenByDescending(use => use.Percent)
            .FirstOrDefault();

    private static string PathSentence(string? path) =>
        string.IsNullOrWhiteSpace(path)
            ? "The program path is not available."
            : $"The program is {path}.";

    private static string Rounded(double percent) =>
        Math.Round(percent).ToString(System.Globalization.CultureInfo.InvariantCulture);
}
