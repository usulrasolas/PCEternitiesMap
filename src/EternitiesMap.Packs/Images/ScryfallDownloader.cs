using EternitiesMap.Core.Cards;

namespace EternitiesMap.Packs.Images;

public sealed record DownloadProgress(int Done, int Total, int Failed, string? LastError);

public sealed record DownloadSummary(int Downloaded, int AlreadyCached, int Failed, bool Cancelled, string? Message);

/// <summary>
/// Fetches missing Scryfall images one at a time (the client's gate spaces them). Concurrent runs on one instance take
/// turns per id, so an id another run just saved counts as already cached instead of being fetched again. Never throws.
/// </summary>
public sealed class ScryfallDownloader(ScryfallClient client, ScryfallDiskCache cache)
{
    private const string Unreachable = "Scryfall couldn't be reached";
    private const string RateLimited = "Scryfall asked us to slow down";
    private const string UnreachableMessage = "Scryfall couldn't be reached — using bundled images";
    private const string RateLimitedMessage = "Scryfall asked us to slow down — using bundled images";
    private const string TooManyImagesMessage = "Too many images to download at once — using bundled images";
    private const int MaxConsecutiveUnreachable = 5;
    private const int MaxConsecutiveRateLimited = 3;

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

        int done = 0, downloaded = 0, cached = 0, failed = 0, unreachableStreak = 0, rateLimitedStreak = 0;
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

        for (var i = 0; i < ids.Count; i++)
        {
            var id = ids[i];
            if (ct.IsCancellationRequested) return new DownloadSummary(downloaded, cached, failed, true, message);
            try { await _step.WaitAsync(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return new DownloadSummary(downloaded, cached, failed, true, message);
            }

            string? error;
            try
            {
                if (cache.PathFor(id) is not null) { cached++; done++; Report(); continue; }

                FetchResult result;
                try { result = await client.FetchImageAsync(id, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    return new DownloadSummary(downloaded, cached, failed, true, message);
                }

                error = result.Error;
                if (error is null)
                {
                    if (cache.Store(id, result.Bytes!) is null) error = "couldn't save image";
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
                rateLimitedStreak = 0;
            }
            else
            {
                failed++;
                lastError = error;
                unreachableStreak = error == Unreachable ? unreachableStreak + 1 : 0;
                rateLimitedStreak = error == RateLimited ? rateLimitedStreak + 1 : 0;
            }
            Report();

            string? stopMessage = null;
            if (unreachableStreak >= MaxConsecutiveUnreachable) stopMessage = UnreachableMessage;
            else if (rateLimitedStreak >= MaxConsecutiveRateLimited) stopMessage = RateLimitedMessage;
            if (stopMessage is not null)
            {
                // The rest isn't tried; ids already on disk still count as cached, so the totals add up.
                foreach (var rest in ids.Skip(i + 1))
                    if (cache.PathFor(rest) is not null) cached++; else failed++;
                done = total;
                message = stopMessage;
                Report();
                break;
            }
        }
        return new DownloadSummary(downloaded, cached, failed, ct.IsCancellationRequested, message);
    }
}
