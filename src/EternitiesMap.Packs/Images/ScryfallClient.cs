using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace EternitiesMap.Packs.Images;

/// <summary>
/// Exactly one of <see cref="Bytes"/> / <see cref="Error"/> is non-null. <see cref="RetryAfter"/> is set when
/// Scryfall answered 429: how long it asked us to stay away (its Retry-After, capped at
/// <see cref="ScryfallClient.MaxRateLimitHold"/>). <see cref="Error"/> is for people; code reads <see cref="Kind"/>
/// (and <see cref="Status"/> for <see cref="ScryfallErrorKind.HttpStatus"/>).
/// </summary>
public sealed record FetchResult(byte[]? Bytes, string? Error, TimeSpan? RetryAfter = null,
    ScryfallErrorKind Kind = ScryfallErrorKind.None, int? Status = null);

/// <summary>Why a fetch failed.</summary>
public enum ScryfallErrorKind
{
    None,
    InvalidId,
    NoImage,
    UnexpectedHost,
    NotAnImage,
    TooLarge,
    HttpStatus,
    RateLimited,
    Unreachable,
    CouldNotSave,
}

/// <summary>Fetches a card image from Scryfall. Ids and URLs come from untrusted mods, so everything is validated.</summary>
public sealed class ScryfallClient
{
    public const int MaxImageBytes = ImageBytes.MaxBytes;
    private const int MaxJsonBytes = 1024 * 1024;
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan MinRetryDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(30);
    /// <summary>Hold-off after a 429 that names no Retry-After.</summary>
    private static readonly TimeSpan DefaultRateLimitHold = TimeSpan.FromSeconds(60);
    /// <summary>Longest hold-off honoured after a 429, however long Retry-After asks for.</summary>
    public static readonly TimeSpan MaxRateLimitHold = TimeSpan.FromMinutes(15);
    private const string ImageHost = "cards.scryfall.io";

    private readonly HttpClient _http;
    private readonly RequestGate _gate;
    private readonly TimeProvider _time;

    /// <param name="handler">Must have <c>AllowAutoRedirect = false</c>; a redirect-following handler is rejected.
    /// Redirects are treated as errors, and a response whose final URI is not the expected host is refused either way.</param>
    public ScryfallClient(HttpMessageHandler handler, RequestGate gate, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(handler);
        if (HasRedirectEnabledHandler(handler))
            throw new ArgumentException("ScryfallClient needs a handler with redirects disabled.", nameof(handler));
        _time = time ?? TimeProvider.System;
        _http = new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
        _gate = gate;
    }

    /// <summary>Walks any <see cref="DelegatingHandler"/> chain so a redirect-following inner handler cannot hide.</summary>
    private static bool HasRedirectEnabledHandler(HttpMessageHandler? handler)
    {
        for (var depth = 0; handler is not null && depth < 64; depth++)
        {
            if (handler is SocketsHttpHandler { AllowAutoRedirect: true }
                or HttpClientHandler { AllowAutoRedirect: true })
                return true;
            handler = (handler as DelegatingHandler)?.InnerHandler;
        }
        return false;
    }

    /// <summary>Never throws except <see cref="OperationCanceledException"/> when <paramref name="ct"/> is cancelled.</summary>
    public async Task<FetchResult> FetchImageAsync(string scryfallId, CancellationToken ct)
    {
        if (!Guid.TryParse(scryfallId, out var guid)) return Fail(ScryfallErrorKind.InvalidId, PackStrings.Scryfall_InvalidId);
        try
        {
            var api = await GetAsync(new Uri($"https://api.scryfall.com/cards/{guid:D}"), "api.scryfall.com", "application/json", MaxJsonBytes, ct);
            if (api.Error is not null) return api.Failure!;

            var url = ExtractImageUrl(api.Bytes!);
            if (url is null) return Fail(ScryfallErrorKind.NoImage, PackStrings.Scryfall_NoImage);
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
                || uri.Scheme != Uri.UriSchemeHttps
                || !string.Equals(uri.Host, ImageHost, StringComparison.OrdinalIgnoreCase)
                || !uri.IsDefaultPort
                || uri.UserInfo.Length > 0)
                return Fail(ScryfallErrorKind.UnexpectedHost, PackStrings.Scryfall_UnexpectedHost);

            var img = await GetAsync(uri, ImageHost, "image/*", MaxImageBytes, ct);
            if (img.Error is not null) return img.Failure!;
            return ImageBytes.TryValidate(img.Bytes!, out _) ? new FetchResult(img.Bytes, null) : Fail(ScryfallErrorKind.NotAnImage, PackStrings.Scryfall_NotAnImage);
        }
        // Caller cancellation propagates; our own 20 s timeout cancels a linked token and is reported as unreachable below.
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            return Fail(ScryfallErrorKind.Unreachable, PackStrings.Scryfall_Unreachable);
        }
    }

    private static FetchResult Fail(ScryfallErrorKind kind, string error, int? status = null, TimeSpan? retryAfter = null) =>
        new(null, error, retryAfter, kind, status);

    /// <summary>One request's outcome: <see cref="Failure"/> is set exactly when <see cref="Error"/> is.</summary>
    private readonly record struct Response(byte[]? Bytes, FetchResult? Failure = null)
    {
        public string? Error => Failure?.Error;
    }

    private Task<Response> GetAsync(Uri uri, string expectedHost, string accept, int limit, CancellationToken ct) =>
        _gate.RunAsync<Response>(async token =>
        {
            // The timeout covers the whole exchange: headers and body.
            using var timeout = new CancellationTokenSource(RequestTimeout, _time);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, timeout.Token);
            var requestToken = linked.Token;

            using var req = new HttpRequestMessage(HttpMethod.Get, uri);
            req.Headers.UserAgent.Add(new ProductInfoHeaderValue("EternitiesMap", "2.0"));
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, requestToken).ConfigureAwait(false);

            var isImage = limit == MaxImageBytes;
            var code = (int)resp.StatusCode;
            if (resp.StatusCode == HttpStatusCode.TooManyRequests)
            {
                _gate.Pause(RetryDelay(resp.Headers.RetryAfter));
                return new(null, Fail(ScryfallErrorKind.RateLimited, PackStrings.Scryfall_RateLimited,
                    retryAfter: RateLimitHold(resp.Headers.RetryAfter)));
            }
            if (code is >= 300 and < 400)
                return new(null, isImage
                    ? Fail(ScryfallErrorKind.UnexpectedHost, PackStrings.Scryfall_UnexpectedHost)
                    : Fail(ScryfallErrorKind.HttpStatus, string.Format(PackStrings.Scryfall_Status, code), code));
            var final = resp.RequestMessage?.RequestUri;
            // Never trust the requested URI when the response does not prove which request/URI it came from.
            if (final is null
                || !final.Equals(uri)
                || final.Scheme != Uri.UriSchemeHttps
                || !string.Equals(final.Host, expectedHost, StringComparison.OrdinalIgnoreCase)
                || !final.IsDefaultPort
                || final.UserInfo.Length > 0)
                return new(null, Fail(ScryfallErrorKind.UnexpectedHost, PackStrings.Scryfall_UnexpectedHost));
            // Server errors back off the gate too (Retry-After when present, clamped to 1–30 s).
            if (code is >= 500 and < 600) _gate.Pause(RetryDelay(resp.Headers.RetryAfter));
            if (!resp.IsSuccessStatusCode) return new(null, Fail(ScryfallErrorKind.HttpStatus, string.Format(PackStrings.Scryfall_Status, code), code));

            // An oversized API answer counts as not reaching Scryfall; an oversized image is about that card.
            var tooLarge = isImage
                ? Fail(ScryfallErrorKind.TooLarge, PackStrings.Scryfall_TooLarge)
                : Fail(ScryfallErrorKind.Unreachable, PackStrings.Scryfall_Unreachable);
            if (resp.Content.Headers.ContentLength > limit) return new(null, tooLarge);

            await using var stream = await resp.Content.ReadAsStreamAsync(requestToken).ConfigureAwait(false);
            using var ms = new MemoryStream();
            var buf = new byte[16 * 1024];
            int n;
            while ((n = await stream.ReadAsync(buf, requestToken).ConfigureAwait(false)) > 0)
            {
                if (ms.Length + n > limit) return new(null, tooLarge);
                ms.Write(buf, 0, n);
            }
            return new(ms.ToArray());
        }, ct);

    /// <summary>Retry-After delta or date, clamped to 1–30 s; defaults to 1 s when absent or unusable.</summary>
    private TimeSpan RetryDelay(RetryConditionHeaderValue? retryAfter)
    {
        var delay = MinRetryDelay;
        if (retryAfter is not null)
        {
            if (retryAfter.Delta is { } delta && delta > TimeSpan.Zero)
                delay = delta;
            else if (retryAfter.Date is { } date)
            {
                var until = date - _time.GetUtcNow();
                if (until > TimeSpan.Zero) delay = until;
            }
        }
        if (delay < MinRetryDelay) return MinRetryDelay;
        return delay > MaxRetryDelay ? MaxRetryDelay : delay;
    }

    /// <summary>The full Retry-After of a 429 (delta or date), at least 1 s and at most <see cref="MaxRateLimitHold"/>.</summary>
    private TimeSpan RateLimitHold(RetryConditionHeaderValue? retryAfter)
    {
        var hold = DefaultRateLimitHold;
        if (retryAfter?.Delta is { } delta && delta > TimeSpan.Zero) hold = delta;
        else if (retryAfter?.Date is { } date && date - _time.GetUtcNow() is var until && until > TimeSpan.Zero) hold = until;
        if (hold < MinRetryDelay) return MinRetryDelay;
        return hold > MaxRateLimitHold ? MaxRateLimitHold : hold;
    }

    private static string? ExtractImageUrl(byte[] json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (LargeOf(root) is { } direct) return direct;
            if (root.TryGetProperty("card_faces", out var faces) && faces.ValueKind == JsonValueKind.Array && faces.GetArrayLength() > 0
                && faces[0].ValueKind == JsonValueKind.Object)
                return LargeOf(faces[0]);
            return null;
        }
        catch (JsonException) { return null; }

        static string? LargeOf(JsonElement e) =>
            e.TryGetProperty("image_uris", out var uris) && uris.ValueKind == JsonValueKind.Object
            && uris.TryGetProperty("large", out var large) && large.ValueKind == JsonValueKind.String
                ? large.GetString() : null;
    }
}
