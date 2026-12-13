using GameFreeze.Core.Models;
using GameFreeze.Core.Native;
using GameFreeze.Core.Services;

namespace GameFreeze.Tests;

public class FrozenStateJournalTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "gf_journal_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void RecoverOrphansRestoresFrozenThrottledGamePriorityAndPowerPlan()
    {
        var journalPath = Path.Combine(_tempDir, "frozen-state.json");
        var journal = new FrozenStateJournal(journalPath);
        var prevScheme = Guid.NewGuid();

        journal.Save(new JournalState(
            Frozen:
            [
                new FrozenEntry(101, "chrome", 111111, 200, 50),
                new FrozenEntry(102, "chrome", 222222, 150, 25) // Recycled PID!
            ],
            Throttled:
            [
                new ThrottledEntry(201, "discord", 333333, WinProcessControl.PriorityNormal, 180, 10)
            ],
            BoostedGame: new BoostedGameEntry(301, "cs2", 444444, WinProcessControl.PriorityNormal),
            PreviousPowerSchemeGuid: prevScheme.ToString("D")));

        var fake = new FakeProcessControl
        {
            Running =
            [
                new(101, "chrome", 150_000_000, 111111),
                new(102, "notepad", 20_000_000, 999999),
                new(201, "discord", 180_000_000, 333333),
                new(301, "cs2", 900_000_000, 444444)
            ]
        };

        var recovered = journal.RecoverOrphans(fake);

        Assert.Equal(3, recovered);
        Assert.Equal([101], fake.ResumedPids);
        Assert.Contains((201, false), fake.EcoQoSCalls);
        Assert.Contains((201, false), fake.IoPageCalls);
        Assert.Contains((201, WinProcessControl.PriorityNormal), fake.PriorityCalls);
        Assert.Contains((301, WinProcessControl.PriorityNormal), fake.PriorityCalls);
        Assert.Contains(prevScheme, fake.SetPowerSchemeCalls);
        Assert.False(File.Exists(journalPath));
    }

    [Fact]
    public void CorruptJournalReturnsEmptyWithoutThrowing()
    {
        var journalPath = Path.Combine(_tempDir, "frozen-state.json");
        Directory.CreateDirectory(_tempDir);
        File.WriteAllText(journalPath, "{broken-json");

        var journal = new FrozenStateJournal(journalPath);
        var loaded = journal.Load();
        Assert.Empty(loaded.Frozen);
        Assert.Empty(loaded.Throttled);
        Assert.Null(loaded.BoostedGame);
    }
}
