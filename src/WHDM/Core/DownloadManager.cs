using System.Collections.Concurrent;
using System.Diagnostics;
using WHDM.Models;

namespace WHDM.Core;

/// <summary>Owns the download list, the queue and the running jobs. Call its members from the UI thread.</summary>
public sealed class DownloadManager
{
    readonly SynchronizationContext _ui;
    readonly ConcurrentDictionary<string, CancellationTokenSource> _running = new();
    readonly ConcurrentDictionary<string, Task> _jobs = new();
    readonly Dictionary<string, (long bytes, long ticks, double speed)> _speedSamples = new();
    readonly HttpDownloader _http;
    readonly MediaDownloader _media;
    bool _dirty;

    public List<DownloadItem> Items { get; }
    public AppSettings Settings { get; private set; }
    public SpeedLimiter Limiter { get; } = new();
    public MediaDownloader Media => _media;

    public event Action<DownloadItem>? ItemAdded;
    public event Action<DownloadItem>? ItemRemoved;
    public event Action<DownloadItem>? ItemFinished;

    public DownloadManager(AppSettings settings)
    {
        _ui = SynchronizationContext.Current ?? throw new InvalidOperationException("Create the manager on the UI thread.");
        Settings = settings;
        Limiter.BytesPerSecond = settings.SpeedLimitKBps * 1024L;
        _http = new HttpDownloader(Limiter, () => Settings);
        _media = new MediaDownloader(() => Settings);

        Items = Store.LoadDownloads();
        foreach (var i in Items)
        {
            if (i.IsActive || i.Status == DownloadStatus.Queued)
                i.Status = settings.ResumeOnStartup ? DownloadStatus.Queued : DownloadStatus.Paused;
            i.Speed = 0;
        }
    }

    public void ApplySettings(AppSettings s)
    {
        Settings = s;
        Limiter.BytesPerSecond = s.SpeedLimitKBps * 1024L;
        Store.SaveSettings(s);
        Pump();
    }

    public int ActiveCount => _running.Count;

    public void Add(DownloadItem item, bool start)
    {
        item.Status = start ? DownloadStatus.Queued : DownloadStatus.Paused;
        Items.Add(item);
        ItemAdded?.Invoke(item);
        MarkDirty();
        if (start) Pump();
    }

    public void Resume(DownloadItem item)
    {
        if (item.IsActive || item.Status == DownloadStatus.Queued) return;
        if (item.Status == DownloadStatus.Completed) return;
        item.Error = null;
        item.Status = DownloadStatus.Queued;
        MarkDirty();
        Pump();
    }

    /// <summary>Starts now, ignoring the concurrency limit (like IDM's "Resume").</summary>
    public void StartNow(DownloadItem item)
    {
        if (item.IsActive || item.Status == DownloadStatus.Completed) return;
        item.Error = null;
        Start(item);
    }

    public void Pause(DownloadItem item)
    {
        if (_running.TryGetValue(item.Id, out var cts)) cts.Cancel();
        else if (item.Status == DownloadStatus.Queued) item.Status = DownloadStatus.Paused;
        MarkDirty();
    }

    public void PauseAll()
    {
        foreach (var i in Items.Where(i => i.Status == DownloadStatus.Queued)) i.Status = DownloadStatus.Paused;
        foreach (var cts in _running.Values) cts.Cancel();
        MarkDirty();
    }

    public void ResumeAll()
    {
        foreach (var i in Items.Where(i => i.Status is DownloadStatus.Paused or DownloadStatus.Error))
        {
            i.Error = null;
            i.Status = DownloadStatus.Queued;
        }
        MarkDirty();
        Pump();
    }

    public void Redownload(DownloadItem item)
    {
        Pause(item);
        DeletePartial(item);
        lock (item.Sync)
        {
            item.Segments.Clear();
            item.DownloadedBytes = 0;
            item.TotalBytes = -1;
            item.Resumable = false;
        }
        item.Error = null;
        item.Finished = null;
        if (item.Status == DownloadStatus.Completed) item.Status = DownloadStatus.Paused;
        if (!_running.ContainsKey(item.Id))
        {
            item.Status = DownloadStatus.Queued;
            Pump();
        }
    }

    public void Remove(DownloadItem item, bool deleteFiles)
    {
        if (_running.TryGetValue(item.Id, out var cts)) cts.Cancel();
        Items.Remove(item);
        ItemRemoved?.Invoke(item);
        if (deleteFiles || item.Status != DownloadStatus.Completed)
        {
            // Give a running job a moment to release its file handles.
            _ = Task.Run(async () =>
            {
                for (int i = 0; i < 20 && _running.ContainsKey(item.Id); i++) await Task.Delay(100);
                DeletePartial(item);
                if (deleteFiles)
                {
                    try
                    {
                        if (item.Kind == DownloadKind.Media && item.Playlist && Directory.Exists(item.FullPath)) Directory.Delete(item.FullPath, true);
                        else if (File.Exists(item.FullPath)) File.Delete(item.FullPath);
                    }
                    catch { /* in use */ }
                }
            });
        }
        MarkDirty();
    }

    static void DeletePartial(DownloadItem item)
    {
        try
        {
            if (File.Exists(item.PartPath)) File.Delete(item.PartPath);
            if (item.Kind == DownloadKind.Media && Directory.Exists(item.Folder))
            {
                var stem = Path.GetFileNameWithoutExtension(item.FileName);
                if (stem.Length > 0)
                    foreach (var f in Directory.EnumerateFiles(item.Folder, stem + "*.part")) File.Delete(f);
            }
        }
        catch { /* ignore */ }
    }

    /// <summary>Starts queued downloads while there are free slots.</summary>
    public void Pump()
    {
        int max = Math.Max(1, Settings.MaxConcurrentDownloads);
        foreach (var item in Items.Where(i => i.Status == DownloadStatus.Queued).ToList())
        {
            if (_running.Count >= max) break;
            Start(item);
        }
    }

    void Start(DownloadItem item)
    {
        var cts = new CancellationTokenSource();
        if (!_running.TryAdd(item.Id, cts)) return;
        item.Status = DownloadStatus.Connecting;
        item.StatusDetail = null;
        item.Error = null;
        MarkDirty();

        _jobs[item.Id] = Task.Run(async () =>
        {
            DownloadStatus final;
            string? error = null;
            try
            {
                if (item.Kind == DownloadKind.Media) await _media.RunAsync(item, cts.Token);
                else await _http.RunAsync(item, cts.Token);
                final = DownloadStatus.Completed;
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                final = DownloadStatus.Paused;
            }
            catch (Exception ex)
            {
                final = DownloadStatus.Error;
                error = ex.Message;
            }

            _ui.Post(_ =>
            {
                _running.TryRemove(item.Id, out var _);
                _jobs.TryRemove(item.Id, out var _);
                cts.Dispose();
                item.Speed = 0;
                item.ActiveConnections = 0;
                item.Status = final;
                item.Error = error;
                if (final == DownloadStatus.Completed)
                {
                    item.Finished = DateTime.Now;
                    item.StatusDetail = null;
                    if (item.TotalBytes <= 0) item.TotalBytes = item.DownloadedBytes;
                    lock (item.Sync) item.Segments.Clear();
                }
                else if (final == DownloadStatus.Error)
                {
                    item.StatusDetail = error;
                }
                else
                {
                    item.StatusDetail = null;
                }
                MarkDirty();
                if (final != DownloadStatus.Paused) ItemFinished?.Invoke(item);
                Pump();
            }, null);
        });
    }

    /// <summary>Called by the UI timer: updates HTTP speeds and saves state when something changed.</summary>
    public void Tick()
    {
        var now = Stopwatch.GetTimestamp();
        foreach (var item in Items)
        {
            if (item.Kind != DownloadKind.Http) continue;
            if (!item.IsActive)
            {
                _speedSamples.Remove(item.Id);
                continue;
            }
            var bytes = item.DownloadedBytes;
            if (_speedSamples.TryGetValue(item.Id, out var s))
            {
                double dt = (now - s.ticks) / (double)Stopwatch.Frequency;
                if (dt < 0.4) continue;
                double inst = Math.Max(0, (bytes - s.bytes) / dt);
                double smooth = s.speed <= 0 ? inst : s.speed * 0.7 + inst * 0.3;
                _speedSamples[item.Id] = (bytes, now, smooth);
                item.Speed = smooth;
            }
            else
            {
                _speedSamples[item.Id] = (bytes, now, 0);
            }
        }
        if (_running.Count > 0) _dirty = true;
    }

    public void MarkDirty() => _dirty = true;

    public void SaveIfDirty()
    {
        if (!_dirty) return;
        _dirty = false;
        try { Store.SaveDownloads(Items); } catch { _dirty = true; }
    }

    public void Shutdown()
    {
        foreach (var cts in _running.Values) cts.Cancel();
        // Let jobs observe cancellation and close their files (they finish on the thread pool).
        try { Task.WaitAll(_jobs.Values.ToArray(), TimeSpan.FromSeconds(3)); } catch { /* cancelled jobs */ }
        foreach (var i in Items.Where(i => i.IsActive)) i.Status = DownloadStatus.Paused;
        _dirty = true;
        SaveIfDirty();
    }
}
