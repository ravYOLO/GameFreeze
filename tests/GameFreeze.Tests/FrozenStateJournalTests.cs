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
    public void RecoverOrphansResumesOnlyMatchingPidNameAndStartTime()
    {
        var journalPath = Path.Combine(_tempDir, "frozen-state.json");
        var journal = new FrozenStateJournal(journalPath);
        journal.Save([
            new FrozenEntry(101, "chrome", 111111, 200, 50),
            new FrozenEntry(102, "chrome", 222222, 150, 25), // Recycled PID in live list!
            new FrozenEntry(103, "msedge", 333333, 120, 10)  // Exited process
        ]);

        var fake = new FakeProcessControl
        {
            Running =
            [
                new(101, "chrome", 150_000_000, 111111),
                new(102, "notepad", 20_000_000, 999999)
            ]
        };

        var recovered = journal.RecoverOrphans(fake);

        Assert.Equal(1, recovered);
        Assert.Equal([101], fake.ResumedPids);
        Assert.False(File.Exists(journalPath));
    }

    [Fact]
    public void CorruptJournalReturnsEmptyWithoutThrowing()
    {
        var journalPath = Path.Combine(_tempDir, "frozen-state.json");
        Directory.CreateDirectory(_tempDir);
        File.WriteAllText(journalPath, "{broken-json");

        var journal = new FrozenStateJournal(journalPath);
        Assert.Empty(journal.Load());
    }
}
