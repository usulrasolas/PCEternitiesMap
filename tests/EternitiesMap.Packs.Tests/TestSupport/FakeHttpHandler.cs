using System.Net;

namespace EternitiesMap.Packs.Tests.TestSupport;

internal sealed record RecordedRequest(Uri Uri, string UserAgent, string Accept, DateTimeOffset At);

/// <summary>Scripted per-URL responses; records every request with the fake clock's time.</summary>
internal sealed class FakeHttpHandler(TimeProvider? time = null) : HttpMessageHandler
{
    private readonly Dictionary<string, Func<HttpResponseMessage>> _routes = new();
    public List<RecordedRequest> Requests { get; } = [];

    public FakeHttpHandler On(string url, Func<HttpResponseMessage> response) { _routes[url] = response; return this; }

    public FakeHttpHandler On(string url, HttpStatusCode status, byte[] body, string contentType = "application/octet-stream")
        => On(url, () => Bytes(status, body, contentType));

    public FakeHttpHandler Json(string url, string json) => On(url, HttpStatusCode.OK, System.Text.Encoding.UTF8.GetBytes(json), "application/json");

    public static HttpResponseMessage Bytes(HttpStatusCode status, byte[] body, string contentType = "application/octet-stream")
    {
        var r = new HttpResponseMessage(status) { Content = new ByteArrayContent(body) };
        r.Content.Headers.ContentType = new(contentType);
        return r;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Requests.Add(new RecordedRequest(request.RequestUri!, request.Headers.UserAgent.ToString(),
            request.Headers.Accept.ToString(), (time ?? TimeProvider.System).GetUtcNow()));
        if (!_routes.TryGetValue(request.RequestUri!.ToString(), out var make))
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        return Task.FromResult(make());
    }
}
