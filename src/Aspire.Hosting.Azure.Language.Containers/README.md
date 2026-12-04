# Aspire.Hosting.Azure.Language.Containers

A vendorable Aspire hosting library for [Azure AI Language containers](https://learn.microsoft.com/azure/ai-services/language-service/concepts/configure-containers). It is not a NuGet package (`IsPackable=false`). Copy this folder into your solution and reference it from your AppHost.

## API

| Method | Purpose |
| --- | --- |
| `builder.AddAzureLanguage(name)` | Provisions an Azure AI Language account (`TextAnalytics`, SKU `S`, custom subdomain). Referencing apps get `ConnectionStrings__{name}=Endpoint=https://...` and the **Cognitive Services Language Reader** role. |
| `language.AddPiiContainer(name, port?)` | Adds the PII detection and redaction container, billed against `language`. |
| `language.AddLanguageContainer(name, kind, port?)` | Adds any supported container kind (see below). |
| `language.WithKeyVault(keyVault)` | Stores the account key in your Key Vault instead of the auto-created `{name}-kv`. |
| `builder.AddAzureLanguageContainer(name, kind, billingEndpoint, apiKey, port?)` | Adds a container for an account you manage yourself (no provisioning). Pass parameters for the endpoint and a secret key. |

Standard Azure APIs also work: `ConfigureInfrastructure`, `AsExisting`, `RunAsExisting`, `PublishAsExisting`, and `WithRoleAssignments`.

Containers implement `IResourceWithConnectionString`, so `WithReference(container)` gives `ConnectionStrings__{name}=Endpoint=http://host:port`. The connection property is `Uri`.

## Container kinds

| `AzureLanguageContainerKind` | Image (`mcr.microsoft.com/azure-cognitive-services/textanalytics/...`) | Status |
| --- | --- | --- |
| `Pii` | `pii` | Verified in this sample |
| `NamedEntityRecognition` | `ner` | Untested |
| `LanguageDetection` | `language` | Untested |
| `TextAnalyticsForHealth` | `healthcare` | Untested |

Default tags are pinned in `AzureLanguageContainerImageTags.cs`. Override them with `.WithImageTag("...")`. List the available tags at `https://mcr.microsoft.com/v2/azure-cognitive-services/textanalytics/<image>/tags/list`.

## Behavior

- **Local auth is opt-in.** The account is deployed with `disableLocalAuth: true` unless at least one container is attached. Containers require the account key for billing; they cannot use Microsoft Entra ID.
- **The key never leaves Azure in plain text.** Bicep writes `listKeys().key1` into the Key Vault secret `apikey--{name}`. The container receives it as a Key Vault secret reference (`ApiKey`).
- **EULA.** Containers get `Eula=accept`. Adding a container means you accept its license terms.
- **Health.** `/ready` is the health check. It stays unhealthy until the container validates billing, so a bad key or endpoint fails fast.
- **Disconnected (commitment tier) containers** are not covered.

## Dependencies

- `Aspire.Hosting.Azure` and `Aspire.Hosting.Azure.KeyVault` (keep these aligned with your AppHost's Aspire version).
- `Azure.Provisioning.CognitiveServices` and `Azure.Provisioning.KeyVault`.

The library uses experimental Aspire Azure provisioning APIs (`ASPIREAZURE003`), which may change between Aspire releases.
