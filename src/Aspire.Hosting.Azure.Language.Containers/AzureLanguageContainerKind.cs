// Copyright (c) Luis Quintanilla. Licensed under the MIT License.

namespace Aspire.Hosting.ApplicationModel;

/// <summary>
/// The Azure AI Language container images supported by this library.
/// </summary>
/// <remarks>
/// Only <see cref="Pii"/> is validated end to end by the sample in this repository.
/// The other kinds share the same billing model and configuration but are untested.
/// </remarks>
public enum AzureLanguageContainerKind
{
    /// <summary>
    /// Personally Identifiable Information (PII) detection and redaction
    /// (<c>mcr.microsoft.com/azure-cognitive-services/textanalytics/pii</c>).
    /// </summary>
    Pii,

    /// <summary>
    /// Named Entity Recognition
    /// (<c>mcr.microsoft.com/azure-cognitive-services/textanalytics/ner</c>).
    /// </summary>
    NamedEntityRecognition,

    /// <summary>
    /// Language detection
    /// (<c>mcr.microsoft.com/azure-cognitive-services/textanalytics/language</c>).
    /// </summary>
    LanguageDetection,

    /// <summary>
    /// Text Analytics for health
    /// (<c>mcr.microsoft.com/azure-cognitive-services/textanalytics/healthcare</c>).
    /// </summary>
    TextAnalyticsForHealth,
}
