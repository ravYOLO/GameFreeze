using GameFreeze.Core.Models;
using GameFreeze.Core.Native;

namespace GameFreeze.Core.Services;

public sealed record FreezePlan(
    IReadOnlyList<ProcessSnapshot> ToSuspend,
    IReadOnlyList<FrozenEntry> ToResume);

public static class ProcessPlanner
{
    public static FreezePlan BuildPlan(
        bool shouldFreeze,
        IReadOnlyList<ProcessSnapshot> running,
        IReadOnlyDictionary<int, FrozenEntry> currentlyFrozen,
        IReadOnlySet<string> targetNames,
        IReadOnlySet<string> gameNames,
        IReadOnlySet<string> whitelistNames,
        int selfPid,
        int? foregroundPid)
    {
        var runningByPid = running.ToDictionary(p => p.Pid);
        var toResume = new List<FrozenEntry>();
        var toSuspend = new List<ProcessSnapshot>();

        if (!shouldFreeze)
        {
            toResume.AddRange(currentlyFrozen.Values);
            return new FreezePlan(toSuspend, toResume);
        }

        foreach (var entry in currentlyFrozen.Values)
        {
            // Resume any already-frozen process if it was removed from targets, whitelisted, protected, or exited.
            if (!runningByPid.ContainsKey(entry.Pid)
                || !targetNames.Contains(entry.Name)
                || ProtectedProcesses.IsProtected(entry.Pid, entry.Name, selfPid, gameNames, whitelistNames)
                || (foregroundPid.HasValue && foregroundPid.Value == entry.Pid))
            {
                toResume.Add(entry);
            }
        }

        foreach (var proc in running)
        {
            if (currentlyFrozen.ContainsKey(proc.Pid))
            {
                continue;
            }

            if (foregroundPid.HasValue && proc.Pid == foregroundPid.Value)
            {
                continue;
            }

            if (!targetNames.Contains(proc.Name))
            {
                continue;
            }

            if (ProtectedProcesses.IsProtected(proc.Pid, proc.Name, selfPid, gameNames, whitelistNames))
            {
                continue;
            }

            toSuspend.Add(proc);
        }

        return new FreezePlan(toSuspend, toResume);
    }
}
