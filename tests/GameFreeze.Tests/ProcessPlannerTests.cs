using GameFreeze.Core.Models;
using GameFreeze.Core.Native;
using GameFreeze.Core.Services;

namespace GameFreeze.Tests;

public class ProcessPlannerTests
{
    [Fact]
    public void ShouldBoostSeparatesHardFreezeAndSoftThrottleTargetsSafely()
    {
        var running = new List<ProcessSnapshot>
        {
            new(100, "robloxplayerbeta", 500_000_000, 100),
            new(200, "chrome", 400_000_000, 200),
            new(201, "chrome", 150_000_000, 201),
            new(250, "discord", 220_000_000, 250),
            new(300, "msedge", 300_000_000, 300),
            new(400, "winws", 10_000_000, 400)
        };

        var alreadyFrozen = new Dictionary<int, FrozenEntry>
        {
            [200] = new(200, "chrome", 200, 381.5, 50.0)
        };
        var alreadyThrottled = new Dictionary<int, ThrottledEntry>();

        var freezeTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "chrome", "msedge", "winws" };
        var softTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "discord", "chrome" };
        var games = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "robloxplayerbeta" };
        var whitelist = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "msedge" };

        var plan = ProcessPlanner.BuildPlan(
            shouldBoostOrFreeze: true,
            running,
            alreadyFrozen,
            alreadyThrottled,
            freezeTargets,
            softTargets,
            games,
            whitelist,
            selfPid: 9999,
            foregroundPid: 100);

        Assert.Single(plan.ToSuspend);
        Assert.Equal(201, plan.ToSuspend[0].Pid);
        Assert.Single(plan.ToSoftThrottle);
        Assert.Equal(250, plan.ToSoftThrottle[0].Pid);
        Assert.Empty(plan.ToResume);
        Assert.Empty(plan.ToUnthrottle);
    }

    [Fact]
    public void ShouldBoostFalseSchedulesAllFrozenAndThrottledForRestore()
    {
        var frozen = new Dictionary<int, FrozenEntry>
        {
            [200] = new(200, "chrome", 200, 381.5, 50.0)
        };
        var throttled = new Dictionary<int, ThrottledEntry>
        {
            [250] = new(250, "discord", 250, 0x20, 210.0, 20.0)
        };

        var plan = ProcessPlanner.BuildPlan(
            shouldBoostOrFreeze: false,
            running: [],
            currentlyFrozen: frozen,
            currentlyThrottled: throttled,
            freezeTargets: new HashSet<string>(),
            softThrottleTargets: new HashSet<string>(),
            gameNames: new HashSet<string>(),
            whitelistNames: new HashSet<string>(),
            selfPid: 9999,
            foregroundPid: null);

        Assert.Empty(plan.ToSuspend);
        Assert.Empty(plan.ToSoftThrottle);
        Assert.Single(plan.ToResume);
        Assert.Single(plan.ToUnthrottle);
    }

    [Fact]
    public void PreviouslyFrozenProcessAddedToWhitelistIsResumedEvenWhileFreezing()
    {
        var running = new List<ProcessSnapshot>
        {
            new(200, "chrome", 400_000_000, 200),
            new(300, "discord", 200_000_000, 300)
        };
        var frozen = new Dictionary<int, FrozenEntry>
        {
            [300] = new(300, "discord", 300, 190.0, 10.0)
        };
        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "chrome", "discord" };
        var whitelist = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "discord" };

        var plan = ProcessPlanner.BuildPlan(
            shouldBoostOrFreeze: true,
            running,
            frozen,
            new Dictionary<int, ThrottledEntry>(),
            targets,
            new HashSet<string>(),
            new HashSet<string>(),
            whitelist,
            selfPid: 9999,
            foregroundPid: null);

        Assert.Single(plan.ToSuspend);
        Assert.Equal(200, plan.ToSuspend[0].Pid);
        Assert.Single(plan.ToResume);
        Assert.Equal(300, plan.ToResume[0].Pid);
    }
}
