using GpuLog.Core;

namespace GpuLog.Core.Tests;

public class CounterTests
{
    [Fact]
    public void Parser_ReadsPidLuidAndEngine()
    {
        var ok = GpuCounterInstance.TryParse(
            "pid_1388_luid_0x00000000_0x00011372_phys_0_eng_8_engtype_Compute",
            out var parsed);

        Assert.True(ok);
        Assert.Equal(1388, parsed.Pid);
        Assert.Equal("0x00000000_0x00011372", parsed.Luid);
        Assert.Equal("Compute", parsed.EngineType);
    }

    [Fact]
    public void Parser_KeepsEngineSuffix()
    {
        var ok = GpuCounterInstance.TryParse(
            "pid_1388_luid_0x00000000_0x00011372_phys_0_eng_8_engtype_Compute_1",
            out var parsed);

        Assert.True(ok);
        Assert.Equal("Compute_1", parsed.EngineType);
        Assert.Equal(EngineClass.Compute, EngineClassInfo.Classify(parsed.EngineType));
    }

    [Fact]
    public void Parser_ReadsMemoryInstanceWithoutEngine()
    {
        var ok = GpuCounterInstance.TryParse("pid_9_luid_0x00000000_0x00000001_phys_0", out var parsed);

        Assert.True(ok);
        Assert.Equal(9, parsed.Pid);
        Assert.Null(parsed.EngineType);
    }

    [Fact]
    public void Parser_RejectsMissingPid()
    {
        Assert.False(GpuCounterInstance.TryParse("luid_0x00000000_0x00000001_phys_0", out _));
        Assert.False(GpuCounterInstance.TryParse("pid_xx_luid_0x1_0x2", out _));
        Assert.False(GpuCounterInstance.TryParse("", out _));
    }

    [Theory]
    [InlineData("Compute_0", EngineClass.Compute)]
    [InlineData("3D", EngineClass.ThreeD)]
    [InlineData("Graphics", EngineClass.ThreeD)]
    [InlineData("VideoDecode", EngineClass.Video)]
    [InlineData("VideoEncode", EngineClass.Video)]
    [InlineData("Copy", EngineClass.Copy)]
    [InlineData("GDI", EngineClass.Other)]
    public void Classify_MapsEngineFamilies(string engine, EngineClass expected) =>
        Assert.Equal(expected, EngineClassInfo.Classify(engine));

    [Fact]
    public void Aggregate_SumsSameClassAndUsesMaxAsHeadline()
    {
        var snapshots = SampleAggregator.Aggregate(
            [
                new EngineReading(4, "0x00000000_0x0000000A", "Compute_0", 40),
                new EngineReading(4, "0x00000000_0x0000000A", "Compute_1", 50),
                new EngineReading(4, "0x00000000_0x0000000A", "3D", 10)
            ],
            [],
            null);

        var snapshot = Assert.Single(snapshots);
        Assert.Equal(90, snapshot.Compute);
        Assert.Equal(10, snapshot.ThreeD);
        Assert.Equal(90, snapshot.GpuMax);
        Assert.Equal("Compute", snapshot.Busiest);
    }

    [Fact]
    public void Aggregate_DoesNotAddDifferentClassesTogether()
    {
        var snapshots = SampleAggregator.Aggregate(
            [
                new EngineReading(4, "0x00000000_0x0000000A", "3D", 40),
                new EngineReading(4, "0x00000000_0x0000000A", "Copy", 30),
                new EngineReading(4, "0x00000000_0x0000000A", "VideoDecode", 20)
            ],
            [],
            null);

        var snapshot = Assert.Single(snapshots);
        Assert.Equal(40, snapshot.GpuMax);
        Assert.Equal("3D", snapshot.Busiest);
    }

    [Fact]
    public void Aggregate_CapsClassAt100()
    {
        var snapshots = SampleAggregator.Aggregate(
            [
                new EngineReading(4, "0x1", "Compute_0", 60),
                new EngineReading(4, "0x1", "Compute_1", 60)
            ],
            [],
            null);

        Assert.Equal(100, Assert.Single(snapshots).Compute);
    }

    [Fact]
    public void Aggregate_SumsMemoryAndPicksBusiestAdapter()
    {
        var names = new Dictionary<string, string>
        {
            ["0x00000000_0x0000000A"] = "NVIDIA GeForce",
            ["0x00000000_0x0000000B"] = "Intel Graphics"
        };
        var snapshots = SampleAggregator.Aggregate(
            [
                new EngineReading(7, "0x00000000_0x0000000A", "Compute", 80),
                new EngineReading(7, "0x00000000_0x0000000B", "3D", 15)
            ],
            [
                new MemoryReading(7, "0x00000000_0x0000000A", 100, 5),
                new MemoryReading(7, "0x00000000_0x0000000B", 50, 7)
            ],
            names);

        var snapshot = Assert.Single(snapshots);
        Assert.Equal("NVIDIA GeForce", snapshot.AdapterName);
        Assert.Equal(150, snapshot.DedicatedBytes);
        Assert.Equal(12, snapshot.SharedBytes);
    }

    [Fact]
    public void Aggregate_IgnoresNonPositiveUtilization()
    {
        var snapshots = SampleAggregator.Aggregate(
            [
                new EngineReading(1, "0x1", "3D", 0),
                new EngineReading(1, "0x1", "Copy", double.NaN),
                new EngineReading(2, "0x1", "3D", -5)
            ],
            [new MemoryReading(1, "0x1", 10, 10)],
            null);

        Assert.Empty(snapshots);
    }
}
