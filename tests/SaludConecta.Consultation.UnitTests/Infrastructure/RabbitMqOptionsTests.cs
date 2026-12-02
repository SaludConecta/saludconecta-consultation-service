using SaludConecta.Consultation.Infrastructure.Messaging;
using Xunit;

namespace SaludConecta.Consultation.UnitTests.Infrastructure;

public sealed class RabbitMqOptionsTests
{
    [Fact]
    public void Should_UsePlainAmqpAndDefaultVirtualHost_When_DefaultsAreKept()
    {
        var factory = new RabbitMqOptions().CreateConnectionFactory("test-client");

        Assert.Equal("/", factory.VirtualHost);
        Assert.False(factory.Ssl.Enabled);
        Assert.Equal("test-client", factory.ClientProvidedName);
    }

    [Fact]
    public void Should_EnableTlsWithHostAsServerName_When_HostedBrokerIsConfigured()
    {
        var options = new RabbitMqOptions
        {
            Host = "broker.example.test",
            Port = 5671,
            Username = "user",
            Password = "secret",
            VirtualHost = "user",
            UseTls = true
        };

        var factory = options.CreateConnectionFactory("test-client");

        Assert.Equal("broker.example.test", factory.HostName);
        Assert.Equal(5671, factory.Port);
        Assert.Equal("user", factory.VirtualHost);
        Assert.True(factory.Ssl.Enabled);
        Assert.Equal("broker.example.test", factory.Ssl.ServerName);
    }
}
