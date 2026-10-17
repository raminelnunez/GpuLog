using GpuLog.Core;

namespace GpuLog.Core.Tests;

public class SummaryTests
{
    private static readonly WatchSettings Settings = new();

    [Fact]
    public void Summary_ComputeSentence()
    {
        var report = SuspicionSummary.Describe(
            [new SustainedUse("xmrig.exe", @"C:\Temp\xmrig.exe", EngineClass.Compute, 90, TimeSpan.FromMinutes(10))],
            Settings);

        Assert.Equal(SuspicionKind.Compute, report.Kind);
        Assert.Equal(
            @"xmrig.exe has held GPU Compute at about 90% for 10 minutes. Mining usually looks like sustained Compute. The program is C:\Temp\xmrig.exe.",
            report.Text);
    }

    [Fact]
    public void Summary_GraphicsSentenceWhenComputeDoesNotQualify()
    {
        var report = SuspicionSummary.Describe(
            [
                new SustainedUse("short.exe", @"C:\short.exe", EngineClass.Compute, 99, TimeSpan.FromMinutes(1)),
                new SustainedUse("game.exe", @"D:\Games\game.exe", EngineClass.ThreeD, 92, TimeSpan.FromMinutes(10))
            ],
            Settings);

        Assert.Equal(SuspicionKind.Graphics, report.Kind);
        Assert.Equal(
            @"game.exe has been using 3D graphics heavily for 10 minutes, around 92%. Games do this. Mining sometimes does too. The program is D:\Games\game.exe.",
            report.Text);
    }

    [Fact]
    public void Summary_QuietSentence()
    {
        var report = SuspicionSummary.Describe([], Settings);

        Assert.Equal(SuspicionKind.Quiet, report.Kind);
        Assert.Equal("No program has held the GPU that hard.", report.Text);
    }

    [Fact]
    public void Summary_PrefersTheLongerComputeHold()
    {
        var report = SuspicionSummary.Describe(
            [
                new SustainedUse("brief.exe", @"C:\brief.exe", EngineClass.Compute, 99, TimeSpan.FromMinutes(10)),
                new SustainedUse("long.exe", @"C:\long.exe", EngineClass.Compute, 80, TimeSpan.FromMinutes(30)),
                new SustainedUse("game.exe", @"D:\game.exe", EngineClass.ThreeD, 99, TimeSpan.FromHours(3))
            ],
            Settings);

        Assert.Contains("long.exe", report.Text, StringComparison.Ordinal);
        Assert.Equal(SuspicionKind.Compute, report.Kind);
    }

    [Fact]
    public void Summary_SaysWhenThePathIsMissing()
    {
        var report = SuspicionSummary.Describe(
            [new SustainedUse("pid 4", null, EngineClass.Compute, 80, TimeSpan.FromMinutes(12))],
            Settings);

        Assert.EndsWith("The program path is not available.", report.Text);
    }

    [Theory]
    [InlineData(30, "less than a minute")]
    [InlineData(60, "1 minute")]
    [InlineData(120, "2 minutes")]
    [InlineData(3600, "1 hour")]
    [InlineData(7200, "2 hours")]
    [InlineData(3660, "1 hour 1 minute")]
    [InlineData(11520, "3 hours 12 minutes")]
    public void DurationFormat_UsesPlainLanguage(int seconds, string expected) =>
        Assert.Equal(expected, DurationFormat.Format(TimeSpan.FromSeconds(seconds)));

    [Theory]
    [InlineData(512, "512 B")]
    [InlineData(1024, "1 KB")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(1048576, "1 MB")]
    public void ByteFormat_UsesUnits(long bytes, string expected) =>
        Assert.Equal(expected, ByteFormat.Format(bytes));
}
