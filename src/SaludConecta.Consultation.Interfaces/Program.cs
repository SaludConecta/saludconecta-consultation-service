using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using SaludConecta.Consultation.Application;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Infrastructure;
using SaludConecta.Consultation.Infrastructure.Persistence;
using SaludConecta.Consultation.Interfaces.Middleware;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        options.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
    })
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var correlationId = context.HttpContext.RequestServices
                .GetService<ICorrelationContext>()?.CorrelationId ?? context.HttpContext.TraceIdentifier;

            var errors = context.ModelState
                .Where(kvp => kvp.Value?.Errors.Count > 0)
                .ToDictionary(
                    kvp => kvp.Key,
                    kvp => kvp.Value!.Errors.Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? "Valor inválido." : e.ErrorMessage).ToArray());

            var problem = new Dictionary<string, object?>
            {
                ["type"] = "https://saludconecta.pe/errors/validation",
                ["title"] = "Solicitud inválida",
                ["status"] = StatusCodes.Status400BadRequest,
                ["detail"] = "Uno o más parámetros de la solicitud son inválidos.",
                ["instance"] = context.HttpContext.Request.Path.Value,
                ["correlationId"] = correlationId,
                ["errors"] = errors
            };

            return new ObjectResult(problem)
            {
                StatusCode = StatusCodes.Status400BadRequest,
                ContentTypes = { "application/problem+json" }
            };
        };
    });

builder.Services.AddOpenApi();

var authSection = builder.Configuration.GetSection("Auth");
var issuer = authSection["Issuer"] ?? "saludconecta-iam";
var audience = authSection["Audience"] ?? "saludconecta-api";
var jwksUrl = authSection["JwksUrl"] ?? "http://localhost:5101/.well-known/jwks.json";

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.RequireHttpsMetadata = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = issuer,
            ValidateAudience = true,
            ValidAudience = audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            RoleClaimType = "role",
            NameClaimType = "sub",
            IssuerSigningKeyResolver = (_, _, _, _) =>
            {
                try
                {
                    using var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
                    var jwksJson = httpClient.GetStringAsync(jwksUrl).GetAwaiter().GetResult();
                    var keySet = new JsonWebKeySet(jwksJson);
                    return keySet.GetSigningKeys();
                }
                catch
                {
                    return Array.Empty<SecurityKey>();
                }
            }
        };

        options.Events = new JwtBearerEvents
        {
            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/problem+json";
                var correlationId = context.HttpContext.TraceIdentifier;
                await context.Response.WriteAsJsonAsync(new
                {
                    type = "https://saludconecta.pe/errors/unauthorized",
                    title = "No autenticado",
                    status = StatusCodes.Status401Unauthorized,
                    detail = "Se requiere un token JWT válido.",
                    instance = context.Request.Path.Value,
                    correlationId
                });
            },
            OnForbidden = async context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/problem+json";
                var correlationId = context.HttpContext.TraceIdentifier;
                await context.Response.WriteAsJsonAsync(new
                {
                    type = "https://saludconecta.pe/errors/forbidden",
                    title = "Acceso denegado",
                    status = StatusCodes.Status403Forbidden,
                    detail = "No tiene permisos suficientes para acceder a este recurso.",
                    instance = context.Request.Path.Value,
                    correlationId
                });
            }
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddConsultationApplication();
builder.Services.AddConsultationInfrastructure(builder.Configuration);

var app = builder.Build();

if (app.Configuration.GetValue<bool>("Database:AutoMigrate"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<ConsultationDbContext>();
    await db.Database.MigrateAsync();
    await GlossarySeeder.SeedAsync(db);
}

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<GlobalExceptionMiddleware>();

app.MapOpenApi();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/openapi/v1.json", "SaludConecta Consultation API v1");
    options.RoutePrefix = "swagger";
});

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "consultation-service" }));
app.MapControllers();

app.Run();

public partial class Program
{
}
