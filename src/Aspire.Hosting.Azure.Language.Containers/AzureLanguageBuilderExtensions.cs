// Copyright (c) Luis Quintanilla. Licensed under the MIT License.
// Portions adapted from microsoft/aspire (MIT): AzureOpenAIExtensions and AzureManagedRedisExtensions.

#pragma warning disable ASPIREAZURE003 // Experimental Azure provisioning helpers used by the official Aspire integrations.

using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Azure.Provisioning;
using Azure.Provisioning.CognitiveServices;
using Azure.Provisioning.Expressions;
using Azure.Provisioning.KeyVault;
using static Azure.Provisioning.Expressions.BicepFunction;

namespace Aspire.Hosting;

/// <summary>
/// Extension methods for adding Azure AI Language resources and Language containers to an Aspire application.
/// </summary>
public static class AzureLanguageBuilderExtensions
{
    /// <summary>
    /// The built-in "Cognitive Services Language Reader" role (least privilege for Language analysis calls).
    /// </summary>
    internal static readonly RoleDefinition CognitiveServicesLanguageReader =
        new("7628b7b8-a8b2-4cdc-b46f-e9b35248918e", "CognitiveServicesLanguageReader");

    /// <summary>
    /// Adds an Azure AI Language resource (Cognitive Services account of kind <c>TextAnalytics</c>, SKU <c>S</c>).
    /// </summary>
    /// <param name="builder">The distributed application builder.</param>
    /// <param name="name">The name of the resource.</param>
    /// <returns>A resource builder for the Azure AI Language resource.</returns>
    /// <remarks>
    /// Applications that reference this resource receive <c>ConnectionStrings__{name}</c> as <c>Endpoint=https://...</c>
    /// and are granted the "Cognitive Services Language Reader" role, so they authenticate with Microsoft Entra ID.
    /// Change the SKU (for example to <c>F0</c>) with <c>ConfigureInfrastructure</c>.
    /// </remarks>
    public static IResourceBuilder<AzureLanguageResource> AddAzureLanguage(this IDistributedApplicationBuilder builder, [ResourceName] string name)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrEmpty(name);

        builder.AddAzureProvisioning();

        var resource = new AzureLanguageResource(name, ConfigureLanguageInfrastructure);
        return builder.AddResource(resource)
            .WithIconName("TextGrammarWand")
            .WithAnnotation(new DefaultRoleAssignmentsAnnotation(new HashSet<RoleDefinition> { CognitiveServicesLanguageReader }));
    }

    /// <summary>
    /// Uses the specified Azure Key Vault to store the account API key that Language containers need for billing.
    /// </summary>
    /// <param name="builder">The Azure AI Language resource builder.</param>
    /// <param name="keyVaultBuilder">The Azure Key Vault resource builder.</param>
    /// <returns>The Azure AI Language resource builder.</returns>
    /// <remarks>
    /// Without this call, a Key Vault named <c>{name}-kv</c> is created the first time a container is added.
    /// </remarks>
    public static IResourceBuilder<AzureLanguageResource> WithKeyVault(
        this IResourceBuilder<AzureLanguageResource> builder,
        IResourceBuilder<IAzureKeyVaultResource> keyVaultBuilder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(keyVaultBuilder);

        var resource = builder.Resource;
        if (resource.AutoCreatedKeyVault is { } autoCreated)
        {
            builder.ApplicationBuilder.Resources.Remove(autoCreated.Resource);
            resource.AutoCreatedKeyVault = null;
        }

        SetApiKeySecret(resource, keyVaultBuilder);
        return builder;
    }

    /// <summary>
    /// Adds an Azure AI Language container that bills against this Azure AI Language resource.
    /// </summary>
    /// <param name="builder">The Azure AI Language resource builder.</param>
    /// <param name="name">The name of the container resource.</param>
    /// <param name="kind">The Language container kind.</param>
    /// <param name="port">The host port for the container's HTTP endpoint. A random port is used when <see langword="null"/>.</param>
    /// <returns>A resource builder for the Language container.</returns>
    /// <remarks>
    /// Adding a container keeps local (key) authentication enabled on the account and stores the key in Key Vault.
    /// The container's license agreement is accepted on your behalf by setting <c>Eula=accept</c>.
    /// </remarks>
    public static IResourceBuilder<AzureLanguageContainerResource> AddLanguageContainer(
        this IResourceBuilder<AzureLanguageResource> builder,
        [ResourceName] string name,
        AzureLanguageContainerKind kind,
        int? port = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrEmpty(name);

        var language = builder.Resource;
        if (language.ApiKeySecret is null)
        {
            var keyVault = builder.ApplicationBuilder.AddAzureKeyVault($"{language.Name}-kv")
                .WithParentRelationship(language);
            language.AutoCreatedKeyVault = keyVault;
            SetApiKeySecret(language, keyVault);
        }

        var container = new AzureLanguageContainerResource(name, kind);
        language.AddContainer(container);

        var apiKeySecret = language.ApiKeySecret!;
        return AddContainerCore(builder.ApplicationBuilder, container, port)
            .WithEnvironment(context =>
            {
                context.EnvironmentVariables["Billing"] = language.Endpoint;
                context.EnvironmentVariables["ApiKey"] = apiKeySecret;
            })
            .WithParentRelationship(language)
            .WaitFor(builder);
    }

    /// <summary>
    /// Adds an Azure AI Language PII detection and redaction container that bills against this Azure AI Language resource.
    /// </summary>
    /// <param name="builder">The Azure AI Language resource builder.</param>
    /// <param name="name">The name of the container resource.</param>
    /// <param name="port">The host port for the container's HTTP endpoint. A random port is used when <see langword="null"/>.</param>
    /// <returns>A resource builder for the PII container.</returns>
    public static IResourceBuilder<AzureLanguageContainerResource> AddPiiContainer(
        this IResourceBuilder<AzureLanguageResource> builder,
        [ResourceName] string name,
        int? port = null)
        => builder.AddLanguageContainer(name, AzureLanguageContainerKind.Pii, port);

    /// <summary>
    /// Adds an Azure AI Language container that bills against an existing Language resource you supply
    /// by endpoint and API key, without provisioning anything.
    /// </summary>
    /// <param name="builder">The distributed application builder.</param>
    /// <param name="name">The name of the container resource.</param>
    /// <param name="kind">The Language container kind.</param>
    /// <param name="billingEndpoint">A parameter containing the Language resource endpoint (the billing URI).</param>
    /// <param name="apiKey">A secret parameter containing the Language resource API key.</param>
    /// <param name="port">The host port for the container's HTTP endpoint. A random port is used when <see langword="null"/>.</param>
    /// <returns>A resource builder for the Language container.</returns>
    public static IResourceBuilder<AzureLanguageContainerResource> AddAzureLanguageContainer(
        this IDistributedApplicationBuilder builder,
        [ResourceName] string name,
        AzureLanguageContainerKind kind,
        IResourceBuilder<ParameterResource> billingEndpoint,
        IResourceBuilder<ParameterResource> apiKey,
        int? port = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(billingEndpoint);
        ArgumentNullException.ThrowIfNull(apiKey);

        var container = new AzureLanguageContainerResource(name, kind);
        return AddContainerCore(builder, container, port)
            .WithEnvironment("Billing", billingEndpoint)
            .WithEnvironment("ApiKey", apiKey);
    }

    private static IResourceBuilder<AzureLanguageContainerResource> AddContainerCore(
        IDistributedApplicationBuilder builder,
        AzureLanguageContainerResource container,
        int? port)
    {
        var (image, tag) = AzureLanguageContainerImageTags.Get(container.Kind);

        return builder.AddResource(container)
            .WithImage(image, tag)
            .WithImageRegistry(AzureLanguageContainerImageTags.Registry)
            .WithHttpEndpoint(port: port, targetPort: AzureLanguageContainerResource.DefaultContainerPort, name: AzureLanguageContainerResource.PrimaryEndpointName)
            .WithEnvironment("Eula", "accept")
            .WithHttpHealthCheck("/ready", endpointName: AzureLanguageContainerResource.PrimaryEndpointName)
            .WithIconName("ShieldTask");
    }

    private static void SetApiKeySecret(AzureLanguageResource resource, IResourceBuilder<IAzureKeyVaultResource> keyVaultBuilder)
    {
        var secret = keyVaultBuilder.Resource.GetSecret($"apikey--{resource.Name}");
        secret.SecretOwner = resource;
        resource.ApiKeySecret = secret;
    }


    private static void ConfigureLanguageInfrastructure(AzureResourceInfrastructure infrastructure)
    {
        var language = (AzureLanguageResource)infrastructure.AspireResource;

        var account = AzureProvisioningResource.CreateExistingOrNewProvisionableResource(infrastructure,
            (identifier, name) =>
            {
                var existing = CognitiveServicesAccount.FromExisting(identifier);
                existing.Name = name;
                return existing;
            },
            infra => new CognitiveServicesAccount(infra.AspireResource.GetBicepIdentifier())
            {
                Kind = "TextAnalytics",
                Sku = new CognitiveServicesSku { Name = "S" },
                Properties = new CognitiveServicesAccountProperties
                {
                    // A custom subdomain is required for Entra auth and for the container billing URI.
                    CustomSubDomainName = ToLower(Take(Concat(infra.AspireResource.Name, GetUniqueString(GetResourceGroup().Id)), 24)),
                    PublicNetworkAccess = ServiceAccountPublicNetworkAccess.Enabled,
                    // Containers require key auth for billing; otherwise stay Entra-only.
                    DisableLocalAuth = !language.RequiresKeyAuthentication,
                },
                Tags = { { "aspire-resource-name", infra.AspireResource.Name } },
            });

        infrastructure.Add(new ProvisioningOutput("connectionString", typeof(string))
        {
            Value = Interpolate($"Endpoint={account.Properties.Endpoint}"),
        });

        infrastructure.Add(new ProvisioningOutput("endpoint", typeof(string))
        {
            Value = account.Properties.Endpoint.ToBicepExpression(),
        });

        // Outputs used to externalize role assignments.
        infrastructure.Add(new ProvisioningOutput("name", typeof(string)) { Value = account.Name.ToBicepExpression() });
        infrastructure.Add(new ProvisioningOutput("id", typeof(string)) { Value = account.Id.ToBicepExpression() });

        if (language.RequiresKeyAuthentication && language.ApiKeySecret is { } apiKeySecret)
        {
            var keyVaultName = apiKeySecret.Resource.NameOutputReference.AsProvisioningParameter(infrastructure);
            var keyVault = KeyVaultService.FromExisting("keyVault");
            keyVault.Name = keyVaultName;
            infrastructure.Add(keyVault);

            // The key is written straight into Key Vault and is never a deployment output.
            infrastructure.Add(new KeyVaultSecret("apiKey")
            {
                Parent = keyVault,
                Name = apiKeySecret.SecretName,
                Properties = new SecretProperties { Value = account.GetKeys().Key1 },
            });
        }
    }
}
