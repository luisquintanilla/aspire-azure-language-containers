#:sdk Microsoft.NET.Sdk.Web
#:package Azure.AI.TextAnalytics@5.3.0
#:package Azure.Identity@1.21.0
#:package OpenTelemetry.Extensions.Hosting@1.21.0
#:package OpenTelemetry.Exporter.OpenTelemetryProtocol@1.21.0
#:package OpenTelemetry.Instrumentation.AspNetCore@1.21.0
#:package OpenTelemetry.Instrumentation.Http@1.21.0

using System.Data.Common;
using System.Text.Json.Serialization;
using Azure;
using Azure.AI.TextAnalytics;
using Azure.Identity;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

// Minimal inline OpenTelemetry so the Aspire dashboard shows logs, traces, and metrics (no ServiceDefaults project).
builder.Logging.AddOpenTelemetry(o => { o.IncludeScopes = true; o.IncludeFormattedMessage = true; });
var otel = builder.Services.AddOpenTelemetry()
    .WithMetrics(m => m.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation())
    .WithTracing(t => t.AddSource(builder.Environment.ApplicationName)
        .AddAspNetCoreInstrumentation(a => a.Filter = ctx => ctx.Request.Path != "/health")
        .AddHttpClientInstrumentation());
if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
{
    otel.UseOtlpExporter();
}

// File-based apps are AOT-enabled by default, so JSON uses source generation instead of reflection.
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Insert(0, ApiJsonContext.Default));
builder.Services.AddHealthChecks();
builder.Services.AddSingleton(sp => CreateClient(sp.GetRequiredService<IConfiguration>()));

var app = builder.Build();

app.MapHealthChecks("/health");

app.MapPost("/redact", async (RedactRequest request, TextAnalyticsClient client, ILogger<Program> logger, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Text))
    {
        return Results.BadRequest(new ErrorResponse("text is required"));
    }

    PiiEntityCollection result = await client.RecognizePiiEntitiesAsync(request.Text, request.Language ?? "en", cancellationToken: ct);

    // Never log or return the original entity text: only counts and categories.
    var entities = result.Select(e => new RedactedEntity(e.Category.ToString(), e.ConfidenceScore, e.Offset, e.Length)).ToArray();
    logger.LogInformation("Redacted {EntityCount} entities in categories {Categories}",
        entities.Length, string.Join(",", entities.Select(e => e.Category).Distinct()));

    return Results.Ok(new RedactResponse(result.RedactedText, entities));
});

app.Run();

static TextAnalyticsClient CreateClient(IConfiguration configuration)
{
    var connectionString = configuration.GetConnectionString("language")
        ?? throw new InvalidOperationException("Missing connection string 'language'.");

    var csb = new DbConnectionStringBuilder { ConnectionString = connectionString };
    if (!csb.TryGetValue("Endpoint", out var value) || !Uri.TryCreate(value?.ToString(), UriKind.Absolute, out var endpoint))
    {
        throw new InvalidOperationException("Connection string 'language' must contain a valid Endpoint.");
    }

    // The container does not authenticate callers (it only uses its own key for billing),
    // but the SDK requires a credential, so a placeholder is used over plain HTTP.
    return endpoint.Scheme == Uri.UriSchemeHttp
        ? new TextAnalyticsClient(endpoint, new AzureKeyCredential("not-used"))
        : new TextAnalyticsClient(endpoint, new DefaultAzureCredential());
}

record RedactRequest(string Text, string? Language);
record RedactedEntity(string Category, double ConfidenceScore, int Offset, int Length);
record RedactResponse(string RedactedText, RedactedEntity[] Entities);
record ErrorResponse(string Error);

[JsonSerializable(typeof(RedactRequest))]
[JsonSerializable(typeof(RedactResponse))]
[JsonSerializable(typeof(ErrorResponse))]
partial class ApiJsonContext : JsonSerializerContext;
