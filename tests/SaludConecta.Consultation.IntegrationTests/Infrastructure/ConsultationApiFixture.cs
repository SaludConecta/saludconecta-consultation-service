using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Moq;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Infrastructure.Persistence;
using Testcontainers.PostgreSql;
using Xunit;

namespace SaludConecta.Consultation.IntegrationTests.Infrastructure;

public sealed class TestJwtTokenGenerator : IDisposable
{
    private readonly RSA _rsa;
    public RsaSecurityKey SecurityKey { get; }

    public TestJwtTokenGenerator()
    {
        _rsa = RSA.Create(2048);
        SecurityKey = new RsaSecurityKey(_rsa) { KeyId = "test-key-1" };
    }

    public string CreateToken(
        Guid actorId,
        string role,
        Guid? patientId = null,
        Guid? establishmentId = null)
    {
        var claims = new List<Claim>
        {
            new("sub", actorId.ToString()),
            new("role", role),
            new("sid", Guid.NewGuid().ToString())
        };

        if (patientId.HasValue)
        {
            claims.Add(new Claim("patientId", patientId.Value.ToString()));
        }

        if (establishmentId.HasValue)
        {
            claims.Add(new Claim("establishmentId", establishmentId.Value.ToString()));
        }

        var credentials = new SigningCredentials(SecurityKey, SecurityAlgorithms.RsaSha256);
        var token = new JwtSecurityToken(
            issuer: "saludconecta-iam",
            audience: "saludconecta-api",
            claims: claims,
            notBefore: DateTime.UtcNow.AddMinutes(-1),
            expires: DateTime.UtcNow.AddMinutes(10),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public void Dispose() => _rsa.Dispose();
}

public sealed class ConsultationApiFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("consultation_test_db")
        .WithUsername("consultation_user")
        .WithPassword("consultation_local")
        .Build();

    public TestJwtTokenGenerator TokenGenerator { get; } = new();
    public Mock<IIamClient> IamClientMock { get; } = new();
    public Mock<IConsentClient> ConsentClientMock { get; } = new();
    public Mock<IIntegrationClient> IntegrationClientMock { get; } = new();
    public WebApplicationFactory<Program> Factory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        Factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.UseSetting("ConnectionStrings:Default", _postgres.GetConnectionString());
                builder.UseSetting("RabbitMq:Enabled", "false");
                builder.UseSetting("Database:AutoMigrate", "false");
                builder.UseSetting("Auth:Issuer", "saludconecta-iam");
                builder.UseSetting("Auth:Audience", "saludconecta-api");
                builder.UseSetting("Assistant:Provider", "Fake");

                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<DbContextOptions<ConsultationDbContext>>();
                    services.AddDbContext<ConsultationDbContext>(options =>
                        options.UseNpgsql(_postgres.GetConnectionString()));

                    services.RemoveAll<IIamClient>();
                    services.RemoveAll<IConsentClient>();
                    services.RemoveAll<IIntegrationClient>();

                    services.AddSingleton(IamClientMock.Object);
                    services.AddSingleton(ConsentClientMock.Object);
                    services.AddSingleton(IntegrationClientMock.Object);

                    services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                    {
                        options.TokenValidationParameters.IssuerSigningKeyResolver = null;
                        options.TokenValidationParameters.IssuerSigningKey = TokenGenerator.SecurityKey;
                    });
                });
            });

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ConsultationDbContext>();
        await db.Database.MigrateAsync();
        await GlossarySeeder.SeedAsync(db);
    }

    public HttpClient CreateAuthenticatedClient(
        Guid actorId,
        string role,
        Guid? patientId = null,
        Guid? establishmentId = null)
    {
        var client = Factory.CreateClient();
        var token = TokenGenerator.CreateToken(actorId, role, patientId, establishmentId);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        TokenGenerator.Dispose();
        await _postgres.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class ConsultationIntegrationCollection : ICollectionFixture<ConsultationApiFixture>
{
    public const string Name = "ConsultationIntegration";
}
