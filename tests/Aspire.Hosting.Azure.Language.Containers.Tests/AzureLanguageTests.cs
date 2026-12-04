// Copyright (c) Luis Quintanilla. Licensed under the MIT License.

using Aspire.Hosting.Azure;

namespace Aspire.Hosting.Azure.Language.Containers.Tests;

public class AzureLanguageTests
{
    private const string LanguageReaderRoleId = "7628b7b8-a8b2-4cdc-b46f-e9b35248918e";

    [Fact]
    public void CloudOnlyAccountDisablesLocalAuthAndHasNoKeyVault()
    {
        var builder = DistributedApplication.CreateBuilder();
        var language = builder.AddAzureLanguage("language");

        var bicep = language.Resource.GetBicepTemplateString();

        Assert.Contains("kind: 'TextAnalytics'", bicep);
        Assert.Contains("name: 'S'", bicep);
        Assert.Contains("disableLocalAuth: true", bicep);
        Assert.Contains("customSubDomainName:", bicep);
        Assert.DoesNotContain("listKeys", bicep);
        Assert.DoesNotContain("Microsoft.KeyVault", bicep);
        Assert.Null(language.Resource.ApiKeySecret);
        Assert.DoesNotContain(builder.Resources, r => r is IAzureKeyVaultResource);
    }

    [Fact]
    public void ReferencingAppsGetLanguageReaderRole()
    {
        var builder = DistributedApplication.CreateBuilder();
        var language = builder.AddAzureLanguage("language");

        var annotation = Assert.Single(language.Resource.Annotations.OfType<DefaultRoleAssignmentsAnnotation>());
        var role = Assert.Single(annotation.Roles);
        Assert.Equal(LanguageReaderRoleId, role.Id);
    }

    [Fact]
    public void AddingContainerEnablesKeyAuthAndStoresKeyOnlyInKeyVault()
    {
        var builder = DistributedApplication.CreateBuilder();
        var language = builder.AddAzureLanguage("language");
        language.AddPiiContainer("pii");

        var bicep = language.Resource.GetBicepTemplateString();

        Assert.Contains("disableLocalAuth: false", bicep);
        Assert.Contains("resource apiKey 'Microsoft.KeyVault/vaults/secrets", bicep);
        Assert.Contains("name: 'apikey--language'", bicep);
        Assert.Contains("value: language.listKeys().key1", bicep);

        // The key must never be a deployment output.
        var outputs = bicep.Split('\n').Where(l => l.TrimStart().StartsWith("output ", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(outputs);
        Assert.DoesNotContain(outputs, o => o.Contains("listKeys", StringComparison.Ordinal) || o.Contains("key1", StringComparison.Ordinal));

        var keyVault = Assert.Single(builder.Resources.OfType<IAzureKeyVaultResource>());
        Assert.Equal("language-kv", keyVault.Name);
        Assert.Equal("apikey--language", language.Resource.ApiKeySecret!.SecretName);
        Assert.Same(language.Resource, language.Resource.ApiKeySecret.SecretOwner);
    }

    [Fact]
    public void AddingTwoContainersCreatesOneKeyVault()
    {
        var builder = DistributedApplication.CreateBuilder();
        var language = builder.AddAzureLanguage("language");
        language.AddPiiContainer("pii");
        language.AddLanguageContainer("ner", AzureLanguageContainerKind.NamedEntityRecognition);

        Assert.Single(builder.Resources.OfType<IAzureKeyVaultResource>());
        Assert.Equal(2, language.Resource.Containers.Count);
    }

    [Fact]
    public void WithKeyVaultReplacesAutoCreatedVault()
    {
        var builder = DistributedApplication.CreateBuilder();
        var vault = builder.AddAzureKeyVault("shared-kv");
        var language = builder.AddAzureLanguage("language");
        language.AddPiiContainer("pii");
        language.WithKeyVault(vault);

        var keyVault = Assert.Single(builder.Resources.OfType<IAzureKeyVaultResource>());
        Assert.Same(vault.Resource, keyVault);
        Assert.Same(vault.Resource, language.Resource.ApiKeySecret!.Resource);
    }

    [Fact]
    public async Task ContainerIsConfiguredForBillingWithoutLeakingKey()
    {
        var builder = DistributedApplication.CreateBuilder();
        var language = builder.AddAzureLanguage("language");
        var pii = language.AddPiiContainer("pii");

        var image = Assert.Single(pii.Resource.Annotations.OfType<ContainerImageAnnotation>());
        Assert.Equal("mcr.microsoft.com", image.Registry);
        Assert.Equal("azure-cognitive-services/textanalytics/pii", image.Image);
        Assert.False(string.IsNullOrEmpty(image.Tag));

        var endpoint = Assert.Single(pii.Resource.Annotations.OfType<EndpointAnnotation>());
        Assert.Equal("http", endpoint.Name);
        Assert.Equal(5000, endpoint.TargetPort);
        Assert.False(endpoint.IsExternal);

        var env = await GetEnvironmentAsync(pii.Resource);
        Assert.Equal("accept", env["Eula"]);
        var billing = Assert.IsType<BicepOutputReference>(env["Billing"]);
        Assert.Equal("endpoint", billing.Name);
        Assert.Same(language.Resource, billing.Resource);
        var apiKey = Assert.IsAssignableFrom<IAzureKeyVaultSecretReference>(env["ApiKey"]);
        Assert.Equal("apikey--language", apiKey.SecretName);

        Assert.Empty(pii.Resource.Annotations.OfType<CommandLineArgsCallbackAnnotation>());
        Assert.Equal("Endpoint={pii.bindings.http.url}", pii.Resource.ConnectionStringExpression.ValueExpression);
        Assert.Contains(pii.Resource.Annotations.OfType<HealthCheckAnnotation>(), _ => true);
    }

    [Fact]
    public void LanguageConnectionStringIsEndpointOutput()
    {
        var builder = DistributedApplication.CreateBuilder();
        var language = builder.AddAzureLanguage("language");

        Assert.Equal("{language.outputs.connectionString}", language.Resource.ConnectionStringExpression.ValueExpression);
        Assert.Contains("output connectionString string = 'Endpoint=${language.properties.endpoint}'", language.Resource.GetBicepTemplateString());
    }

    [Fact]
    public void ExistingAccountIsReferencedNotCreated()
    {
        var builder = DistributedApplication.CreateBuilder();
        var accountName = builder.AddParameter("language-name");
        var language = builder.AddAzureLanguage("language").AsExisting(accountName, resourceGroupParameter: null);
        language.AddPiiContainer("pii");

        var bicep = language.Resource.GetBicepTemplateString();

        Assert.Contains("existing = {", bicep);
        Assert.DoesNotContain("disableLocalAuth", bicep);
        Assert.Contains("value: language.listKeys().key1", bicep);
    }

    [Fact]
    public async Task ParameterBasedContainerProvisionsNothing()
    {
        var builder = DistributedApplication.CreateBuilder();
        var endpoint = builder.AddParameter("language-endpoint");
        var key = builder.AddParameter("language-key", secret: true);

        var pii = builder.AddAzureLanguageContainer("pii", AzureLanguageContainerKind.Pii, endpoint, key);

        Assert.DoesNotContain(builder.Resources, r => r is AzureProvisioningResource);
        var env = await GetEnvironmentAsync(pii.Resource);
        Assert.Same(endpoint.Resource, env["Billing"]);
        Assert.Same(key.Resource, env["ApiKey"]);
        Assert.Equal("accept", env["Eula"]);
    }

    [Theory]
    [InlineData(AzureLanguageContainerKind.Pii, "azure-cognitive-services/textanalytics/pii")]
    [InlineData(AzureLanguageContainerKind.NamedEntityRecognition, "azure-cognitive-services/textanalytics/ner")]
    [InlineData(AzureLanguageContainerKind.LanguageDetection, "azure-cognitive-services/textanalytics/language")]
    [InlineData(AzureLanguageContainerKind.TextAnalyticsForHealth, "azure-cognitive-services/textanalytics/healthcare")]
    public void KindMapsToImage(AzureLanguageContainerKind kind, string expectedImage)
    {
        var builder = DistributedApplication.CreateBuilder();
        var container = builder.AddAzureLanguage("language").AddLanguageContainer("c", kind);

        var image = Assert.Single(container.Resource.Annotations.OfType<ContainerImageAnnotation>());
        Assert.Equal(expectedImage, image.Image);
    }

    private static async Task<Dictionary<string, object>> GetEnvironmentAsync(IResource resource)
    {
        var context = new EnvironmentCallbackContext(new DistributedApplicationExecutionContext(DistributedApplicationOperation.Publish));
        foreach (var callback in resource.Annotations.OfType<EnvironmentCallbackAnnotation>())
        {
            await callback.Callback(context);
        }

        return context.EnvironmentVariables.ToDictionary(kvp => kvp.Key, kvp => kvp.Value);
    }
}
