namespace GpuLog.Core;

public enum EngineClass
{
    Compute = 0,
    ThreeD = 1,
    Video = 2,
    Copy = 3,
    Other = 4
}

public static class EngineClassInfo
{
    public static EngineClass Classify(string? engineType)
    {
        if (string.IsNullOrEmpty(engineType))
            return EngineClass.Other;

        var head = engineType.Split('_')[0];
        if (head.Equals("Compute", StringComparison.OrdinalIgnoreCase))
            return EngineClass.Compute;
        if (head.Equals("3D", StringComparison.OrdinalIgnoreCase)
            || head.Equals("Graphics", StringComparison.OrdinalIgnoreCase)
            || head.Equals("Render", StringComparison.OrdinalIgnoreCase))
            return EngineClass.ThreeD;
        if (head.StartsWith("Video", StringComparison.OrdinalIgnoreCase))
            return EngineClass.Video;
        if (head.Equals("Copy", StringComparison.OrdinalIgnoreCase))
            return EngineClass.Copy;
        return EngineClass.Other;
    }

    public static string DisplayName(EngineClass engine) => engine switch
    {
        EngineClass.Compute => "Compute",
        EngineClass.ThreeD => "3D",
        EngineClass.Video => "Video",
        EngineClass.Copy => "Copy",
        _ => "Other"
    };

    public static string Busiest(double compute, double threeD, double video, double copy, double other)
    {
        var bestName = DisplayName(EngineClass.Compute);
        var best = compute;
        Consider(DisplayName(EngineClass.ThreeD), threeD);
        Consider(DisplayName(EngineClass.Video), video);
        Consider(DisplayName(EngineClass.Copy), copy);
        Consider(DisplayName(EngineClass.Other), other);
        return bestName;

        void Consider(string name, double value)
        {
            if (value > best)
            {
                best = value;
                bestName = name;
            }
        }
    }
}
