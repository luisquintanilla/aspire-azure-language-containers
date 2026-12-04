// Copyright (c) Luis Quintanilla. Licensed under the MIT License.
// Portions adapted from microsoft/aspire (MIT): AzureOpenAIResource.

using Aspire.Hosting.Azure;
using Azure.Provisioning.CognitiveServices;
using Azure.Provisioning.Primitives;

namespace Aspire.Hosting.ApplicationModel;

/// <summary>
/// Represents an Azure AI Language resource (a Cognitive Services account of kind <c>TextAnalytics</c>).
/// </summary>
/// <remarks>
/// When one or more Language containers are attached, local (key) authentication stays enabled because
/// disconnected-billing containers require an API key. The key is written to Azure Key Vault and is never
/// emitted as a deployment output. Without containers, local authentication is disabled and callers use Microsoft Entra ID.
/// </remarks>
/// <param name="name">The name of the resource.</param>
/// <param name="configureInfrastructure">Configures the underlying Azure resource using Azure.Provisioning.</param>
public class AzureLanguageResource(string name, Action<AzureResourceInfrastructure> configureInfrastructure)
    : AzureProvisioningResource(name, configureInfrastructure), IResourceWithConnectionString
{
    private readonly List<AzureLanguageContainerResource> _containers = [];

    /// <inheritdoc/>
    public override string ResourceTypeDisplayName => "Azure AI Language";

    /// <summary>
    /// Gets the "connectionString" output reference (<c>Endpoint={endpoint}</c>).
    /// </summary>
    public BicepOutputReference ConnectionString => new("connectionString", this);

    /// <summary>
    /// Gets the service endpoint output reference, for example <c>https://{subdomain}.cognitiveservices.azure.com/</c>.
    /// </summary>
    public BicepOutputReference Endpoint => new("endpoint", this);

    /// <summary>
    /// Gets the "name" output reference for the resource.
    /// </summary>
    public BicepOutputReference NameOutputReference => new("name", this);

    /// <summary>
    /// Gets the "id" output reference for the resource.
    /// </summary>
    public BicepOutputReference Id => new("id", this);

    /// <summary>
    /// Gets the endpoint URI expression.
    /// </summary>
    public ReferenceExpression UriExpression => ReferenceExpression.Create($"{Endpoint}");

    /// <summary>
    /// Gets the connection string expression.
    /// </summary>
    public ReferenceExpression ConnectionStringExpression => ReferenceExpression.Create($"{ConnectionString}");

    /// <summary>
    /// Gets the Key Vault secret that holds the account API key used by attached containers for billing,
    /// or <see langword="null"/> when no container is attached.
    /// </summary>
    public IAzureKeyVaultSecretReference? ApiKeySecret { get; internal set; }

    /// <summary>
    /// Gets the Language containers that bill against this resource.
    /// </summary>
    public IReadOnlyList<AzureLanguageContainerResource> Containers => _containers;

    /// <summary>
    /// Gets a value indicating whether local (key) authentication must remain enabled.
    /// </summary>
    public bool RequiresKeyAuthentication => _containers.Count > 0;

    internal IResourceBuilder<IAzureKeyVaultResource>? AutoCreatedKeyVault { get; set; }

    internal void AddContainer(AzureLanguageContainerResource container) => _containers.Add(container);

    /// <inheritdoc/>
    public override ProvisionableResource AddAsExistingResource(AzureResourceInfrastructure infra)
    {
        var bicepIdentifier = this.GetBicepIdentifier();
        var existing = infra.GetProvisionableResources()
            .OfType<CognitiveServicesAccount>()
            .SingleOrDefault(account => account.BicepIdentifier == bicepIdentifier);

        if (existing is not null)
        {
            return existing;
        }

        var account = CognitiveServicesAccount.FromExisting(bicepIdentifier);

        if (!TryApplyExistingResourceAnnotation(this, infra, account))
        {
            account.Name = NameOutputReference.AsProvisioningParameter(infra);
        }

        infra.Add(account);
        return account;
    }

    IEnumerable<KeyValuePair<string, ReferenceExpression>> IResourceWithConnectionString.GetConnectionProperties()
    {
        yield return new("Uri", UriExpression);
    }
}
