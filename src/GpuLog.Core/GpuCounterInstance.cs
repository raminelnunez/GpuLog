namespace GpuLog.Core;

/// <summary>
/// A Windows GPU counter instance such as
/// pid_1388_luid_0x00000000_0x00011372_phys_0_eng_8_engtype_Compute_1.
/// </summary>
public readonly record struct GpuCounterInstance(int Pid, string Luid, string? EngineType)
{
    public static bool TryParse(string instance, out GpuCounterInstance parsed)
    {
        parsed = default;
        if (string.IsNullOrWhiteSpace(instance))
            return false;

        var parts = instance.Split('_');
        int? pid = null;
        string? luid = null;
        string? engine = null;

        for (var i = 0; i < parts.Length; i++)
        {
            switch (parts[i])
            {
                case "pid" when i + 1 < parts.Length && int.TryParse(parts[i + 1], out var value):
                    pid = value;
                    i++;
                    break;
                case "luid" when i + 2 < parts.Length:
                    luid = parts[i + 1] + "_" + parts[i + 2];
                    i += 2;
                    break;
                case "engtype" when i + 1 < parts.Length:
                    engine = string.Join('_', parts[(i + 1)..]);
                    i = parts.Length;
                    break;
            }
        }

        if (pid is null)
            return false;

        parsed = new GpuCounterInstance(pid.Value, luid ?? "", engine);
        return true;
    }
}
