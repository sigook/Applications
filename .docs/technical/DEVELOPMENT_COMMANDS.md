# Development Commands

## Covenant.Api solution (.NET 10)

One solution, `Covenant.Api/Covenant.Api.slnx`, holds the API (which also hosts the OpenIddict
authorization server), the shared libraries and the Azure Functions project. `global.json` pins
SDK `10.0.401`.

```bash
dotnet build Covenant.Api/Covenant.Api.slnx
dotnet run --project Covenant.Api/Covenant.Api
dotnet watch run --project Covenant.Api/Covenant.Api
dotnet test Covenant.Api/Covenant.Api.slnx                                            # All tests
dotnet test Covenant.Api/Covenant.Tests/Covenant.Tests.csproj                         # API unit tests
dotnet test Covenant.Api/Covenant.Integration.Tests/Covenant.Integration.Tests.csproj # Needs Docker (Testcontainers Postgres)
dotnet test Covenant.Api/Sigook.Functions.Tests/Sigook.Functions.Tests.csproj         # Functions unit tests

# Code coverage, same gate as the pipeline (from Covenant.Api/, Docker running; minimum 80% lines)
dotnet test Covenant.Api.slnx --settings coverage.runsettings --results-directory ./TestResults/coverage
dotnet tool restore
dotnet tool run reportgenerator "-reports:TestResults/coverage/**/*.cobertura.xml" "-targetdir:TestResults/report" "-reporttypes:Cobertura;Html"
dotnet run coverage-gate.cs TestResults/report/Cobertura.xml 80

# Migrations (run from the repo root; the API is the startup project for both contexts)
dotnet ef migrations add <Name> --project Covenant.Api/Covenant.Infrastructure --startup-project Covenant.Api/Covenant.Api --context CovenantContext
dotnet ef migrations add <Name> --project Covenant.Api/Covenant.Infrastructure --startup-project Covenant.Api/Covenant.Api --context IdentityContext --output-dir Migrations/Identity

# Gate after moving/renaming entities or EF configurations: must print "No changes have been made to the model since the last migration."
dotnet ef migrations has-pending-model-changes --project Covenant.Api/Covenant.Infrastructure --startup-project Covenant.Api/Covenant.Api --context CovenantContext
dotnet ef migrations has-pending-model-changes --project Covenant.Api/Covenant.Infrastructure --startup-project Covenant.Api/Covenant.Api --context IdentityContext
```

Key: shared cloud PostgreSQL (no local DB setup), Azure Service Bus for messaging. The API listens on
`https://localhost:44307`; the OpenID Connect discovery document is at
`https://localhost:44307/.well-known/openid-configuration` and the Scalar API reference at
`https://localhost:44307/scalar` (Development and Staging only).

## Sigook.Functions (.NET 10 Azure Functions, inside the Covenant.Api solution)

```bash
dotnet build Covenant.Api/Sigook.Functions/Sigook.Functions.csproj
dotnet test Covenant.Api/Sigook.Functions.Tests/Sigook.Functions.Tests.csproj
cd Covenant.Api/Sigook.Functions && func start   # Local run (requires Azure Functions Core Tools v4)
```

Functions (five, in two files): `NotificationSinExpiration`, `WarnLicensesExpiration`, `MarkOverdueInvoices` and `DeleteExpiredChats` (Timer triggers, `Covenant.Api/Sigook.Functions/Functions/ScheduleTasks.cs`); `CraTableUploaded` (Blob trigger, `Covenant.Api/Sigook.Functions/Functions/CraTables.cs`). They call the API over HTTP with a client-credentials token issued by the API itself (`ScheduleTasks:AccountsUrl`).

## Sigook.App (Flutter) - Requires Flutter `3.47.4`, JDK 17, Android SDK 37

```bash
cd Sigook.App
flutter pub get
flutter run --dart-define-from-file=.env.staging -t lib/main_staging.dart
flutter run --dart-define-from-file=.env.local -t lib/main_local.dart        # Needs Covenant.Api running locally (it also serves the OAuth endpoints)
dart run build_runner build --delete-conflicting-outputs  # Code gen (Freezed, Riverpod)
flutter test
flutter analyze
```

Each entry point reads its configuration from the matching `.env` file via `--dart-define-from-file`; without that flag the app boots into a red "Initialization Failed" screen listing the missing keys. `.env.local`, `.env.staging` and `.env.production` are committed (public values only; `APP_INSIGHTS_CONNECTION_STRING` stays empty and CI injects it). `.env.local` reaches the local Api from the Android emulator over plain HTTP (`http://10.0.2.2:5000`), allowed only in debug builds. Prerequisites, emulator setup and a local release build (signing with the debug key) are in `Sigook.App/README.md`.

**No flavors on either platform.** `android/app/build.gradle.kts` declares no `productFlavors` and `ios/Runner.xcodeproj` has a single scheme (`Runner`), so `--flavor` fails everywhere; the entry point plus the `--dart-define` values select the environment.

Android toolchain floor is enforced by Flutter itself and bumps with each release — 3.47.4 requires Gradle >= 8.14.0 (`android/gradle/wrapper/gradle-wrapper.properties`) and Kotlin >= 2.2.20 (`android/settings.gradle.kts`), and warns below Gradle 9.1.0 / AGP 9.0.1 / Kotlin 2.3.20, which is what the project uses. The app still applies the Kotlin Gradle Plugin (`android.builtInKotlin=false`) because `file_picker` and `package_info_plus` apply KGP themselves. Building with an older Flutter than the pinned one is untested.

First-time Windows setup also needs **Developer Mode** enabled (`start ms-settings:developers`), otherwise `flutter pub get` aborts with *"Building with plugins requires symlink support"*.

## Sigook.Web (Vue.js 3) - Requires Node `^20.19.0 || >=22.12.0` (engine-strict: older 20.x hard-fails)

Uses **pnpm** (pinned via `packageManager` field). Enable via `corepack enable` or `npm i -g pnpm`.

```bash
cd Sigook.Web
pnpm install && pnpm run dev     # Dev (Vite)
pnpm run build                   # Build (Vite)
pnpm run staging                 # Build staging (Vite)
pnpm run production              # Build production (Vite)
pnpm run type-check              # TypeScript check
pnpm run lint                    # ESLint
pnpm test                        # Unit tests (Vitest)
pnpm run test:watch              # Unit tests in watch mode
pnpm run test:ci                 # Unit tests + coverage + JUnit (full suite)
node scripts/test-affected.mjs --base <sha> --baseline <coverage-baseline.json>   # What CI runs: affected specs + coverage merged with a baseline (--full = whole suite + new baseline)
pnpm run format                  # Prettier
pnpm run preview                 # Preview production build
```

Note: output dir is `wwwroot/` (not `dist/`). Build tool is Vite; state is Pinia; UI is `buefy` 3.x.
Locally `VUE_APP_SECURITY_SERVER` points at the API (`https://localhost:44307`), which is also the
OpenID Connect authority.

## Covenant.Web (Vue.js 3) - Requires Node ^20.19.0 or >=22.12.0

Uses **pnpm** (pinned via `packageManager` field). Enable via `corepack enable` or `npm i -g pnpm`.

```bash
cd Covenant.Web
pnpm install && pnpm run dev     # Dev
pnpm run build:staging           # Build staging
pnpm run build:production        # Build production
pnpm run type-check              # TypeScript check
pnpm run lint                    # ESLint
```

Note: `build:staging`/`build:production` do NOT run vue-tsc (only plain `build` does) — type safety depends on the separate `type-check` step.

## Sigook.Mcp (Node 22, MCP server)

```bash
cd Sigook.Mcp
npm ci
npm test
```

Claude Code starts it from `.mcp.json` (server `sigook`, `SIGOOK_ENV=staging` by default). Override with `SIGOOK_ENV=local|staging|production`. The first `sigook_login` opens the browser for Microsoft 365 sign-in. People without the repo install it from the Azure Artifacts feed `sigook-tools` (`npm install -g @sigook/mcp`); see `.docs/technical/SIGOOK_MCP.md`.
