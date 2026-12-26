using DeskDuck.Core.Features.Notifications;

namespace DeskDuck.Core.UnitTests.Notifications;

public sealed class BrokerOptionsTests
{
    // Without TLS, the password must never leave this computer.
    [Theory]
    [InlineData("localhost", true)]
    [InlineData("LOCALHOST", true)]
    [InlineData(" localhost ", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("127.1.2.3", true)]
    [InlineData("::1", true)]
    [InlineData("[::1]", true)]
    [InlineData("192.168.1.20", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("rabbit.example.com", false)]
    [InlineData("localhost.example.com", false)]
    [InlineData("127.0.0.1.example.com", false)]
    [InlineData("", false)]
    public void WithoutTls_OnlyThisComputerIsAllowed(string hostName, bool isAllowed) =>
        Assert.Equal(isAllowed, new BrokerOptions { HostName = hostName }.IsConnectionAllowed());

    [Fact]
    public void TlsOrAnExplicitPermission_AllowsOtherComputers()
    {
        BrokerOptions options = new() { HostName = "rabbit.example.com" };

        Assert.True((options with { UseTls = true }).IsConnectionAllowed());
        Assert.True((options with { AllowUnencryptedNetwork = true }).IsConnectionAllowed());
    }

    [Fact]
    public void Options_AsText_DoNotContainThePassword()
    {
        string text = new BrokerOptions { Password = "secret", HostName = "rabbit", UseTls = true }.ToString();

        Assert.DoesNotContain("secret", text, StringComparison.Ordinal);
        Assert.Contains("rabbit:5672", text, StringComparison.Ordinal);
        Assert.Contains("Tls = True", text, StringComparison.Ordinal);
    }
}
