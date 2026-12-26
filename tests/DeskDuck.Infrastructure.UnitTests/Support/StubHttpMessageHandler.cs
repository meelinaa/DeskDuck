using System.Net;
using System.Text;

namespace DeskDuck.Infrastructure.UnitTests.Support;

/// <summary>Answers HTTP requests without a network and records them.</summary>
public sealed class StubHttpMessageHandler(
    Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    private readonly List<Uri> _addresses = [];
    private readonly List<string> _bodies = [];

    public IReadOnlyList<Uri> Addresses => _addresses;

    public IReadOnlyList<string> Bodies => _bodies;

    /// <summary>Answers every request with the same JSON text.</summary>
    public static StubHttpMessageHandler ReturningJson(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        }));

    /// <summary>Fails every request.</summary>
    public static StubHttpMessageHandler Throwing(Exception exception) =>
        new((_, _) => Task.FromException<HttpResponseMessage>(exception));

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        _addresses.Add(request.RequestUri!);
        _bodies.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken));
        return await respond(request, cancellationToken);
    }
}
