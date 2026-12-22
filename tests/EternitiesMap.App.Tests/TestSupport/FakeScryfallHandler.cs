using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace EternitiesMap.App.Tests.TestSupport;

/// <summary>
/// Stands in for Scryfall (no network): ids are served, offline, or held until <see cref="Release"/>
/// (a held request ends early when its token is cancelled). Unknown URLs get 404.
/// </summary>
internal sealed class FakeScryfallHandler : HttpMessageHandler
{
    /// <summary>Structurally valid minimal JPEG (SOF/SOS/EOI) accepted by ImageBytes/ScryfallDiskCache.</summary>
    public static readonly byte[] Jpeg = BuildJpeg(240, 336);

    private readonly ConcurrentDictionary<string, string> _mode = new();
    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public ConcurrentQueue<Uri> Requests { get; } = new();

    /// <summary>Completes when the first held request has arrived.</summary>
    public Task Entered => _entered.Task;

    public FakeScryfallHandler Serve(params string[] ids) => Set("serve", ids);
    public FakeScryfallHandler Offline(params string[] ids) => Set("offline", ids);
    public FakeScryfallHandler Hold(params string[] ids) => Set("hold", ids);

    /// <summary>Lets held requests through (they are then served).</summary>
    public void Release() => _released.TrySetResult();

    private FakeScryfallHandler Set(string mode, string[] ids)
    {
        foreach (var id in ids) _mode[id] = mode;
        return this;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var uri = request.RequestUri!;
        Requests.Enqueue(uri);
        var id = Path.GetFileNameWithoutExtension(uri.AbsolutePath);
        if (!_mode.TryGetValue(id, out var mode))
            return new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request };
        if (mode == "offline") throw new HttpRequestException("no network");
        if (mode == "hold" && uri.Host == "api.scryfall.com")
        {
            _entered.TrySetResult();
            await _released.Task.WaitAsync(ct);
        }
        if (uri.Host == "api.scryfall.com")
        {
            var json = $$$"""{"image_uris":{"large":"https://cards.scryfall.io/large/front/{{{id}}}.jpg"}}""";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(Encoding.UTF8.GetBytes(json)),
                RequestMessage = request,
            };
        }
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(Jpeg),
            RequestMessage = request,
        };
    }

    private static byte[] BuildJpeg(int width, int height)
    {
        using var ms = new MemoryStream();
        // SOI
        ms.Write([0xFF, 0xD8]);
        // SOF0 length 17 (3 components)
        ms.Write([0xFF, 0xC0, 0x00, 0x11, 0x08, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width]);
        ms.Write([0x03, 0x01, 0x22, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01]);
        // SOS length 12 then a little entropy data and EOI
        ms.Write([0xFF, 0xDA, 0x00, 0x0C, 0x03, 0x01, 0x00, 0x02, 0x11, 0x03, 0x11, 0x00, 0x3F, 0x00]);
        ms.Write([0x12, 0x34, 0xFF, 0xD9]);
        return ms.ToArray();
    }
}
