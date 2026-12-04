// Copyright (c) Luis Quintanilla. Licensed under the MIT License.

namespace Aspire.Hosting.ApplicationModel;

/// <summary>
/// Default container images for the Azure AI Language containers.
/// </summary>
/// <remarks>
/// Tags are pinned to CPU/amd64 builds published on MCR. Override with <c>WithImageTag</c>.
/// List available tags at <c>https://mcr.microsoft.com/v2/azure-cognitive-services/textanalytics/{image}/tags/list</c>.
/// </remarks>
internal static class AzureLanguageContainerImageTags
{
    public const string Registry = "mcr.microsoft.com";

    public const string PiiImage = "azure-cognitive-services/textanalytics/pii";
    public const string PiiTag = "1.1.186332672-onprem-amd64";

    public const string NerImage = "azure-cognitive-services/textanalytics/ner";
    public const string NerTag = "1.1.186332967-onprem-amd64";

    public const string LanguageImage = "azure-cognitive-services/textanalytics/language";
    public const string LanguageTag = "3.0.185156281-onprem-3e427f0";

    public const string HealthcareImage = "azure-cognitive-services/textanalytics/healthcare";
    public const string HealthcareTag = "3.0.190683490-latin-onprem-amd64";

    public static (string Image, string Tag) Get(AzureLanguageContainerKind kind) => kind switch
    {
        AzureLanguageContainerKind.Pii => (PiiImage, PiiTag),
        AzureLanguageContainerKind.NamedEntityRecognition => (NerImage, NerTag),
        AzureLanguageContainerKind.LanguageDetection => (LanguageImage, LanguageTag),
        AzureLanguageContainerKind.TextAnalyticsForHealth => (HealthcareImage, HealthcareTag),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown Azure Language container kind."),
    };
}
