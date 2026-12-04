# Azure AI Language containers with Aspire

Run [Azure AI Language containers](https://learn.microsoft.com/azure/ai-services/language-service/concepts/configure-containers), such as **PII detection and redaction**, from an [Aspire](https://aspire.dev) AppHost. Aspire provisions the Azure resource the container bills against and wires everything together.

This is a **sample, not a package**. The integration code lives in a small class library that you can vendor (copy) into your own solution. It's a community answer to [microsoft/aspire#6616](https://github.com/microsoft/aspire/issues/6616).

> [!NOTE]
> This is a personal, community-maintained sample. It is not an official Microsoft product or Aspire integration, and it is not supported by Microsoft.

## What you get

```csharp
var language = builder.AddAzureLanguage("language");    // Azure AI Language account (provisioned)
var pii = language.AddPiiContainer("pii");              // PII container, billed against that account

builder.AddProject<Projects.Api>("api")
       .WithReference(pii)                              // ConnectionStrings__pii = Endpoint=http://...
       .WaitFor(pii);
```

`AddAzureLanguage` provisions the following:

- A Cognitive Services account of kind `TextAnalytics` (SKU `S`) with a custom subdomain.
- The built-in **Cognitive Services Language Reader** role for referencing apps.
- Outputs `connectionString`, `endpoint`, `name`, and `id`.

`AddPiiContainer` (or `AddLanguageContainer` for other kinds) adds the following:

- The MCR container image, pinned to a tag. The container listens on port `5000`, and `/ready` is used as the health check.
- `Eula=accept`, `Billing=<account endpoint>`, and `ApiKey=<Key Vault secret reference>`.
- An Azure Key Vault (`{name}-kv`) that holds the account key. The key is written to Key Vault by the Bicep deployment and is **never a deployment output**. Use `WithKeyVault(...)` to bring your own vault.
- Local (key) authentication on the account. This is turned on **only** when a container is attached. Otherwise the account stays Entra-only (`disableLocalAuth: true`).

```mermaid
flowchart LR
    subgraph local["Your machine"]
        api["api"] -- "text (HTTP)" --> pii["PII container"]
    end
    subgraph azure["Azure"]
        lang["Azure AI Language (TextAnalytics)"]
        kv["Key Vault: account key"]
    end
    pii -- "usage and billing only" --> lang
    kv -. "ApiKey" .-> pii
    api -. "Cloud mode: text over HTTPS with Entra ID" .-> lang
```

In **Container** mode, text is analyzed on your machine and only usage metering goes to Azure. In **Cloud** mode, the app calls the Azure service directly with Microsoft Entra ID.

## Why a sample and not a package?

- The PII container [cannot authenticate with Microsoft Entra ID](https://learn.microsoft.com/azure/ai-services/language-service/concepts/configure-containers). It needs the account **key** for billing.
  - Aspire's Foundry integration (`AddFoundry`, kind `AIServices`) always disables local auth, so it can't host these containers.
  - This sample uses a dedicated `TextAnalytics` account instead.
- Many organizations enforce an Azure Policy that denies local auth on Cognitive Services, such as the built-in *"Azure AI Services resources should have key access disabled (disable local authentication)"*. In those environments, connected containers can't be used at all (see [Verification status](#verification-status)).
- Container images, tags, and billing rules are owned by the Azure AI Language team and change independently of Aspire.

A copyable, readable library you own fits these trade-offs better than a package with a support promise.

## Quick start

### Prerequisites

- [.NET SDK 10](https://dotnet.microsoft.com/download) or later.
- [Aspire CLI](https://aspire.dev/get-started/install-cli/).
- Docker, or another OCI runtime supported by Aspire.
- An Azure subscription where you can create resource groups and Cognitive Services accounts **with local auth enabled**. You also need `az login` (Azure CLI).

### Configure Azure provisioning

Run from `samples/pii-redaction`. Values are stored in your local Aspire secrets store, never in the repo.

```bash
aspire secret set Azure:SubscriptionId <your-subscription-id>
aspire secret set Azure:Location eastus
aspire secret set Azure:ResourceGroup rg-language-containers-sample
aspire secret set Azure:AllowResourceGroupCreation true
aspire secret set Azure:CredentialSource AzureCli
```

### Run

```bash
cd samples/pii-redaction
aspire run
```

Then send a request with [`api/api.http`](samples/pii-redaction/api/api.http). It contains fictitious data only:

```json
POST /redact
{ "text": "Contoso employee Jane Doe can be reached at 555-0100 or jane.doe@example.com." }
```

```json
{
  "redactedText": "Contoso employee ******** can be reached at ******** or ********************.",
  "entities": [ { "category": "Person", "confidenceScore": 1, "offset": 17, "length": 8 }, ... ]
}
```

The sample API never logs or returns the original entity text. It only returns categories, offsets, and lengths.

### Container mode vs. Cloud mode

The AppHost reads `Language:Mode`:

| Mode | What runs | Auth from the app | Local auth on the account |
| --- | --- | --- | --- |
| `Container` (default) | PII container on your machine | none (the container doesn't authenticate callers) | enabled (required for billing) |
| `Cloud` | Azure service only | Microsoft Entra ID (`DefaultAzureCredential`) | **disabled** |

```bash
aspire secret set Language:Mode Cloud
```

The API uses the same connection name (`language`) in both modes, so the app code is identical.

## Vendoring the library

1. Copy [`src/Aspire.Hosting.Azure.Language.Containers`](src/Aspire.Hosting.Azure.Language.Containers) into your repo. It's MIT-licensed; keep the headers.
2. Reference it from your AppHost:
   - Project AppHost: `<ProjectReference Include="..\Aspire.Hosting.Azure.Language.Containers\Aspire.Hosting.Azure.Language.Containers.csproj" />`
   - File-based AppHost (`apphost.cs`): `#:project ../Aspire.Hosting.Azure.Language.Containers/Aspire.Hosting.Azure.Language.Containers.csproj`
3. Keep the `Aspire.Hosting.*` package versions in the library aligned with your AppHost.

See the [library README](src/Aspire.Hosting.Azure.Language.Containers/README.md) for the full API.

## Verification status

| Area | Status |
| --- | --- |
| Unit tests (Bicep shape, roles, Key Vault wiring, container env/image/endpoint, existing resources) | ✅ 13 tests, in CI |
| Cloud mode, end to end (provision Entra-only account and role, redact via `DefaultAzureCredential`) | ✅ verified manually |
| Container image pull, port `5000`, `Eula`, `/ready` gating (fails until billing is valid) | ✅ verified manually |
| Container mode, end to end (billing with a provisioned key) | ⚠️ **not verified.** The author's Azure environment enforces a policy that denies local auth on Cognitive Services, so the account can't be provisioned with key access. |
| `TextAnalyticsClient` (Azure.AI.TextAnalytics 5.3) against the container API | ⚠️ documented as supported by the service, not verified here |
| Kinds other than PII (`NamedEntityRecognition`, `LanguageDetection`, `TextAnalyticsForHealth`) | ⚠️ images and tags pinned, untested |
| `aspire publish` / `aspire deploy` | ❌ not validated |

If you run Container mode end to end, please open an issue or PR with your results.

## Security and privacy notes

- **The container sends no text to Azure.** It reports usage for billing, so it needs outbound HTTPS access to the account endpoint. See [container security](https://learn.microsoft.com/azure/ai-services/cognitive-services-container-support).
- **Callers aren't authenticated by the container.** Keep its endpoint on your machine or private network.
- The account key lives in Key Vault and reaches the container as a secret reference. It's never written to Bicep outputs, logs, or source.
- `AddLanguageContainer` sets `Eula=accept`, which means **you** accept the container's license terms.
- Using an existing account (`AsExisting` / `RunAsExisting`) with containers requires that account to have local auth enabled.

## Cost and cleanup

The sample creates a Language account (SKU `S`, pay per use) and a Key Vault. Delete them when you're done:

```bash
az group delete -n rg-language-containers-sample --yes
az cognitiveservices account list-deleted -o table      # then: az cognitiveservices account purge ...
az keyvault list-deleted -o table                       # then: az keyvault purge -n <name>
```

## Repository layout

```text
src/Aspire.Hosting.Azure.Language.Containers/   vendorable library (not packable)
tests/...Tests/                                 xUnit v3 tests
samples/pii-redaction/apphost.cs                file-based AppHost
samples/pii-redaction/api/api.cs                file-based minimal API (PII redaction)
```

## License

[MIT](LICENSE). Portions are adapted from [microsoft/aspire](https://github.com/microsoft/aspire) (MIT), as noted in source headers.
