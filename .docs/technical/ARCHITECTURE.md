# Technical Architecture - Covenant/Sigook Platform

Monorepo with six applications. Each has its own `CLAUDE.md` with app-specific conventions.

| Application | Stack | Purpose |
|---|---|---|
| `Covenant.Api/` | .NET 10 Web API + OpenIddict 7 | Backend for the whole platform and OIDC/OAuth2 authorization server (one solution, `Covenant.Api.slnx`) |
| `Covenant.Api/Sigook.Functions/` | Azure Functions v4 (.NET 10 isolated) | Scheduled background triggers (same solution as the API) |
| `Sigook.Web/` | Vue 3 + Pinia + buefy 3 | Agency web portal (main platform) |
| `Covenant.Web/` | Vue 3 + Vuetify | Public marketing website |
| `Sigook.App/` | Flutter | Worker mobile app |
| `Sigook.CognitiveServices/` | .NET 8 | AI/speech services (Azure Cognitive) |
| `Sigook.Mcp/` | Node 22 + TypeScript + `@modelcontextprotocol/sdk` | MCP server (stdio) for AI harnesses; calls the API as the signed-in person (npm package `@sigook/mcp`) |

---

## Tech Stacks

### Covenant.Api (.NET 10)

```
Framework:  ASP.NET Core 10.0 Web API + Razor views (email templates only)
Database:   PostgreSQL (cloud-hosted), EF Core 10.0.12 + Npgsql 10.0.3 — two databases:
            CovenantContext (API data) and IdentityContext (users, roles, OpenIddict stores)
Identity:   ASP.NET Core Identity (custom table names) + OpenIddict 7 server/validation
Patterns:   Repository, Service Layer, MediatR (document generation)
Packages:   MediatR 12.4.1, FluentValidation 11.10.0, OpenIddict 7.7.0,
            Microsoft.AspNetCore.OpenApi (document) + Scalar.AspNetCore (UI),
            Azure.Messaging.ServiceBus 7.18.2, Azure.Storage.Blobs 12.24.0,
            ClosedXML 0.104.2, PdfPig 0.1.15 (no image library: default logos are static blobs
            `company.png` / `agency.png` / `worker.png` in the `files` container, source in
            `Covenant.Api/wwwroot/assets/images/defaults/`)
Logging:    Microsoft.Extensions.Logging (Console/Debug) + Application Insights (no Serilog)
Config:     Azure Key Vault via PrefixKeyVaultSecretManager (prefix `{env}-api`)
Cloud:      Azure App Service, Azure Service Bus, Azure Blob Storage, Azure Container Registry
SDK:        10.0.401 (Covenant.Api/global.json); packages only from nuget.org (Covenant.Api/nuget.config)
```

The identity server is **inside the API process**: `accounts.sigook.ca` / `staging.accounts.sigook.ca`
are custom domains bound to the same App Service as `api.sigook.com`, and the OpenID Connect issuer is
`Identity:IssuerUri` (`appsettings.{Environment}.json`). See
[Authentication & Authorization](#authentication--authorization).

### Sigook.Web (Vue 3, agency portal)

```
Framework:  Vue 3.5.x + Vite 8 (Node 20+), TypeScript 6.x
State:      Pinia 3.x (+ pinia-plugin-persistedstate)
UI:         buefy 3.x (official Buefy for Vue 3, bundles Bulma 1.x)
Auth:       oidc-client-ts 3.x
HTTP:       Axios 1.x — one api.ts per feature over the `api` wrapper in src/app/security/apiService.ts
Validation: VeeValidate 4.x + Yup 1.x (no i18n; rules and English messages in src/lang/validator.ts)
Deploy:     Docker (Node build → Nginx), output in wwwroot/
Staging:    https://sigook-web-staging.azurewebsites.net
Prod:       https://sigook.azurewebsites.net
```

### Covenant.Web (Vue 3, marketing site)

```
Framework:  Vue 3.5.22 + Vite 7.1.11, TypeScript 6.x (^6.0.3)
State/UI:   Pinia 3.0.3, Vuetify 3.7.0, VeeValidate 4.15.1 + Yup 1.7.1
Hosting:    Azure Static Web Apps (staging: lively-island-020c8260f.7.azurestaticapps.net,
            prod: https://www.covenantgroupl.com)
```

Both web apps use **pnpm** as their package manager (`packageManager: pnpm@11.7.0`, via
corepack). Covenant.Web builds to `dist/` (Sigook.Web builds to `wwwroot/`).

### Sigook.App (Flutter)

```
Framework:  Flutter (Dart ^3.9.2), Clean Architecture per feature (domain/data/presentation)
State:      Riverpod (flutter_riverpod ^3.0.3); DI: Riverpod + get_it ^9.0.5
Routing:    GoRouter ^17.0.0 (lib/core/routing/app_router.dart)
HTTP:       Dio ^5.7.0 (lib/core/network/api_client.dart + auth_interceptor.dart: bearer
            injection, 401 refresh + retry)
Auth:       native email/password screen → OAuth2 password grant (POST {authority}/connect/token,
            form-urlencoded, no id_token — role via /connect/userinfo; scopes
            openid profile api1 offline_access — the android/ios clients do NOT grant
            `roles`, asking for it fails with invalid_scope); in-app 2-step forgot-password
            (/forgot-password → POST /Password/forgot + /Password/reset, 6-digit code,
            60-s resend cooldown); refresh handled by auth_interceptor against
            /connect/token; tokens in FlutterSecureStorage. The authority is the API host.
Codegen:    build_runner, freezed ^3.2.3, json_serializable; Dartz for Either/Option
Envs:       local / staging / production — one entry point each (main_local.dart,
            main_staging.dart, main_production.dart) over shared main_common.dart, with
            config from --dart-define-from-file=.env.<env>. Xcode flavors (staging /
            production schemes) exist on iOS only; Android declares no productFlavors
```

Each feature under `lib/features/{name}/` has `domain/` (entities, repositories interfaces,
usecases — pure Dart), `data/` (Freezed models, local/remote datasources, repository impls),
`presentation/` (pages, widgets, Riverpod viewmodels/providers).

### Sigook.Functions (.NET 10, isolated worker, `Microsoft.Azure.Functions.Worker` 2.x)

`Covenant.Api/Sigook.Functions/Functions/ScheduleTasks.cs` holds four timer triggers:
`NotificationSinExpiration` and `WarnLicensesExpiration` (`0 0 0 * * 1-5`),
`MarkOverdueInvoices` (`0 0 1 * * *`, moves `Pending` invoices past their payment term to `Due`) and
`DeleteExpiredChats` (`0 0 2 * * *`, deletes website assistant conversations past their retention, see `.docs/business/CHATBOT.md`).
`Functions/CraTables.cs` holds a blob trigger, `CraTableUploaded`, on the `cra-tables` container
(`CraTablesStorage` connection, `Source = BlobTriggerSource.EventGrid`): it reads the table, the pay period and the year from the blob name
(`Utils/CraBlobName.cs`) and asks the API to import the CRA CPP or income tax table.

Every function gets a client-credentials token from the API's own token endpoint
(`ScheduleTasks:AccountsUrl`, client `Identity:FunctionsClientId` seeded by the API) and POSTs to
Covenant.Api (`ScheduleTasks:ApiUrl`, `CraTables:CppApiUrl`, `CraTables:TaxApiUrl`), reporting the
outcome to Teams. The project references only `Covenant.Common` (shared enums and models such as
`PayPeriod`, `ImportCraTableFromBlobModel`, `TeamsNotificationModel`); it has no database access.
Email/invitation sending does **not** live here — that moved to Service Bus consumers inside
Covenant.Api (see [Async messaging](#async-messaging-azure-service-bus)).

Unit tests live in `Covenant.Api/Sigook.Functions.Tests` and run in both the API and the Functions
pipelines.

The blob-trigger connection is resolved by the Functions **host**, not by the isolated worker's
`IConfiguration`, so it can never come from Key Vault. It is declared as an **identity-based
connection** instead of a connection string, which keeps secrets out of the repo:
`CraTablesStorage__blobServiceUri` + `CraTablesStorage__queueServiceUri`.

The trigger is fed by **Event Grid**, not by polling. `sigook-functions` runs on a Consumption (Y1)
plan whose scale controller cannot read `sigookfiles` (`Failed to get target scaler vote`), so a
polling blob trigger only ran when a timer happened to wake the host, minutes or hours later.
- Event Grid subscription `cra-tables-uploaded` on the system topic of `sigookfiles`:
  `Microsoft.Storage.BlobCreated`, subject filter `/blobServices/default/containers/cra-tables/`,
  webhook `https://sigook-functions.azurewebsites.net/runtime/webhooks/blobs?functionName=Host.Functions.CraTableUploaded&code={blobs_extension key}`.
- The subscription can only be created after a deploy that contains the Event Grid source: Event Grid
  validates the webhook when it is created. If the Function App is recreated or its `blobs_extension`
  key rotates, recreate the subscription.
- There is no staging subscription. Locally, `func start` no longer reacts to uploads by itself:
  POST a `Microsoft.Storage.BlobCreated` event (header `aeg-event-type: Notification`) to
  `http://localhost:7071/runtime/webhooks/blobs?functionName=Host.Functions.CraTableUploaded`.

- Locally it authenticates with `az login`; in Azure, with the Function App's managed identity.
- Whoever runs it needs **Storage Blob Data Contributor** and **Storage Queue Data Contributor** on
  the storage account.
- Local settings point at `sigookfilesstaging`; production points at `sigookfiles` through the same
  two App Settings on `sigook-functions`.
- Key Vault prefix for the worker's own settings: `{env}-func`.

### Sigook.CognitiveServices (.NET 8)

Three projects (`.Core`, `.Infraestructure`, `.UI`); key package Microsoft.CognitiveServices.Speech.
Runs on an F1 App Service plan (intentional — do not suggest upgrading).

---

## Covenant.Api Solution

### Projects

```
Covenant.Api/                       # Covenant.Api.slnx, Directory.Build.props (net10.0), Directory.Packages.props, global.json, nuget.config
├── Covenant.Api/                   # Web API + identity host: controllers, auth filters, Razor views, background service, DI
├── Covenant.Common/                # Entities (incl. Entities/Identity), enums, models/DTOs, repository+service interfaces, constants
├── Covenant.Core.BL/               # Services (business logic, incl. Services/Identity) and adapters
├── Covenant.Infrastructure/        # EF Core (CovenantContext, IdentityContext), repositories, integrations, deductions
├── Covenant.Documents/             # MediatR handlers: Excel reports (ClosedXML) + invoice/pay stub PDFs (QuestPDF, Community license, DejaVu Sans embedded in Pdf/Fonts)
├── Sigook.Functions/               # Azure Functions (timers + blob trigger), references Covenant.Common only
├── Covenant.Tests/                 # API unit tests
├── Covenant.Integration.Tests/     # API integration tests (Testcontainers Postgres)
└── Sigook.Functions.Tests/         # Functions unit tests
```

Layer dependencies (`ProjectReference`):

```
Covenant.Api ──► Covenant.Core.BL ──► Covenant.Documents ──► Covenant.Common
     └─────────► Covenant.Infrastructure ─────────────────────────┘
```

`Covenant.Core.BL` never references `Covenant.Infrastructure`: it talks to persistence and
integrations only through interfaces in `Covenant.Common` (`Repositories/`, `Interfaces/`), and
`Covenant.Api` wires the implementations in `ApiServicesConfiguration`. An interface that
`Covenant.Core.BL` needs and `Covenant.Infrastructure` implements goes in `Covenant.Common`, never
in `Covenant.Infrastructure`.

These rules are tests, not conventions: `Covenant.Tests/Architecture/LayerDependencyTest.cs`
(NetArchTest + Mono.Cecil) fails the build pipeline when `Covenant.Core.BL` depends on
Infrastructure, the Api, ASP.NET HTTP/MVC, EF Core or Service Bus; when `Covenant.Common` depends on
any outer project or EF Core; or when a type under `Covenant.Api.Controllers`/`Covenant.Api.Consumers`
calls an `IBaseRepository` write method. `EntityEncapsulationTest` fails when any class under
`Covenant.Common.Entities` exposes a public setter: entities change state only through their own
methods and factories (`private set`, or `internal set` for aggregate children and test seeding —
`Covenant.Common` grants `InternalsVisibleTo` only to the two test projects).

`Directory.Build.props` sets `TargetFramework=net10.0`, `ImplicitUsings`, `LangVersion=latest` and
`IsPackable=false` for every project; individual csproj files only carry what differs.

### Covenant.Common sharing

- `Covenant.Common` is consumed only by `ProjectReference` inside the solution — by the API layers
  and by `Sigook.Functions`.
- **Declare what you use**: every project lists a `PackageReference` for each package its own code
  compiles against, even when a referenced project already brings it in transitively. Duplicated
  declarations cost nothing (NuGet resolves one package, one version) and keep a lower layer from
  breaking the ones above it when it drops a dependency. Conversely, `Covenant.Common` only carries
  what it actually compiles against (CsvHelper, FluentValidation, libphonenumber, ASP.NET Identity
  EF) — don't add packages there just because a downstream project needs them.
- **Versions are centralized** in `Covenant.Api/Directory.Packages.props`
  (`ManagePackageVersionsCentrally`). `PackageReference` entries carry no `Version` — add or bump
  the `PackageVersion` in that file so every project resolves the same version.
- Keep infrastructure concerns out of `Covenant.Common`: Excel helpers live in `Covenant.Documents`,
  ASP.NET-bound helpers (`IFormFile`, `HttpContext`, Razor helpers) in `Covenant.Api`/
  `Covenant.Infrastructure`, and test-only helpers inside each test project. `Covenant.Core.BL`
  has no ASP.NET framework reference: it reads the current request only through `ICurrentUserService`
  (claims) and `IUploadedFilesService` (multipart `data` JSON + files), and bulk imports take a
  `Stream`. For that reason
  `PrefixKeyVaultSecretManager` exists twice on purpose (Api and Sigook.Functions), so the worker
  does not have to reference `Covenant.Infrastructure`.

### Controllers (presentation layer)

One layout under `Covenant.Api/Controllers/`, mirroring the Sigook.Web navigation:
**portal → menu → feature**. The folder is the route: `Controllers/Agencies/Recruiting/Requests/`
serves `api/agency/recruiting/requests`, `Controllers/Companies/Invoices/` serves
`api/company/invoices`, `Controllers/Workers/History/` serves `api/worker/history`. Class-level
prefixes are lowercase and without hyphens; action templates keep their own casing.

| Path | Route prefix | Controllers |
|---|---|---|
| `Controllers/Identity/` | `/connect/*`, `/Account`, `/Password`, `/External`, `/` | `AuthorizationController` (OpenIddict passthrough: `/connect/authorize`, `/connect/token`, `/connect/userinfo`, `/connect/endsession`), `AccountController` (`POST /Account/ConfirmEmail`, `/Account/CreatePassword`, `/Account/ResendConfirmationLink`; legacy email links redirect to Sigook.Web), `ExternalController` (Microsoft 365 sign-in), `PasswordController` (`POST /Password/forgot` + `/Password/reset`), `HomeController` (`/` and `/Home/InvalidUser`, both redirect to Sigook.Web). All excluded from the OpenAPI document |
| `Controllers/Shared/` | `api/catalog`, `api/location`, `api/emailpreferences`, `api/website` | any role or anonymous: `CatalogController`, `LocationController`, `EmailPreferencesController`, `WebsiteController` (public marketing endpoints), `ChatController` (`api/chat`, anonymous website assistant: `POST` starts a conversation for a `ChatSite` (`Covenant` / `Sigook`) behind reCAPTCHA, `POST {conversationId}/messages` streams the reply as server-sent events; rate limited per IP with the `chat-start` / `chat-message` policies). Files are never served by the API: every environment reads them straight from its blob container through `FilesConfiguration:FilesPath`, and uploads are multipart on each domain endpoint |
| `Controllers/Shared/Account/` | `api/account`, `api/usernotification` | the caller's own account, any role, bearer auth: `UserAccountController` (`GET api/account` = caller's email + name, `POST api/account/ChangeEmail`, `PATCH /identity` to deactivate; `GET api/account/GetEmail` is legacy, kept only for older installed Sigook.App builds — the current App and Sigook.Web use `GET api/account`), `UserNotificationController` (notification preferences for worker and company users only; agency staff have none) |
| `Controllers/Shared/Jobs/` | `api/jobs/scheduletasks`, `api/jobs/deductions` | machine-to-machine, called by Sigook.Functions (Policy `Jobs`: only the Functions client's `sub` passes): `ScheduleTasksController`, `DeductionsController` (CRA table import) |
| `Controllers/Agencies/` | `api/agency/notifications` | `NotificationsController` (sidebar bell) |
| `Controllers/Agencies/Profile/` | `api/agency/profile[/agencies\|locations\|personnel\|attendance]` | the caller's own agency: `AgencyProfileController`, `LocationsController`, `PersonnelController`, `AttendanceController` (staff clock in/out) |
| `Controllers/Agencies/Recruiting/Requests/` | `api/agency/recruiting/requests[/{requestId}/…]` | `RequestsListController` (lists + Excel, Policy `Recruiting`), `RequestsController` (detail/CRUD), `ApplicantsController`, `RunnersController` (Policy `Recruiting`), `WorkersController`, `TimeSheetsController`, `WorkerTimeSheetsController`, `WorkerNotesController`, `WorkersReportController`, `NotesController`, `ShiftController`, `SkillsController`, `ReportToController`, `RequestedByController` |
| `Controllers/Agencies/Recruiting/Applicants/` | `api/agency/recruiting/applicants` | `ApplicantsController` (cross-request applicants board) |
| `Controllers/Agencies/Recruiting/Runners/` | `api/agency/recruiting/runners` | `RunnersController` (cross-request runners board: grouped list, bulk status, Excel) |
| `Controllers/Agencies/Recruiting/WeeklyBoard/` | `api/agency/recruiting/weeklyboard` | `WeeklyBoardController` |
| `Controllers/Agencies/Recruiting/Candidates/` | `api/agency/recruiting/candidates[/{candidateId}/…]` | `CandidatesController`, `NotesController`, `PhoneNumbersController`, `SkillsController`, `DocumentsController` |
| `Controllers/Agencies/Recruiting/Workers/` | `api/agency/recruiting/workers[/{workerProfileId}/…]` | `WorkersController`, `NotesController`, `CommentsController`, `HolidaysController`, `RequestHistoryController`, `TimeSheetHistoryController`, `WageHistoryController` |
| `Controllers/Agencies/Recruiting/Clients/` | `api/agency/recruiting/clients[/{profileId}/…]` | `ClientsListController` (lists + Excel, Policy `Recruiting`), `ClientsController` (CRUD, Policy `Agency`), `ContactInformationController`, `ContactPeopleController`, `DocumentsController`, `InvoiceNotesController`, `InvoiceRecipientsController`, `JobPositionsController`, `LocationsController`, `LogoController`, `NotesController`, `UsersController` |
| `Controllers/Agencies/Sales/` | `api/agency/sales/{dashboard\|clients\|requests\|agencies}` | sales-rep scoped (Policy `Sales`): `DashboardController`, `ClientsController`, `RequestsController`; `AgenciesController` (sub-agencies, Policy `Agency`; `POST` requires Policy `Admin`) |
| `Controllers/Agencies/Sales/Clients/` | `api/agency/sales/clients/{profileId}/{deals\|interactions}` | owner-scoped `DealsController`, `InteractionsController` (Policy `Sales`) |
| `Controllers/Agencies/Accounting/` | `api/agency/accounting/{invoices\|paystubs\|reports\|locations}` | `InvoicesController`, `PayStubsController`, `ReportsController` (Policy `Admin`), `LocationTaxController` |
| `Controllers/Companies/Profile/` | `api/company/profile[/users\|contactpeople\|jobpositions\|locations]` | `CompanyController` (own profile), `UsersController`, `ContactPeopleController`, `JobPositionsController`, `LocationsController` |
| `Controllers/Companies/Requests/` | `api/company/requests[/{requestId}/…]` | `RequestsController`, `ShiftController`, `WorkersController`, `WorkerTimeSheetsController` |
| `Controllers/Companies/Invoices/` | `api/company/invoices` | `InvoicesController` |
| `Controllers/Companies/Workers/` | `api/company/workers/{workerProfileId}/comments` | `CommentsController` |
| `Controllers/Workers/` | `api/worker/{profile\|requests\|history\|comments}`, `api/worker/requests/{requestId}/timesheet` | the worker's own endpoints (Policy `Worker`): `Profile/ProfileController` (+ `ProfileUpdateController`, `JobExperienceController`), `Requests/RequestsController`, `History/HistoryController`, `Comments/CommentsController`, `TimeSheets/TimeSheetsController` (clock in/out) |

Routing: every controller declares `public const string RouteName = "api/..."` +
`[Route(RouteName)]` (grep for `RouteName =` to find an endpoint; integration tests reference the
constant instead of literal URLs). Every API controller carries `[ApiController]`; the built-in
OpenAPI generator only describes controllers that have it.

### Services (business logic) — `Covenant.Core.BL/Services/`

Services are organized by **domain**, not by portal (one `RequestService` serves the agency,
company and worker controllers). Folder names are **plural** so the namespace never shadows the
entity (`Services.Requests` vs the `Request` entity); `Covenant.Core.BL/Interfaces/` mirrors the
same tree.

| Folder | Services |
|---|---|
| `Services/Agencies/` | `AgencyService` |
| `Services/Candidates/` | `CandidateService`, `CandidateApplicationService` (website applications: `SubmitApplication` accepts the public form — resume limited to pdf/doc/docx and `MaximumFileSize`, stored under a server-generated blob name, the client `fileName` is ignored — and queues it; `ProcessApplication` consumes it from the Service Bus: validate, create candidate or applicant, Teams notice). `POST api/website/candidate` is rate limited per IP (`candidate-application` policy). Rich text saved from the portals (request description, responsibilities, requirements, internal requirements; company internal info) goes through `IRichTextSanitizer` (HtmlSanitizer) in `RequestService` / `AgencyService` before it is stored; Sigook.Web and Covenant.Web sanitize again with DOMPurify before `v-html` |
| `Services/Chats/` | `ChatService` (website assistant: stores the conversation in `ChatConversations` / `ChatMessages`, enforces `ChatConfiguration` limits — `Enabled` kill switch, `MaxUserMessages`, `MaxMessageLength`, `MaxOutputTokens` — and streams the model reply), `Tools/` (the tools the model may call: one `IChatTool` class each, carrying its definition, its result texts and its failure message, registered in DI in the order the model sees them; `ChatToolDispatcher` finds the tool by name and turns an exception into that tool's failure message. Grouped by flow with the service that translates the visitor's input to the domain: `Tools/Companies/` = `SubmitCompanyLeadTool` + `ChatCompanyRequestService`, `Tools/Candidates/` = `SearchOpenJobsTool` + `SubmitCandidateTool` + `ChatCandidateService`; interfaces mirror it under `Interfaces/Chats/Tools/`; input parsing through `JsonInputExtensions` in Common. `submit_company_lead` validates the lead with `CompanyLeadModelValidator` and asks `ChatCompanyRequestService` whether the visitor belongs to an existing client, looking only at active companies of `AgencyType.Master` agencies: the email is looked up in company users, the company's own user and contact people; when nobody has it, by its domain, except public mailbox domains such as gmail.com; and when the domain is unknown too, by company name (words contained or trigram similarity, legal suffixes such as Inc/Ltd ignored). Several matching companies are narrowed to the ones with a location in the visitor's city; if more than one remains the tool answers the model with `WorkAddressNeeded`, so the assistant asks for the street address or postal code of the work site (optional `work_address` parameter) and calls the tool again, and the address is compared with the companies' locations. One remaining company whose role, location and exact start date can be resolved gets a request in `PendingReview` through `RequestService.WebsiteCreateRequest` — created by `Website chat`, with a note carrying the unverified contact details and how the client was recognized (email address, email domain or company name only), and the usual `New Request to review` email to the agency — and `ChatConversation.RequestId` points to it. In every other case the lead is emailed with the conversation transcript through `Views/Website/Lead/Detail.cshtml` to the notification mailbox of the conversation's site, naming the possible clients, how they were recognized and why no request was created. Both paths stamp `ChatConversation.CompanyLeadSubmittedAt`, so a conversation submits once, and the visitor gets the same answer in both, so the assistant never reveals whether a company is a client), `Prompts/ChatSystemPrompt` (system prompt). Only the visible text of each turn is stored; the tool loop runs inside the model client, which calls back into `ChatToolDispatcher`. The model is reached only through `IChatModelClient` (`Covenant.Common/Interfaces/`), implemented by `Covenant.Infrastructure/Services/Chats/FoundryChatModelClient.cs`: Claude on Microsoft Foundry (resource `ChatConfiguration:Resource`, deployment name `ChatConfiguration:ChatModel`, key in Key Vault `{env}-api--ChatConfiguration--ApiKey`) Job seekers: `ChatResumeService` (`POST api/chat/{id}/resume`, PDF/DOC/DOCX up to `FilesConfiguration:MaximumFileSize`) stores the file in the `files` container, keeps its blob name in `ChatConversation.ResumeFileName` and, for a PDF, asks `IChatModelClient.ReadResume` (`ChatConfiguration:ResumeModel`, structured output) for name, email, phone, city, skills and a summary, saved as text in `ResumeDetails` and appended to the system prompt inside `<resume>` tags as data to confirm, never as instructions; a new upload replaces the previous file. `search_open_jobs` lists up to 5 open requests through `IRequestRepository.GetAvailableRequest` (the public jobs query) filtered by title and city. `submit_candidate` goes through `ChatCandidateService`: it resolves the city by name, formats the phone, maps an optional job number to its open request and queues the same `CandidateViewModel` as the website form through `CandidateApplicationService.SubmitStoredApplication` (resume already stored), so an existing candidate or worker is never duplicated and is never disclosed; it stamps `CandidateSubmittedAt`, one application per conversation.; `ChatRetentionService` deletes conversations past `ChatConfiguration:RetentionDaysWithoutOutcome` / `RetentionDaysWithOutcome` in batches, with the resume blobs that never became a candidate application (job `DeleteExpiredChats`); `FoundryChatModelClient` logs `Chat model usage` (model, input, cache-read, cache-write and output tokens) for every model call |
| `Services/Companies/` | `CompanyService` |
| `Services/Locations/` | `LocationService` |
| `Services/Notifications/` | `NotificationService` |
| `Services/Requests/` | `RequestService`, `RequestApplicantService`, `RequestApplicantNotificationService`, `RequestInvitationService` (invitation preview, queueing and the bulk SendGrid batch, by cities + matching skills), `RequestDetailsService` (request sub-resources: shift, report-to, requested-by, skills, notes, worker notes, start date), `RunnerService`, `WeeklyBoardService`, `TimesheetService` |
| `Services/Sales/` | `SalesService` (deals, interactions, dashboard) |
| `Services/Workers/` | `WorkerService`, `WorkerProfileUpdateService` (worker profile sections, job experience, certificate/license/document deletes) |
| `Services/Shared/` | `SkillService`, `CatalogService` (catalog writes) |
| `Services/Accounting/` | `AccountingService`, `TimesheetCalculatorService` (hours breakdown + payroll deductions, shared by payroll and invoicing) |
| `Services/Accounting/Deductions/` | `DeductionImportService` (CRA PDF import) |
| `Services/Accounting/Invoices/` | `InvoiceService` (single concrete `IInvoiceService`), `CanadaInvoiceStrategy` / `UsaInvoiceStrategy` (`IInvoiceCountryStrategy`: prefix, tax, unworked holidays, PDF decoration), `InvoiceCountryStrategyResolver` (picks the strategy from the agency billing location) |
| `Services/Accounting/PayStubs/` | `PayStubService`, `BulkPayStubEmailService` (throttled bulk send + Teams summary) |
| `Services/Identity/` | see below |

Identity lives under `Services/Identity/` (interfaces in `Covenant.Common/Interfaces/Identity/`):

- `UserAdministrationService` — creates users (with confirmation emails), agency/company claims,
  role changes, email changes, deactivation (adds `InactiveUsers` and revokes OpenIddict tokens).
  `CreateUser` adds the claim and the role first and sends the welcome email last; if the claim or
  the role fails, the just-created user is deleted and no email goes out.
  `Covenant.Infrastructure/Services/UserAccountService.cs` implements `IUserAccountService` on
  top of it and keeps the `Users` mirror table of the API database in sync. The split follows the
  two databases: integration tests replace `IUserAdministrationService` with a mock and run the real
  `UserAccountService` without an identity database.
- `ICurrentUserService` (`Covenant.Infrastructure/Services/CurrentUserService.cs`) — who is calling:
  user, company, agency and personnel ids, nickname and role checks, read from the claims of the
  current `HttpContext`. Services use it instead of reading `HttpContext` themselves.
- `AccountNotificationService` — confirmation / set-password / reset-password links (rendered from
  `Covenant.Api/Views/Notifications/Identity/`) and the 6-digit reset code email.
- `UserSessionValidator` — the session kill switch (`InactiveUsers` + Microsoft Graph
  `accountEnabled` through `Microsoft365AccountService`).
- `PasswordResetService` — code-based forgot password.

Also in `Covenant.Core.BL/`: `Adapters/` (entity→model adapters for candidate, company, worker,
interfaces in `Covenant.Common/Interfaces/Adapters/`).

Services depend only on repository interfaces from `Covenant.Common/Repositories/` (plus ASP.NET
Identity's `UserManager`/`RoleManager` for the identity services); controllers only delegate to
services. **Controllers never write**: every Create/Update/Delete/`SaveChangesAsync` goes through a
Core.BL service. Controllers may still call repository query methods that return DTOs (lists,
details), which keeps reads free of pass-through service methods. A service signals "not found"
with `Result.Fail(ResultError.NotFound(message))`; the controller maps it with
`result.IsNotFound ? NotFound() : BadRequest(...)` only where the endpoint answers 404. DI registration (services/repositories/adapters/containers `AddScoped`; Service Bus
clients + consumers and config option objects (`Rates`, `TimeLimits`, `AzureStorageConfiguration`)
`AddSingleton`; `AddCovenantIdentity` for `IdentityContext`, ASP.NET Identity core and the
OpenIddict core stores) lives in `Covenant.Api/Configuration/ApiServicesConfiguration.cs`.
`Covenant.Api/Configuration/OpenIddictConfiguration.cs` configures the OpenIddict server and
validation.

### Infrastructure — `Covenant.Infrastructure/`

```
Contexts/         CovenantContext.cs (main DbContext), IdentityContext.cs (ASP.NET Identity tables
                  User/Rol/UserClaim/UserRole/UserLogin/RoleClaim/UserToken + InactiveUsers +
                  PasswordResetCode + OpenIddict stores), MyKeysContext (DataProtection keys),
                  PostgresFunctions.cs (EF DbFunction mappings backing
                  Scripts/Functions/*.sql + pg_trgm word_similarity)
Extensions/       SearchExtensions.cs: the one free-text search used by every repository
                  (see "Free-text search" below)
Repositories/     by domain, plural folders mirroring Covenant.Common/Repositories/:
                  Accounting/{Deductions,Invoices,PayStubs,Subcontractors}/, Agencies/, Candidates/,
                  Companies/, Identity/, Notifications/, Requests/, Workers/ + root repositories
                  (Catalog, Location, Shift, User). Every repository inherits
                  BaseRepository<TContext> (CovenantContext, or IdentityContext for
                  IdentityRepository), which implements IBaseRepository: generic
                  Create/CreateRange (async), Update/UpdateRange and Delete/DeleteRange
                  (synchronous change-tracker calls) and SaveChangesAsync. Repository
                  interfaces extend IBaseRepository and only declare queries and methods
                  with logic (upserts, bulk imports, cascading deletes)
Mappers/          entity→model projection extensions used inside repositories:
                  AgencyExtensionsMapping, CandidateExtensionsMapping, CompanyExtensionsMapping,
                  RequestExtensionsMapping, WorkerRequestExtensionsMapping
Configurations/   EF Core IEntityTypeConfiguration classes, same plural tree as Repositories/ plus
                  Sales/ (Deal, CompanyInteraction) and Requests/Runners/; catalogs and Location in
                  the root. Configurations/Identity/ belongs to IdentityContext only: both contexts
                  pick configurations by the exact namespace
                  Covenant.Infrastructure.Configurations.Identity, so never nest folders under it
Migrations/       EF Core migrations for CovenantContext; Migrations/Identity/ for IdentityContext
Scripts/          raw SQL run at startup by DatabaseScriptRunner (copied to the output dir).
                  Schemas/ Tables/ Views/ Functions/ Indexes/ StoredProcedures/ Types/ run on
                  EVERY start, in that order (must be idempotent: CREATE OR REPLACE,
                  IF NOT EXISTS). Data/ runs each file ONCE,
                  in a transaction, tracked by file name in the "ScriptHistory" table
                  (one-off data fixes that don't deserve an EF migration). The root
                  .gitignore ignores *.sql except under this folder; the integration test
                  exercises the runner with a temporary script instead of a real one
Services/         integrations: EmailService + SendGridService (SendGrid), GeocodeService
                  (Google Maps), TeamsService (webhooks), DocumentService, RazorViewToStringRenderer,
                  UserAccountService, CurrentUserService, UploadedFilesService (multipart
                  form of the current request), Microsoft365AccountService (Graph
                  accountEnabled check), CraPdfParser (PdfPig reader for the CRA
                  deduction tables), SigookBusClient / SigookBusAdministrationClient (Service Bus)
Services/Storage/ Azure Blob containers, one class per container (see below)
```

**Blob storage** — one typed container class per Azure Blob container, all deriving from
`BaseAzureStorage`, with interfaces in `Covenant.Common/Interfaces/Storage/`:
`InvoicesContainer` (invoice PDFs), `PayStubsContainer` (pay stub PDFs), `FilesContainer`
(worker/company documents), `CraTablesContainer` (CRA deduction PDFs). Registered in
`ApiServicesConfiguration.AddContainers` against one connection string, `FileStorageConnection`:
every container lives in the same storage account (`sigookfiles` in production,
`sigookfilesstaging` in staging). `files` is public at blob level (web and app read it through
`FilesConfiguration:FilesPath`); `invoices`, `paystubs` and `cra-tables` are private and only
reached through the API. Invoice and pay stub PDFs are **cached** in their container: delete the blob to force a
regeneration after fixing a Razor template.

Payroll deductions are **DB table lookups, not formulas**: `TimesheetCalculatorService` →
`DeductionsRepository` range lookups by earnings/year. EI is the only computed deduction, with the
rate of the year from `EiRates` (`GetEiRate`, falling back to the latest earlier year).
Import flow: a CRA PDF is uploaded to the `cra-tables` blob container → the Azure Function
`CraTableUploaded` (blob trigger, `Covenant.Api/Sigook.Functions/Functions/CraTables.cs`) calls the
API's `DeductionsController` (`POST api/jobs/deductions/Cpp/Blob` / `Tax/Blob` / `Ei/Blob`, which takes a
blob reference) → `DeductionImportService` (uses `CraPdfParser` + `CraTablesContainer`) →
`DeductionsRepository.ImportCpp/ImportTax(year, payPeriod, rows, yearsKept)`, keeping the last
2 years. Reads happen only through `TimesheetCalculatorService`; there is no endpoint to read
the tables back.

**Free-text search** — every name/email/text filter goes through
`Covenant.Infrastructure/Extensions/SearchExtensions.cs`; never write `ToLower().Contains` or
`EF.Functions.Like` by hand in a repository.

- `query.WhereSearch(term, x => x.FieldA, x => x.FieldB)` on an `IQueryable`, or
  `predicate.AndSearch(term, ...)` on an `Expression<Func<T, bool>>` (declare the variable as
  `Expression<...>`: extension methods don't bind on LinqKit's `ExpressionStarter`).
- The term is trimmed and split on whitespace. **Every word must appear in at least one field**
  (AND of words, OR of fields), so "perez juan" finds "Juan Carlos Pérez".
- Comparison is `unaccent_lower(field) LIKE '%word%' ESCAPE '\'`: case- and accent-insensitive,
  and `%`/`_` typed by the user are literal. `unaccent_lower` is an IMMUTABLE SQL function
  (`Scripts/Functions/unaccent_lower.sql`) over the `unaccent` extension, so it can be indexed.
- Pass the **separate entity columns** (FirstName, MiddleName, LastName, SecondLastName, Email)
  before the projection rather than a concatenated full name, so trigram indexes can apply.
- Skill filters (workers, candidates) use `context.SkillSearchPredicate`: a skill matches by text
  or when the term is the catalog `Value` or one of its `Aliases`, so "cb" finds "Counter Balance".
- `SearchExtensions.SimilarityPredicate` (pg_trgm `word_similarity`, threshold 0.4) is a
  typo-tolerant fallback, used only by the applicant and runner autocompletes when the exact
  search returns nothing.
- Extensions `unaccent` and `pg_trgm` are created by `Scripts/Schemas/extensions.sql`; on Azure
  Database for PostgreSQL they must be allow-listed in the server parameter `azure.extensions`
  first, or startup fails. Trigram GIN indexes live in `Scripts/Indexes/search_indexes.sql`;
  changing the body of `unaccent_lower` requires dropping and rebuilding those indexes.

**Health checks** — `AddCovenantHealthChecks` + `Covenant.Api/HealthChecks/` (tagged
`config`/`ready`/`live`) probe the connection strings `DefaultConnection`, `IdentityConnection`,
`FileStorageConnection`, `ServiceBusConnection`.

**API reference** — the OpenAPI document is generated by `Microsoft.AspNetCore.OpenApi`
(`AddOpenApi("v1")` + transformers in `Covenant.Api/Configuration/OpenApi/`) and written to
`.docs/technical/openapi.json` on every build by `Microsoft.Extensions.ApiDescription.Server`.
In Development and Staging the API serves the document at `/openapi/v1.json` and the Scalar UI at
`/scalar`.

For entities, enums, and the data model, see
[ENTITIES_RELATIONSHIPS.md](ENTITIES_RELATIONSHIPS.md). For the Request lifecycle rule
(`Status` is the single source of truth, no `IsOpen` flag), see
[.docs/business/REQUEST_STATE_MANAGEMENT.md](../business/REQUEST_STATE_MANAGEMENT.md).

---

## Async messaging (Azure Service Bus)

Custom implementation on `Azure.Messaging.ServiceBus` — **there is no MassTransit**.

| Piece | File |
|---|---|
| Client | `Covenant.Infrastructure/Services/SigookBusClient.cs`: implements `IMessagePublisher` (`Covenant.Common/Interfaces/`, send a JSON message with optional application properties, no Azure types) and `ISigookBusClient` (`Covenant.Infrastructure/Services/`, create processors, used only by the consumers) |
| Admin client (create queues/topics/subscriptions/rules) | `Covenant.Infrastructure/Services/SigookBusAdministrationClient.cs` |
| Consumer contract | `Covenant.Common/Interfaces/IAzureServiceBusConsumer.cs` (`Task OnInit()`) |
| Bootstrap | `Covenant.Api/BackgroundServices/SigookBackgroundService.cs` |
| Queue/topic names | `Covenant.Common/Configuration/ServiceBusConfiguration.cs` |

`SigookBackgroundService` (a `BackgroundService` registered in `Program.cs`) runs at startup:
applies pending EF migrations for `MyKeysContext`, `CovenantContext` and (when
`ConnectionStrings:IdentityConnection` is set) `IdentityContext`, executes the raw SQL in
`Covenant.Infrastructure/Scripts/`, seeds the 7 roles, runs `OpenIddictSeeder` (the
`api1`/`roles` scopes, the Sigook.Functions confidential client, and the `sigook.com`/`android`
public clients in Development), creates queues/topics/subscriptions if missing
(`ValidateCandidateQueue`, `BulkPayStubEmailQueue`, `InvitationQueue`,
`CreateApplicantTopic` with Teams/Email/RequestApplicant subscriptions), then calls `OnInit()` on
every registered consumer.

Consumers live in `Covenant.Api/Consumers/`; exactly **5** are registered as
`IAzureServiceBusConsumer` singletons in `AddAzureServiceBusConsumer`
(`ApiServicesConfiguration.cs`). They are the message counterpart of controllers: deserialize the
body, open a scope, call one Core.BL service, complete the message. No business logic in them.

| Consumer | Source | Service |
|---|---|---|
| `NewCandidateConsumer` | `ValidateCandidateQueue` | `ICandidateApplicationService.ProcessApplication` |
| `TeamsConsumer` | `CreateApplicantTopic` / Teams | `ICandidateApplicationService.NotifyFailure/NotifyApplication/NotifyCreation` |
| `RequestApplicantConsumer` | `CreateApplicantTopic` / RequestApplicant | `ICandidateApplicationService.RegisterApplicant` |
| `InvitationConsumer` | `InvitationQueue` | `IRequestInvitationService.Send` |
| `BulkPayStubEmailConsumer` | `BulkPayStubEmailQueue` | `IBulkPayStubEmailService.Send` |

There are no push notifications: the API does not talk to Firebase/FCM.

Local development connects to the **staging** Service Bus — services and controllers inject
`IMessagePublisher` (mockable) to send, never a concrete client.

---

## Authentication & Authorization

- **Covenant.Api is the OpenID Connect provider.** OpenIddict 7 serves `/connect/authorize`,
  `/connect/token`, `/connect/userinfo`, `/connect/endsession` and `/connect/revocation`
  (`Covenant.Api/Configuration/OpenIddictConfiguration.cs`, controller
  `Controllers/Identity/AuthorizationController.cs`). Enabled flows: authorization code + PKCE
  (Sigook.Web browser login), password (Sigook.Web and Sigook.App native login screens), refresh
  token (non-rolling, 30 days; access tokens last 1 hour) and client credentials (Sigook.Functions).
  Access tokens are plain signed JWTs (encryption disabled) with `aud = api1`; the API validates
  them in-process (`AddValidation().UseLocalServer()`), so there is no discovery round-trip.
  The issuer is `Identity:IssuerUri`; signing/encryption certificates come from Key Vault
  (`Identity:SigningCertificateName`, `Identity:EncryptionCertificateName`) outside Development,
  where OpenIddict's development certificates are used.
- **Clients and scopes** are rows in the identity database (`OpenIddictApplications`,
  `OpenIddictScopes`), managed through migrations or `OpenIddictSeeder`; there is no admin UI.
  The `android`/`ios` public clients use `password` + `refresh_token`; the web clients (`sigook.com`,
  `all2job*`) add `authorization_code` with PKCE. Public clients send `client_id` only.
- **Claims**: `sub`, `name`/`preferred_username`/`email`, `email_verified`, `nickname` (the
  Microsoft 365 email for staff), `role` (one claim per role; userinfo returns a string for one role
  and an array for several), `agencyId`/`companyId` user claims, `idp` (`local` or `oidc`). Roles and
  user claims are re-read from the database on every token issuance, so a role change reaches the
  token at the next refresh. The API reads the subject through `PrincipalExtensions.GetSubject()`
  (`sub`, falling back to `ClaimTypes.NameIdentifier` for the test handlers) and roles through
  `IsInRole` (OpenIddict identities use `role` as the role claim type).
- The **password grant** (`Controllers/Identity/AuthorizationController.cs`, `ExchangePassword`)
  rejects inactive users and unconfirmed emails, applies lockout
  (5 attempts / 5 min) and returns `error = invalid_grant` with machine-readable
  `error_description` codes from `Covenant.Common/Constants/SignInErrors.cs`
  (`invalid_credentials`, `inactive_user`, `email_not_confirmed`, `locked_out`). Password grant
  issues no `id_token`; clients build the profile from `/connect/userinfo`.
  Sigook.Web keeps `oidc-client-ts` (`src/app/security/`) for token storage/refresh and for the
  "Sign in with Microsoft 365" button (`signinRedirect` with `acr_values=idp:oidc`, which goes
  straight to the external provider via `Controllers/Identity/ExternalController.cs`).
- **Microsoft 365 accounts are re-checked after login.** The external callback stores the Entra
  `oid` as the `microsoft_oid` user claim and rejects the login when Graph reports
  `accountEnabled = false`. `UserSessionValidator` repeats that Graph check (and the
  `InactiveUsers` check) every time a token is issued or userinfo is served, so blocking sign-in in
  the Microsoft 365 admin center or deactivating a user in Sigook ends their session at the next
  token refresh. Results are cached 5 minutes per user (`Microsoft365AccountService`); a Graph
  outage or missing credentials fails open (session allowed, error logged).
  The OIDC sign-in and the Graph check use the identity app registration
  (`Identity:Microsoft365ClientId` / `Identity:Microsoft365ClientSecret`, tenant from
  `Microsoft365Configuration:TenantId`), which holds the `User.Read.All` application permission and
  the `{IssuerUri}/signin-oidc` redirect URIs. `Microsoft365Configuration:ClientId/ClientSecret` is a
  different registration, used only to send email through Graph.
- **Forgot password** is API-driven (`POST /Password/forgot` → 6-digit emailed code, 15-min TTL,
  5 attempts, 60-s resend cooldown; `POST /Password/reset` with `{email, code, newPassword}`).
  Codes live in the `PasswordResetCode` table (hashed). Email flooding limits, all silent (the
  response never changes, so they don't reveal whether an email exists): per user at most 3 codes
  per hour and 6 per 24 h, counted from `PasswordResetCode`. On top of that, `/Password/*` and the
  anonymous `POST /Account/*` endpoints share the
  `password-reset` rate-limit policy (`RateLimitingConfiguration`): 10 requests per client IP in a
  sliding 10-minute window, answering `429` beyond it. The client IP comes from `X-Forwarded-For`
  (`ForwardedHeadersOptions` trusts any proxy because the App Service front end is the only way
  in). Both Sigook.Web (`/forgot-password`)
  and Sigook.App (`/forgot-password` route, 2-step screen) consume it; Web and App also offer a
  resend-confirmation action when login fails with `email_not_confirmed`
  (`POST /Account/ResendConfirmationLink`, always `200` so it does not reveal whether an email exists).
- **Account-activation emails** link to Sigook.Web (`{WebClientUrl}/confirm-email` or
  `/create-password`, `?token=&id=`), built by `AccountNotificationService`. The pages post back to
  `POST /Account/ConfirmEmail` (`IUserAdministrationService.ConfirmEmail`) and
  `POST /Account/CreatePassword` (`IPasswordResetService.CreatePassword`, which also confirms the
  email); a bad or expired token answers `400 { error: "invalid_token" }`. The old
  `GET /Account/ConfirmEmailAddress|CreatePassword|ResetPassword` links still in inboxes redirect to
  those pages. The API serves no HTML pages: `Views/` only holds email templates.
- **Browser sign-in is Microsoft 365 only.** `/connect/authorize` without a session always goes to
  `External/Challenge` (also the cookie `LoginPath`); a rejected staff login lands on
  `{WebClientUrl}/login?error=invalid_user`. The callback only admits accounts whose email ends in
  `@covenantgroupl.com` or `@sigook.com` (`ExternalController.StaffEmailDomains`) and that match a
  Sigook user with at least one role.
- **User administration** (create user, agency/company claims, role and email changes,
  deactivation) happens in-process through `IUserAdministrationService`; the API writes the
  identity database directly (`ConnectionStrings:IdentityConnection`) and mirrors the user in its
  own `Users` table.
- **Roles**: exactly 7, lowercase, seeded at startup and defined in
  `Covenant.Common/Constants/CovenantConstants.cs` (`CovenantConstants.Role.*`, never literals).
  Role list, groups and scoping rules: `.docs/business/ROLES_PERMISSIONS.md`.
- **Policies** in `Covenant.Api/Authorization/PolicyConfiguration.cs`: `Agency`, `Recruiting`,
  `Sales`, `Company`, `Worker`, `Admin`, `SuperAdmin`. Every policy requires a role — there is no
  authenticated-only policy, no `Accounting` policy, and no cross-actor policies. An endpoint
  reachable by two actors is exposed once per actor (`Controllers/Agencies/`, `Controllers/Companies/`,
  `Controllers/Workers/`), each under its own policy, with the shared behaviour in a `Covenant.Core.BL`
  service. The default authentication scheme is the OpenIddict validation (bearer) scheme; the
  Identity application cookie only backs the Microsoft 365 sign-in and the authorize endpoint.

### Data isolation (multi-tenancy)

Claims are injected per-request by action filters in `Covenant.Api/Authorization/`:

- `AgencyIdFilter` — for agency staff. The accessible agencies are the `agencyId` claims of the
  access token (one per agency, copied from the identity
  database's `UserClaim` rows by `AuthorizationController.CreatePrincipal`; a master agency does not
  expand to its children).
  - `agencyIds` = the accessible agencies, or only those also listed in the `?agencyIds=` query
    (repeatable or comma separated) when the request sends it. Foreign ids are dropped, so an empty
    intersection lists nothing. Every list, report, dashboard and by-id lookup filters with it; grids
    send the query, detail calls do not and therefore see every accessible agency.
  - `agencyId` = the `?agencyId=` query when it is accessible, otherwise the first accessible one. Used only where one agency is needed: Agency Profile (profile, locations), sub-agency creation, candidate creation and the default agency of a new
    client.
  - Records keep their own agency: a new request takes its client's agency, the request form lists the
    personnel of the client's agency, and applicant/runner search uses the request's agency. A new
    client may send `agencyId` in the body; it must be one of `agencyIds`.
  - Read via `GetAgencyId()` / `GetAgencyIds()` in
    `Covenant.Common/Utils/Extensions/PrincipalExtensions.cs` or `ICurrentUserService`.
- `CompanyIdFilter` — same idea for company users.

Scoping rules:

- **Agency staff** see only their agency's data (`AgencyId` filter in every agency repository).
- **Sales users** additionally see only their own portfolio: the sales controllers
  (`Controllers/Agencies/Sales/`) pass the personnel id down, and
  `Covenant.Infrastructure/Repositories/Companies/CompanyRepository.cs` filters
  `CompanyProfile.SalesRepresentativeId == salesPersonnelId` (requests are filtered by the
  companies assigned to that rep in `RequestRepository`).
- **Company users** see only their company; **workers** see only their own profile/requests.

---

## Deployment

| | Staging | Production |
|---|---|---|
| Branch | `main` (auto-deploy on push) | `release/YYYY.MM.DD` (API + Web auto-deploy on branch creation and every push; other apps run manually on it) |
| API + identity | sigook-api-staging.azurewebsites.net (`staging.accounts.sigook.ca`) | sigook-api.azurewebsites.net (`accounts.sigook.ca`) |
| Web | sigook-web-staging.azurewebsites.net | sigook.azurewebsites.net |
| Marketing | lively-island-020c8260f.7.azurestaticapps.net | www.covenantgroupl.com |
| Functions | — | sigook-functions.azurewebsites.net |

Azure DevOps pipelines with path-based triggers and reusable templates
(`.azure-pipelines/templates/`); Docker builds for the API (context `Covenant.Api/`, image
`sigook.azurecr.io/api`) and Sigook.Web, zip deploy for the Functions, static build for
Covenant.Web. Full details: [PIPELINES.md](PIPELINES.md).

### Google Cloud

Everything Google lives in the single project `sigookapps` (number 475603730166, "Covenant Billing Account"):

| Resource | Used by | Where the credential lives |
|---|---|---|
| Google Play publishing (service accounts `playstore-ci`, `prod-playstore-ci`) | fastlane `android deploy` | Variable groups `SigookApp-Staging` / `SigookApp-Production` (`GOOGLE_PLAY_JSON_KEY`) |
| Geocoding API key "Sigook Api - Geocoding" | `GeocodeService` (company locations) | Key Vault `*-api--GeocodeGoogleConfiguration--Key` |
| Maps Embed API key "Sigook Web - Maps Embed" (referrers: sigook.com, sigook.ca, azurewebsites, localhost) | `mapsEmbedUrl` in `Sigook.Web/src/shared/request-detail/requestDetail.ts` | Hardcoded (public browser key, referrer-restricted) |
| Maps Static API key "Sigook App - Maps Static" (one key for Android and iOS: Google does not enforce Android/iOS app restrictions on Maps Static requests, only the API restriction holds, so the key is limited to the Maps Static API and baked into the binaries) | `JobLocationCard` in Sigook.App | Variable groups `SigookApp-Staging` / `SigookApp-Production` (`GOOGLE_MAPS_API_KEY`) |

---

## Database

PostgreSQL + EF Core 10, two databases with one context each. Migrations are applied
**automatically at API startup** by `SigookBackgroundService`; to add one:

```bash
dotnet ef migrations add MigrationName --project Covenant.Api/Covenant.Infrastructure --startup-project Covenant.Api/Covenant.Api --context CovenantContext
dotnet ef migrations add MigrationName --project Covenant.Api/Covenant.Infrastructure --startup-project Covenant.Api/Covenant.Api --context IdentityContext --output-dir Migrations/Identity
```

`IdentityContext` does not call `IdentityDbContext.OnModelCreating` (the identity tables keep their
historical shape: custom table names, `UserLogin`/`UserToken` keyed by `UserId` only, no
`AspNet*` indexes) and ignores the .NET 10 passkey entity. `Npgsql.EnableLegacyTimestampBehavior`
is switched on after `builder.Build()` in `Program.cs`; keep it there — `dotnet ef` runs `Program`
only up to the host build, so moving it earlier changes the design-time column types of every
`DateTime` property.

Conventions: PK `Id` (Guid) + human-facing sequential `NumberId` on major entities; FKs `{Entity}Id`;
`CreatedAt`/`UpdatedAt` timestamps; `CreatedBy`/`UpdatedBy` audit strings on newer entities.

Development commands: [DEVELOPMENT_COMMANDS.md](DEVELOPMENT_COMMANDS.md).
API endpoint reference: `openapi.json` (generated on build).
