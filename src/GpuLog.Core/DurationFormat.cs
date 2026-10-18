using System.Globalization;

namespace GpuLog.Core;

public static class DurationFormat
{
    public static string Format(TimeSpan duration)
    {
        if (duration < TimeSpan.FromMinutes(1))
            return "less than a minute";

        var hours = (int)duration.TotalHours;
        var minutes = duration.Minutes;
        if (hours > 0 && minutes > 0)
            return $"{hours} {Noun(hours, "hour")} {minutes} {Noun(minutes, "minute")}";
        if (hours > 0)
            return $"{hours} {Noun(hours, "hour")}";
        return $"{minutes} {Noun(minutes, "minute")}";
    }

    public static string Percent(double value) =>
        value.ToString("0.#", CultureInfo.InvariantCulture) + "%";

    private static string Noun(int count, string word) => count == 1 ? word : word + "s";
}

public static class ByteFormat
{
    public static string Format(long bytes)
    {
        if (bytes < 1024)
            return $"{bytes.ToString(CultureInfo.InvariantCulture)} B";

        double value = bytes;
        string[] units = ["KB", "MB", "GB", "TB"];
        var unit = -1;
        do
        {
            value /= 1024;
            unit++;
        }
        while (value >= 1024 && unit < units.Length - 1);

        return $"{value.ToString("0.#", CultureInfo.InvariantCulture)} {units[unit]}";
    }
}
