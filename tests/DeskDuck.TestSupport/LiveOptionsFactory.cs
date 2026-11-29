using DeskDuck.Core.Common;

namespace DeskDuck.TestSupport;

/// <summary>Creates live options with a fixed value.</summary>
public static class LiveOptionsFactory
{
    public static LiveOptions<TOptions> Create<TOptions>(TOptions value)
        where TOptions : class, IEquatable<TOptions> =>
        new TestOptionsMonitor<TOptions>(value).ToLiveOptions();
}
