using DeskDuck.Core.Common;
using DeskDuck.TestSupport;
using Microsoft.Extensions.Options;

namespace DeskDuck.Core.UnitTests.Common;

public sealed class LiveOptionsTests
{
    private readonly TestOptionsMonitor<SampleOptions> _monitor = new(new SampleOptions());

    [Fact]
    public void Value_AfterReload_IsTheNewValue()
    {
        using LiveOptions<SampleOptions> options = _monitor.ToLiveOptions();

        _monitor.Reload(new SampleOptions { Value = "second" });

        Assert.Equal("second", options.Value.Value);
    }

    [Fact]
    public void Changed_AfterRealChange_IsCompleted()
    {
        using LiveOptions<SampleOptions> options = _monitor.ToLiveOptions();
        OptionsSnapshot<SampleOptions> snapshot = options.Capture();

        _monitor.Reload(new SampleOptions { Value = "second" });

        Assert.True(snapshot.Changed.IsCompletedSuccessfully);
        Assert.Equal("first", snapshot.Value.Value);
        Assert.False(options.Capture().Changed.IsCompleted);
    }

    // Saving any setting reloads the whole file. Previously this reconnected RabbitMQ and requested the weather again.
    [Fact]
    public void Changed_AfterReloadWithEqualValues_IsNotCompleted()
    {
        using LiveOptions<SampleOptions> options = _monitor.ToLiveOptions();
        OptionsSnapshot<SampleOptions> snapshot = options.Capture();

        _monitor.Reload(new SampleOptions());

        Assert.False(snapshot.Changed.IsCompleted);
    }

    [Fact]
    public void Value_WhenTheFileBecomesInvalid_StaysAtTheLastValidValue()
    {
        using LiveOptions<SampleOptions> options = _monitor.ToLiveOptions();

        _monitor.ReadError = new OptionsValidationException("", typeof(SampleOptions), ["invalid"]);

        Assert.Equal("first", options.Value.Value);
    }

    [Fact]
    public void Constructor_WithInvalidInitialValue_Throws()
    {
        _monitor.ReadError = new OptionsValidationException("", typeof(SampleOptions), ["invalid"]);

        Assert.Throws<OptionsValidationException>(_monitor.ToLiveOptions);
    }

    [Fact]
    public void Dispose_StopsListening()
    {
        LiveOptions<SampleOptions> options = _monitor.ToLiveOptions();

        options.Dispose();

        Assert.Equal(0, _monitor.ListenerCount);
    }
}
