// Copyright (c) Luis Quintanilla. Licensed under the MIT License.

namespace Aspire.Hosting.ApplicationModel;

/// <summary>
/// An Azure AI Language container (for example, PII redaction) running locally or in your own environment.
/// The container reports usage to an Azure Language resource for billing; text is processed in the container.
/// </summary>
/// <param name="name">The name of the resource.</param>
/// <param name="kind">The Language container kind.</param>
public class AzureLanguageContainerResource(string name, AzureLanguageContainerKind kind)
    : ContainerResource(name), IResourceWithConnectionString
{
    internal const string PrimaryEndpointName = "http";
    internal const int DefaultContainerPort = 5000;

    private EndpointReference? _primaryEndpoint;

    /// <summary>
    /// Gets the Language container kind.
    /// </summary>
    public AzureLanguageContainerKind Kind { get; } = kind;

    /// <summary>
    /// Gets the primary HTTP endpoint of the container.
    /// </summary>
    public EndpointReference PrimaryEndpoint => _primaryEndpoint ??= new(this, PrimaryEndpointName);

    /// <summary>
    /// Gets the endpoint URI expression for the container, for example <c>http://localhost:12345</c>.
    /// </summary>
    public ReferenceExpression UriExpression =>
        ReferenceExpression.Create($"{PrimaryEndpoint.Property(EndpointProperty.Url)}");

    /// <summary>
    /// Gets the connection string expression, <c>Endpoint={uri}</c>.
    /// </summary>
    /// <remarks>
    /// The connection string never contains the billing API key: the container does not authenticate callers.
    /// </remarks>
    public ReferenceExpression ConnectionStringExpression =>
        ReferenceExpression.Create($"Endpoint={UriExpression}");

    IEnumerable<KeyValuePair<string, ReferenceExpression>> IResourceWithConnectionString.GetConnectionProperties()
    {
        yield return new("Uri", UriExpression);
    }
}
