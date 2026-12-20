using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace EternitiesMap.Packs.Images;

/// <summary>Exactly one of <see cref="Bytes"/> / <see cref="Error"/> is non-null.</summary>
public sealed record FetchResult(byte[]? Bytes, string? Error);

/// <summary>Fetches a card image from Scryfall. Ids and URLs come from untrusted mods, so everything is validated.</summary>
public sealed class ScryfallClient
{
    public const int MaxImageBytes = 5 * 1024 * 1024;
    private const int MaxJsonBytes = 1024 * 1024;
    private const string ImageHost = "cards.scryfall.io";

    private readonly HttpClient _http;
    private readonly RequestGate _gate;

    public ScryfallClient(HttpMessageHandler handler, RequestGate gate)
    {
        _http = new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(20) };
        _gate = gate;
    }

    /// <summary>Never throws except <see cref="OperationCanceledException"/> when <paramref name="ct"/> is cancelled.</summary>
    public async Task<FetchResult> FetchImageAsync(string scryfallId, CancellationToken ct)
    {
        if (!Guid.TryParse(scryfallId, out var guid)) return Fail("invalid Scryfall id");
        try
        {
            var api = await GetAsync(new Uri($"https://api.scryfall.com/cards/{guid:D}"), "application/json", MaxJsonBytes, ct);
            if (api.Error is not null) return Fail(api.Error);

            var url = ExtractImageUrl(api.Bytes!);
            if (url is null) return Fail("no image available");
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
                || uri.Scheme != Uri.UriSchemeHttps
                || !string.Equals(uri.Host, ImageHost, StringComparison.OrdinalIgnoreCase))
                return Fail("unexpected image host");

            var img = await GetAsync(uri, "image/*", MaxImageBytes, ct);
            if (img.Error is not null) return Fail(img.Error);
            return HasImageSignature(img.Bytes!) ? new FetchResult(img.Bytes, null) : Fail("not an image");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException)
        {
            return Fail("Scryfall couldn't be reached");
        }
    }

    private static FetchResult Fail(string error) => new(null, error);

    private async Task<(byte[]? Bytes, string? Error)> GetAsync(Uri uri, string accept, int limit, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        using var req = new HttpRequestMessage(HttpMethod.Get, uri);
        req.Headers.UserAgent.Add(new ProductInfoHeaderValue("EternitiesMap", "2.0"));
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);

        if (resp.StatusCode == HttpStatusCode.TooManyRequests)
        {
            _gate.Pause(TimeSpan.FromSeconds(1));
            return (null, "Scryfall asked us to slow down");
        }
        if (!resp.IsSuccessStatusCode) return (null, $"Scryfall returned {(int)resp.StatusCode}");

        var tooLarge = limit == MaxImageBytes ? "image too large" : "Scryfall couldn't be reached";
        if (resp.Content.Headers.ContentLength > limit) return (null, tooLarge);

        await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var ms = new MemoryStream();
        var buf = new byte[16 * 1024];
        int n;
        while ((n = await stream.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
        {
            if (ms.Length + n > limit) return (null, tooLarge);
            ms.Write(buf, 0, n);
        }
        return (ms.ToArray(), null);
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

    private static bool HasImageSignature(byte[] b) =>
        (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF)
        || (b.Length >= 4 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47);
}
