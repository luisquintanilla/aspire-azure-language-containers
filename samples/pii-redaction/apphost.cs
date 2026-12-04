#:package Aspire.Hosting.AppHost@17.0.0
#:package Aspire.Hosting.Dotnet@17.0.0
#:project ../../src/Aspire.Hosting.Azure.Language.Containers/Aspire.Hosting.Azure.Language.Containers.csproj
#:property UserSecretsId=aspire-azure-language-containers-pii

var builder = DistributedApplication.CreateBuilder(args);

// "Container" (default): text is analyzed by the PII container on your machine; only usage is reported to Azure for billing.
// "Cloud": text is sent to the Azure AI Language service, authenticated with Microsoft Entra ID.
var cloud = string.Equals(builder.Configuration["Language:Mode"], "Cloud", StringComparison.OrdinalIgnoreCase);

var language = builder.AddAzureLanguage("language");

var api = builder.AddDotnetProject("api", "./api/api.cs")
    .WithHttpHealthCheck("/health");

if (cloud)
{
    api.WithReference(language, "language").WaitFor(language);
}
else
{
    var pii = language.AddPiiContainer("pii");
    api.WithReference(pii, "language").WaitFor(pii);
}

builder.Build().Run();
