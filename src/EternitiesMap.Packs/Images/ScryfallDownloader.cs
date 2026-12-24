using EternitiesMap.Core.Cards;

namespace EternitiesMap.Packs.Images;

public sealed record DownloadProgress(int Done, int Total, int Failed, string? LastError);

public sealed record DownloadSummary(int Downloaded, int AlreadyCached, int Failed, bool Cancelled, string? Message);

/// <summary>
/// Fetches missing Scryfall images one at a time (the client's gate spaces them). Concurrent runs on one instance take
/// turns per id, so an id another run just saved counts as already cached instead of being fetched again. Never throws.
/// </summary>
/// <remarks>
/// Politeness across runs (a run starts with every game while the setting is on):
/// a 429 stops the run at once and no request is made until Scryfall's Retry-After has passed; ids Scryfall
/// refused for good (4xx, no image, not an image) are not asked for again in this process.
/// </remarks>
public sealed class ScryfallDownloader(ScryfallClient client, ScryfallDiskCache cache, TimeProvider? time = null)
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    /// <summary>The disk cache this downloader fills (for its size and for clearing it).</summary>
    public ScryfallDiskCache Cache => cache;
    private readonly object _memoryLock = new();
    /// <summary>Monotonic timestamp until which Scryfall asked us to stay away; null when not rate limited.</summary>
    private long? _rateLimitedUntil;
    /// <summary>Ids whose last answer cannot change by asking again soon.</summary>
    private readonly HashSet<string> _refusedIds = new(StringComparer.Ordinal);

    private const string UnreachableMessage = "Scryfall couldn't be reached — using bundled images";
    private const string RateLimitedMessage = "Scryfall asked us to slow down — using bundled images";
    private const string TooManyImagesMessage = "Too many images to download at once — using bundled images";
    private const string CouldNotSave = "couldn't save image";
    private const string CouldNotSaveMessage = "Downloaded images couldn't be saved — using bundled images";
    private const string RefusedMessage = "Scryfall refused these images — using bundled images";
    private const int MaxConsecutiveUnreachable = 5;
    /// <summary>Consecutive permanent refusals (e.g. a pack full of ids Scryfall doesn't know) before giving up.</summary>
    private const int MaxConsecutiveRefused = 20;

    private bool IsRateLimited
    {
        get
        {
            lock (_memoryLock)
            {
                if (_rateLimitedUntil is not { } until) return false;
                if (_time.GetTimestamp() < until) return true;
                _rateLimitedUntil = null;
                return false;
            }
        }
    }

    /// <summary>Server-side trouble (unreachable, timeout, 5xx): worth retrying later, and a streak of it ends the run.</summary>
    internal static bool IsUnreachable(ScryfallErrorKind kind, int? status) =>
        kind == ScryfallErrorKind.Unreachable || (kind == ScryfallErrorKind.HttpStatus && status is >= 500 and < 600);

    /// <summary>An answer about this id that asking again will not change.</summary>
    private static bool IsRefused(ScryfallErrorKind kind, int? status) =>
        kind is not (ScryfallErrorKind.None or ScryfallErrorKind.RateLimited or ScryfallErrorKind.CouldNotSave)
        && !IsUnreachable(kind, status);

    /// <summary>
    /// Upper bound on distinct valid Scryfall ids accepted in one run. Larger requests (e.g. a malformed or hostile
    /// mod pack) are refused up front instead of filling the disk cache without limit.
    /// </summary>
    public const int MaxUniqueIdsPerRun = 10_000;

    /// <summary>Held around each id's check-fetch-store step.</summary>
    private readonly SemaphoreSlim _step = new(1, 1);

    /// <summary>Raised after a successful store, on the downloading thread.</summary>
    public event Action<string>? ImageStored;

    public async Task<DownloadSummary> DownloadMissingAsync(IEnumerable<CardDef> cards, IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        var ids = cards.Select(c => c.ScryfallId)
            .Where(id => id is not null && Guid.TryParse(id, out _))
            .Select(id => Guid.Parse(id!).ToString("D"))
            .Distinct()
            .ToList();

        int done = 0, downloaded = 0, cached = 0, failed = 0, unreachableStreak = 0, refusedStreak = 0;
        string? lastError = null, message = null;
        var total = ids.Count;

        void Report()
        {
            try { progress?.Report(new DownloadProgress(done, total, failed, lastError)); }
            catch (Exception) { /* a faulty progress sink must not stop the download */ }
        }
        Report();
        if (ct.IsCancellationRequested) return new DownloadSummary(0, 0, 0, true, null);
        if (ids.Count > MaxUniqueIdsPerRun)
        {
            done = total;
            failed = ids.Count;
            lastError = TooManyImagesMessage;
            Report();
            return new DownloadSummary(0, 0, failed, false, lastError);
        }

        // The rest isn't tried; ids already on disk still count as cached, so the totals add up.
        void StopBefore(int next, string stopMessage)
        {
            foreach (var rest in ids.Skip(next))
                if (cache.PathFor(rest) is not null) cached++; else failed++;
            done = total;
            message = stopMessage;
            lastError ??= stopMessage;
            Report();
        }

        for (var i = 0; i < ids.Count; i++)
        {
            var id = ids[i];
            if (ct.IsCancellationRequested) return new DownloadSummary(downloaded, cached, failed, true, message);
            // Still inside a Retry-After from an earlier answer (this run or a previous one): send nothing.
            if (IsRateLimited)
            {
                StopBefore(i, RateLimitedMessage);
                break;
            }
            try { await _step.WaitAsync(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return new DownloadSummary(downloaded, cached, failed, true, message);
            }

            string? error;
            ScryfallErrorKind kind;
            int? status;
            try
            {
                if (cache.PathFor(id) is not null) { cached++; done++; Report(); continue; }
                bool refusedBefore;
                lock (_memoryLock) refusedBefore = _refusedIds.Contains(id);
                if (refusedBefore) { failed++; done++; Report(); continue; }

                FetchResult result;
                try { result = await client.FetchImageAsync(id, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    return new DownloadSummary(downloaded, cached, failed, true, message);
                }

                (error, kind, status) = (result.Error, result.Kind, result.Status);
                if (kind == ScryfallErrorKind.RateLimited)
                {
                    var hold = result.RetryAfter ?? ScryfallClient.MaxRateLimitHold;
                    lock (_memoryLock)
                        _rateLimitedUntil = _time.GetTimestamp() + (long)Math.Ceiling(hold.TotalSeconds * _time.TimestampFrequency);
                }
                else if (IsRefused(kind, status))
                {
                    lock (_memoryLock) _refusedIds.Add(id);
                }
                if (error is null)
                {
                    if (cache.Store(id, result.Bytes!) is null) (error, kind) = (CouldNotSave, ScryfallErrorKind.CouldNotSave);
                    else
                    {
                        downloaded++;
                        try { ImageStored?.Invoke(id); } catch (Exception) { /* a faulty subscriber must not stop the download */ }
                    }
                }
            }
            finally { _step.Release(); }

            done++;
            if (error is null)
            {
                unreachableStreak = 0;
                refusedStreak = 0;
            }
            else
            {
                failed++;
                lastError = error;
                unreachableStreak = IsUnreachable(kind, status) ? unreachableStreak + 1 : 0;
                refusedStreak = IsRefused(kind, status) ? refusedStreak + 1 : 0;
            }
            Report();

            // A 429 ends the run at once (asking again is what it told us not to do); a failed save would fail
            // for every image, so downloading the rest only to discard it is pointless.
            string? stopMessage = null;
            if (error is not null && kind == ScryfallErrorKind.RateLimited) stopMessage = RateLimitedMessage;
            else if (error is not null && kind == ScryfallErrorKind.CouldNotSave) stopMessage = CouldNotSaveMessage;
            else if (unreachableStreak >= MaxConsecutiveUnreachable) stopMessage = UnreachableMessage;
            else if (refusedStreak >= MaxConsecutiveRefused) stopMessage = RefusedMessage;
            if (stopMessage is not null)
            {
                StopBefore(i + 1, stopMessage);
                break;
            }
        }
        // Keep the cache bounded: a mod listing thousands of real ids must not fill the disk for good.
        if (downloaded > 0) cache.Trim();
        return new DownloadSummary(downloaded, cached, failed, ct.IsCancellationRequested, message);
    }
}
