using GameFreeze.Core.Models;
using GameFreeze.Core.Native;

namespace GameFreeze.Core.Services;

public sealed record FreezePlan(
    IReadOnlyList<ProcessSnapshot> ToSuspend,
    IReadOnlyList<FrozenEntry> ToResume,
    IReadOnlyList<ProcessSnapshot> ToSoftThrottle,
    IReadOnlyList<ThrottledEntry> ToUnthrottle);

public static class ProcessPlanner
{
    public static FreezePlan BuildPlan(
        bool shouldBoostOrFreeze,
        IReadOnlyList<ProcessSnapshot> running,
        IReadOnlyDictionary<int, FrozenEntry> currentlyFrozen,
        IReadOnlyDictionary<int, ThrottledEntry> currentlyThrottled,
        IReadOnlySet<string> freezeTargets,
        IReadOnlySet<string> softThrottleTargets,
        IReadOnlySet<string> gameNames,
        IReadOnlySet<string> whitelistNames,
        int selfPid,
        int? foregroundPid)
    {
        var runningByPid = running.ToDictionary(p => p.Pid);
        var toResume = new List<FrozenEntry>();
        var toSuspend = new List<ProcessSnapshot>();
        var toUnthrottle = new List<ThrottledEntry>();
        var toSoftThrottle = new List<ProcessSnapshot>();

        if (!shouldBoostOrFreeze)
        {
            toResume.AddRange(currentlyFrozen.Values);
            toUnthrottle.AddRange(currentlyThrottled.Values);
            return new FreezePlan(toSuspend, toResume, toSoftThrottle, toUnthrottle);
        }

        foreach (var entry in currentlyFrozen.Values)
        {
            if (!runningByPid.ContainsKey(entry.Pid)
                || !freezeTargets.Contains(entry.Name)
                || ProtectedProcesses.IsProtected(entry.Pid, entry.Name, selfPid, gameNames, whitelistNames)
                || (foregroundPid.HasValue && foregroundPid.Value == entry.Pid))
            {
                toResume.Add(entry);
            }
        }

        foreach (var entry in currentlyThrottled.Values)
        {
            // Never allow both frozen and soft-throttled simultaneously; hard freeze wins if selected.
            if (!runningByPid.ContainsKey(entry.Pid)
                || freezeTargets.Contains(entry.Name)
                || !softThrottleTargets.Contains(entry.Name)
                || ProtectedProcesses.IsProtected(entry.Pid, entry.Name, selfPid, gameNames, whitelistNames)
                || (foregroundPid.HasValue && foregroundPid.Value == entry.Pid))
            {
                toUnthrottle.Add(entry);
            }
        }

        foreach (var proc in running)
        {
            if (foregroundPid.HasValue && proc.Pid == foregroundPid.Value)
            {
                continue;
            }

            if (ProtectedProcesses.IsProtected(proc.Pid, proc.Name, selfPid, gameNames, whitelistNames))
            {
                continue;
            }

            if (freezeTargets.Contains(proc.Name))
            {
                if (!currentlyFrozen.ContainsKey(proc.Pid))
                {
                    toSuspend.Add(proc);
                }
                continue;
            }

            if (softThrottleTargets.Contains(proc.Name) && !currentlyThrottled.ContainsKey(proc.Pid))
            {
                toSoftThrottle.Add(proc);
            }
        }

        return new FreezePlan(toSuspend, toResume, toSoftThrottle, toUnthrottle);
    }
}
