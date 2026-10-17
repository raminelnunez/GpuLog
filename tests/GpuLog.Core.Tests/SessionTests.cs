using GpuLog.Core;

namespace GpuLog.Core.Tests;

public class SessionTests
{
    [Fact]
    public void Session_OpensAtNoiseFloorAndStoresThatSample()
    {
        var tracker = new SessionTracker();
        var quiet = tracker.Apply(At(0), [Snap(1, compute: 2.9)]);
        var open = tracker.Apply(At(1), [Snap(1, compute: 3)]);

        Assert.Empty(quiet.Samples);
        Assert.Empty(quiet.Changes);
        var started = Assert.IsType<SessionStarted>(Assert.Single(open.Changes));
        Assert.Equal(1, started.Stats.SampleCount);
        Assert.Equal(At(1), started.Stats.StartedAt);
        Assert.Single(open.Samples);
    }

    [Fact]
    public void Session_StaysOpenThroughTwoQuietSamples()
    {
        var tracker = new SessionTracker();
        tracker.Apply(At(0), [Snap(4, compute: 10)]);
        tracker.Apply(At(1), []);
        tracker.Apply(At(2), []);
        var back = tracker.Apply(At(3), [Snap(4, threeD: 30)]);

        var updated = Assert.IsType<SessionUpdated>(Assert.Single(back.Changes));
        Assert.Equal(At(0), updated.Stats.StartedAt);
        Assert.Equal(2, updated.Stats.SampleCount);
        Assert.Equal(20, updated.Stats.AverageGpu);
        Assert.Equal("3D", updated.Stats.Busiest);
    }

    [Fact]
    public void Session_ClosesOnThirdQuietSample()
    {
        var tracker = new SessionTracker();
        tracker.Apply(At(0), [Snap(4, compute: 80)]);
        tracker.Apply(At(1), [Snap(4, compute: 1)]);
        tracker.Apply(At(2), []);
        var closed = tracker.Apply(At(3), []);

        var change = Assert.IsType<SessionClosed>(Assert.Single(closed.Changes));
        Assert.Equal(At(3), change.EndedAt);
        Assert.Equal(1, change.Stats.SampleCount);
        Assert.Equal(80, change.Stats.PeakCompute);
        Assert.Empty(closed.Samples);

        var later = tracker.Apply(At(4), [Snap(4, compute: 90)]);
        Assert.IsType<SessionStarted>(Assert.Single(later.Changes));
    }

    [Fact]
    public void BelowNoiseSampleIsNotStoredWhileSessionIsOpen()
    {
        var tracker = new SessionTracker();
        tracker.Apply(At(0), [Snap(4, compute: 10)]);
        var dip = tracker.Apply(At(1), [Snap(4, compute: 1)]);

        Assert.Empty(dip.Samples);
        Assert.Empty(dip.Changes);
    }

    private static DateTimeOffset At(int seconds) =>
        DateTimeOffset.UnixEpoch.AddSeconds(seconds);

    private static ProcessGpuSnapshot Snap(int pid, double compute = 0, double threeD = 0) =>
        new(pid, "0x1", "GPU", compute, threeD, 0, 0, 0, 0, 0);
}
