using System.IO;
using System.Text.Json;
using System.Windows.Threading;

namespace PowerClipboard;

internal sealed class History
{
    private const long MemoryLimit = 256L * 1024 * 1024;
    private readonly string fileName;
    private sealed record StoredEntry(DateTimeOffset Time, ClipFormat[] Formats);
    private readonly List<ClipEntry> entries = [];
    private readonly DispatcherTimer saveTimer;
    private readonly object disk = new();
    private long bytes;
    private string? newestFingerprint;
    private Task write = Task.CompletedTask;
    private bool dirty;
    private Settings settings;

    internal event Action? Changed;
    internal IReadOnlyList<ClipEntry> Entries => entries;

    internal History(Settings settings, string? directory = null)
    {
        this.settings = settings;
        fileName = Path.Combine(directory ?? Settings.Folder, "history.json");
        saveTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        saveTimer.Tick += (_, _) => SavePending();
        if (settings.PersistHistory)
        {
            try
            {
                using var input = File.OpenRead(fileName);
                if (input.Length <= 384L * 1024 * 1024 && JsonSerializer.Deserialize<StoredEntry[]>(input) is { } stored)
                {
                    foreach (var entry in stored)
                    {
                        if (entry.Formats is null || entry.Formats.Any(format => format.Data is null))
                            continue;
                        var formats = entry.Formats.Where(format => settings.Includes(format.Kind)).ToArray();
                        if (ClipboardFormats.CreateEntry(entry.Time, formats) is { } accepted)
                            entries.Add(accepted);
                    }
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
            {
            }
        }
        bytes = entries.Sum(entry => entry.Size);
        Trim();
        newestFingerprint = entries.FirstOrDefault()?.Fingerprint();
    }

    internal void Add(ClipEntry entry)
    {
        var filtered = Filter(entry);
        if (filtered is null)
            return;
        string fingerprint = filtered.Fingerprint();
        if (fingerprint == newestFingerprint)
            return;
        newestFingerprint = fingerprint;
        entries.Insert(0, filtered);
        bytes += filtered.Size;
        Trim();
        MarkChanged();
    }

    internal void Apply(Settings value)
    {
        if (settings.PersistHistory && !value.PersistHistory)
        {
            saveTimer.Stop();
            lock (disk)
            {
                File.Delete(fileName);
                settings = value;
            }
        }
        else
        {
            lock (disk)
                settings = value;
        }
        bytes = entries.Sum(entry => entry.Size);
        Trim();
        newestFingerprint = entries.Select(Filter).FirstOrDefault(entry => entry is not null)?.Fingerprint();
        MarkChanged();
    }

    internal void Remove(IReadOnlySet<ClipEntry> selected)
    {
        if (entries.RemoveAll(selected.Contains) == 0)
            return;

        bytes = entries.Sum(entry => entry.Size);
        newestFingerprint = entries.Select(Filter).FirstOrDefault(entry => entry is not null)?.Fingerprint();
        MarkChanged();
        SavePending();
    }

    internal IEnumerable<(ClipEntry Stored, ClipEntry Display)> VisibleEntries()
    {
        foreach (var entry in entries)
            if (Filter(entry) is { } display)
                yield return (entry, display);
    }

    private ClipEntry? Filter(ClipEntry entry)
    {
        var formats = entry.Formats.Where(format => settings.Includes(format.Kind)).ToArray();
        return formats.Length == entry.Formats.Length
            ? entry
            : ClipboardFormats.CreateEntry(entry.Time, formats);
    }

    private void Trim()
    {
        while (entries.Count > settings.HistoryLimit || bytes > MemoryLimit)
        {
            bytes -= entries[^1].Size;
            entries.RemoveAt(entries.Count - 1);
        }
    }

    private void MarkChanged()
    {
        Changed?.Invoke();
        dirty = settings.PersistHistory;
        if (dirty)
        {
            saveTimer.Stop();
            saveTimer.Start();
        }
    }

    private void SavePending()
    {
        saveTimer.Stop();
        if (!dirty || !settings.PersistHistory)
            return;
        dirty = false;
        var snapshot = entries.Select(entry => new StoredEntry(entry.Time, entry.Formats)).ToArray();
        write = write.ContinueWith(_ =>
        {
            lock (disk)
            {
                if (!settings.PersistHistory)
                    return;
                try { Settings.WriteJson(fileName, snapshot); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
        }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    internal void Flush()
    {
        SavePending();
        write.GetAwaiter().GetResult();
    }
}
