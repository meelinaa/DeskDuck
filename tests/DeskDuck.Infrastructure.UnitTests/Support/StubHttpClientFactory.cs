namespace DeskDuck.Infrastructure.UnitTests.Support;

/// <summary>Creates HTTP clients that all use the same handler.</summary>
public sealed class StubHttpClientFactory(HttpMessageHandler handler, Uri? baseAddress = null) : IHttpClientFactory
{
    private readonly List<string> _requestedNames = [];

    public IReadOnlyList<string> RequestedNames => _requestedNames;

    public HttpClient CreateClient(string name)
    {
        _requestedNames.Add(name);
        return new HttpClient(handler, disposeHandler: false) { BaseAddress = baseAddress };
    }
}
