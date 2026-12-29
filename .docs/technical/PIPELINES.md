# CI/CD Pipelines - Azure DevOps

Documentation for all Azure DevOps pipelines in `.azure-pipelines/`.

## Overview

All pipelines run on the **self-hosted agent pool** `covenant-build-pool` and use **path-based triggers**. Covenant.Api and Sigook.Web deploy together through `sigook-staging-pipeline.yml` (staging) and `sigook-production-pipeline.yml` (production), which share `templates/release-template.yml`; the other apps deploy independently. The only exception is the iOS build/upload of Sigook.App, which runs on **Microsoft-hosted macOS** agents (`vmImage`, free tier: 1 parallel job, 1800 min/month, 60 min per job).

### Environment Strategy

`main` is the only long-lived branch. Production ships from `release/YYYY.MM.DD` branches cut from `main`.

| Branch | Environment | Deploy |
|--------|-------------|--------|
| `main` | Staging | Auto-deploy after build+test on every push (`Sigook-Staging` for Covenant.Api + Sigook.Web, plus Covenant.Web, Sigook.App and Sigook.Mcp on their paths) |
| `release/YYYY.MM.DD` | Production | `Sigook-Production` (Covenant.Api + Sigook.Web) runs automatically when the branch is created and on every later push. Covenant.Web, Sigook.App, Sigook.Mcp, Sigook.Functions and CognitiveServices are run manually from Azure DevOps choosing the release branch |

Every pipeline resolves its targets (environment, Docker tag, App Service / Static Web App, store track, URL) as compile-time variables: `refs/heads/release/*` → production values, any other ref → staging values. Deploys run as a `deployment` job bound to the Azure DevOps environment `staging` or `production` (Pipelines → Environments), which records the deploy history per environment. Both environments are shared by these apps and have no approvals or checks; adding one in the UI gates every production deploy of those apps without YAML changes. The pipelines must be authorized on the environments they deploy to.

All checkouts are shallow (`fetchDepth: 1`).

### PR Validation Strategy

- **PRs to `main`**: Full validation (build, test, lint). Primary quality gate. For Covenant.Api and Sigook.Web the `Sigook-Staging` run validates only the app(s) the PR changes against `main` (see [Change detection](#change-detection)). The required checks on `main` (GitHub ruleset `main-applications`) are `Sigook-Staging`, `SigookApp-CICD` and `CovenantGroup-CICD`; a run skipped by its path filter reports neutral and does not block the merge. Sigook.Functions and CognitiveServices also validate PRs to `main`.
- **Direct push to `main`**: Full flow (build, test, deploy to staging). For Covenant.Api and Sigook.Web only the app(s) changed since the last successful run are built and released.
- **Release branches** get no PRs: they are created from `main` and only receive cherry-picked hotfixes. GitHub ruleset `release-branches` blocks deleting and force-pushing `release/*`.

### Cutting a release

1. On GitHub, create the branch `release/YYYY.MM.DD` from `main` (date of the cut, e.g. `release/2026.11.19`)
2. `Sigook-Production` starts by itself and deploys to production whichever of Covenant.Api and Sigook.Web changed since the last successful production run, then sends the Notify email
3. When the release must also ship Covenant.Web, Sigook.App, Sigook.Mcp, Sigook.Functions or CognitiveServices, run that pipeline in Azure DevOps choosing the release branch

**Hotfix:** merge the fix to `main` first (it reaches staging), then `git cherry-pick` it onto the active release branch and push: `Sigook-Production` redeploys the app(s) the fix touches. Re-run the other pipelines on the release branch only if the fix touches them. Release branches are never merged back into `main`.

### Shared Azure Resources

| Resource | Value |
|----------|-------|
| Container Registry | `sigook.azurecr.io` |
| ACR Service Connection | `acrServiceConnectionSigook` |
| Azure Subscription | `SigookPipelines` |

---

## Pipeline Summary

| Pipeline | File | Trigger Path | Stages | Deploy Target |
|----------|------|-------------|--------|---------------|
| Staging (`Sigook-Staging`) | `sigook-staging-pipeline.yml` | `Covenant.Api/**`, `Sigook.Web/**` on `main` and PRs to `main` | Build (DetectChanges → API and/or Web) → Deploy → WebFullSuite (`main` only) | `sigook-api-staging` + `sigook-web-staging` |
| Production (`Sigook-Production`) | `sigook-production-pipeline.yml` | Any push to `release/*` (no path filter), branch creation included | Build (DetectChanges → API and/or Web, promoted when already validated) → Deploy → Notify | `sigook-api` + `sigook` |
| Covenant.Web | `covenant-web-pipeline.yml` | `Covenant.Web/**` | CI_CD (Build and Test job → Deploy job) → Notify | Static Web Apps: `covenantgroup-staging-swa` / `covenantgroup-swa` |
| Sigook.App | `sigook-app-pipeline.yml` | `Sigook.App/**` | Analyze+Validate → Version → Build AAB ‖ Build IPA+App Store Connect → Google Play → Notify | Google Play (closed testing/production) + TestFlight/App Store |
| Sigook.App iOS Bootstrap | `sigook-app-ios-bootstrap-pipeline.yml` | Manual only (no trigger) | Migrate iOS project | Artifact `ios-bootstrap` (no deploy) |
| Sigook.Functions | `sigook-functions-pipeline.yml` | `Covenant.Api/Sigook.Functions/**` (PRs to main only) | Build+Test+Publish+Deploy (single job) | `sigook-functions` (production only) |
| CognitiveServices | `cognitiveservices-pipeline.yml` | `Sigook.CognitiveServices/**` | Build+Publish+Deploy (single job) | `sigook-cognitive-services` (production only) |
| Sigook.Mcp (`SigookMcp-CICD`) | `sigook-mcp-pipeline.yml` | `Sigook.Mcp/**` on `main` and PRs to `main`; manual on `release/*` | Build+Test+Publish (single job) | Azure Artifacts feed `sigook-tools` (prerelease from `main`, stable from `release/*`) |
| Staging Refresh | `database-refresh-pipeline.yml` | Manual only (no trigger) | RefreshDatabases + RefreshFiles (independent, each behind a boolean parameter) | Postgres `sigook` (`CovenantCoreStaging`, `CovenantSecurityStaging`) and blob containers `files`, `invoices`, `paystubs` of `sigookfilesstaging` |

**Note:** Only the CI `trigger:` blocks of the `main` pipelines exclude `**/*.md` (documentation pushes don't trigger builds). The `pr:` blocks of `sigook-staging-pipeline.yml` and `covenant-web-pipeline.yml` have no exclude, so docs-only PRs still start a run (DetectChanges finds no app changed and skips both build jobs).

The identity server is part of `Covenant.Api` (OpenIddict), so it ships with the API image and has no pipeline of its own. The `sigook-app-pipeline.yml` `trigger:` and `pr:` blocks exclude the store screenshots (`Sigook.App/fastlane/screenshots/**` and `Sigook.App/fastlane/metadata/android/*/images/**`), so committing images refreshed by the Screenshots pipeline does not start an App build. The `sigook-staging-pipeline.yml` CI trigger excludes `Covenant.Api/Sigook.Functions/**` and `Covenant.Api/Sigook.Functions.Tests/**`; those folders belong to the Functions pipeline, and DetectChanges ignores them too, so a PR touching only them does not run the API job.

---

## Pipeline Details

### Release (Covenant.Api + Sigook.Web)

**Build naming:** `Sigook-Staging-YYYYMMDD.r` (staging) / `Sigook-Production-YYYYMMDD.r` (production)

Two pipeline definitions run the same template, `templates/release-template.yml` (parameters, pool, variables and stages), through `extends`:
- `sigook-staging-pipeline.yml` (`Sigook-Staging`): `main` with path filters, plus PR validation
- `sigook-production-pipeline.yml` (`Sigook-Production`): `release/*` with **no path filter**, `pr: none`. Azure Pipelines only triggers a new branch with path filters when the branch brings changes inside those paths, and a release branch cut from `main` brings none, so this trigger must stay unfiltered. DetectChanges decides which apps each push releases

**PR runs:** every PR to `main` touching `Covenant.Api/**` or `Sigook.Web/**` runs the build job of each changed app without publishing images; Deploy and Notify are skipped.

**Trigger:** Automatic on push to `main` touching `Covenant.Api/**` or `Sigook.Web/**` (`batch: true`, so pushes during a run are grouped into the next one; `*.md` and the Functions folders are excluded) → staging. Automatic on creation of / push to `release/*` → production. Parameters `deployApi` and `deployWeb` are both `true` by default; clearing one leaves that app out at compile time. A manual run releases every app whose parameter is checked, changed or not.

#### Change detection

The first job of the Build stage, `DetectChanges` (`templates/detect-changes.yml`), sets the output variables `detect.api`, `detect.web` and `detect.baseSha`:

| Run | Compared against (`baseSha`) | Result |
|-----|------------------------------|--------|
| Manual | — | Both `true` |
| PR | Tip of the target branch (`main`) | Apps changed by the PR |
| `main` | Commit of the last **succeeded** run of `Sigook-Staging` on `main` | Apps changed since then |
| `release/*` | Commit of the last **succeeded** run of `Sigook-Production` (any release branch) | Apps changed since then |

- API = any file under `Covenant.Api/` except `*.md`, `Covenant.Api/Sigook.Functions/` and `Covenant.Api/Sigook.Functions.Tests/`; Web = any file under `Sigook.Web/` except `*.md`
- Both are `true` when the diff touches `sigook-staging-pipeline.yml`, `sigook-production-pipeline.yml` or `.azure-pipelines/templates/`, when there is no previous succeeded run, or when the base commit cannot be fetched or diffed
- Comparing against the last succeeded run (not the previous commit) keeps `batch: true` correct and makes a failed run's changes ride along with the next one
- The previous run is looked up with `System.AccessToken` (`_apis/build/builds`) and its commit is fetched shallow (`git fetch --depth=1 origin <sha>`)
- A cleared `deployApi`/`deployWeb` parameter forces its output to `false`. Caveat: a succeeded manual run with one app cleared moves the base past that app's changes; queue it again manually if needed

#### Promotion of validated content

Production does not repeat the validation of content that already passed it. The step `validated` of `DetectChanges` identifies each app by the git tree hash of its folder (`git rev-parse HEAD:Covenant.Api`, `HEAD:Sigook.Web`) and looks for the proof that the same content was validated:

| App | Proof | Written by | What `release/*` does when it exists |
|-----|-------|------------|--------------------------------------|
| API | Image `sigook.azurecr.io/api:tree-<hash>` | The API job, on `main` and `release/*`, after the tests and the coverage gate | `Promote_Api_Image` (`templates/api-promote-job.yml`) tags that image with `latest_production` and `$(Build.BuildId)`; the API build job is skipped |
| Web | Build tag `web-validated-<hash>` on an Azure DevOps run | The full unit test suite, after lint and type-check pass (`main` and `release/*`) | The Web job skips lint, type-check, unit tests and coverage; it still builds the bundle and the image, because the Vite mode is per environment |

- Without the proof (a hotfix whose folder differs from what `main` validated, an unfinished or failed full suite, a deleted tag or image, a failed lookup) the release validates and builds that app in full
- The API image is the same for both environments: `ASPNETCORE_ENVIRONMENT` and the App Service settings select the environment at startup
- The hash covers the whole folder, so a change to `*.md` or `Sigook.Functions` also changes it
- Manual runs promote too. To force a full API build, delete the `tree-<hash>` tag from the registry; for Web, remove the build tag from the run

**Stage 1 - Build and Test:** the API job (`templates/api-build-job.yml`) and the Web job (`templates/web-build-job.yml`) validate each app and push the images on `main` and `release/*`. Each job depends on `DetectChanges` and runs only when its app changed; otherwise it is *Skipped* and the stage still succeeds. A failure in either job stops the release before Azure is touched.

**Stage 2 - Deploy** (`main` and `release/*` only; one `deployment` job on environment `staging`/`production`, skipped when no app changed). The job maps `detect.api`/`detect.web` to `apiChanged`/`webChanged` and each step's `condition` skips the steps of an unchanged app, so when both changed the order below is kept and the API always goes live before the Web:
1. Web: start the `warmup` slot and deploy the image
2. API: start the `warmup` slot and deploy the image; the new version boots and runs the EF migrations
3. Swap API
4. Swap Web
5. Stop both slots (`always()`)

Web is prepared first so a failure there happens before the migrations, and the API boots as late as possible because its slot consumes Service Bus messages while it runs. API swaps first because the previous Web bundle keeps working against an API whose changes are backward compatible. If the Web swap fails, the API is already live: re-run the Deploy stage. Between the two swaps new page loads run the previous Web against the new API.

**Web Full Suite** (`main` only, after Deploy, `templates/web-full-suite-job.yml`): runs the full Sigook.Web unit test suite and records `web-validated-<hash>`. Skipped when Web did not change, when that content is already recorded, or when the Web job already ran the full suite. Staging is already updated when it starts, but the run stays in progress until it ends: it holds the only agent, and `batch: true` queues later pushes to `main` behind it. A failure marks the run as failed, so the next run compares against an older base and validates Web again.

**Stage 3 - Notify** (production only, `Sigook-Notifications`, depends on Build and Deploy): one job per appType (`platform`, `api`, `agency-portal`, from the template parameter `notifications`); the job whose `detect.api`/`detect.web` pair matches runs, so a single email goes out per release and none when nothing changed.

### Covenant.Api (.NET 10)

Built and deployed by [Release](#release-covenantapi--sigookweb).

**Build and Test** (one job, template: `api-build-job.yml`):
- .NET SDK 10.0.401 (template: `dotnet-setup.yml`)
- Build `Covenant.Api/Covenant.Api.slnx` (template: `dotnet-build-test.yml`; packages come from nuget.org only, see `Covenant.Api/nuget.config`)
- Unit tests: `Covenant.Tests`, `Sigook.Functions.Tests`
- Integration tests: `Covenant.Integration.Tests`
- Code coverage gate: both test steps run with `--settings Covenant.Api/coverage.runsettings` (Microsoft code coverage, Cobertura). ReportGenerator (local tool in `Covenant.Api/dotnet-tools.json`) merges the reports, `PublishCodeCoverageResults@2` shows them in the run's Code Coverage tab, and `dotnet run coverage-gate.cs` fails the build when **line coverage is below 80%** (`minLineCoverage`), so nothing is published or deployed. Measured over `Covenant.Api`, `Covenant.Common`, `Covenant.Core.BL`, `Covenant.Documents`, `Covenant.Infrastructure` and `Sigook.Functions`; EF migrations, Razor views, `obj/` and source-generated code (`[GeneratedCode]`, `*.g.cs`) and `[ExcludeFromCodeCoverage]` members are excluded
- Release on `main`/`release/*` only (the steps are left out of PR runs at compile time): `dotnet publish --no-build` of `Covenant.Api.csproj` into `$(Build.ArtifactStagingDirectory)/api`, then Docker build + push with that folder as build context
- Docker tags: `latest_staging` (`main`) or `latest_production` (`release/*`), the immutable `$(Build.BuildId)` and `tree-<hash>` (see [Promotion of validated content](#promotion-of-validated-content))
- Dockerfile: `Covenant.Api/Dockerfile` — runtime-only (`aspnet:10.0` + the published output); the solution is compiled once, on the agent
- Cleanup of `bin/`/`obj/` runs on every run, PRs included

**Deployed by Release:**
- Zero-downtime slot swap (see [Zero-downtime deploys](#zero-downtime-deploys)) through `slot-prepare.yml`, `slot-swap.yml` and `slot-stop.yml`, deploying `sigook.azurecr.io/api:$(Build.BuildId)`
- Staging: `https://sigook-api-staging.azurewebsites.net`
- Production: `https://sigook-api.azurewebsites.net`

### Sigook.Web (Vue.js 3 + Docker + Nginx)

Built and deployed by [Release](#release-covenantapi--sigookweb).

**Build and Validate** (one job, template: `web-build-job.yml`):
- Node.js 22 via shared template
- pnpm via corepack, version resolved from the `packageManager` field in package.json (the `npm i -g` fallback reads the same field)
- Cache pnpm content-addressable store (by `pnpm-lock.yaml`)
- Lint with ESLint, TypeScript type-check (the only `vue-tsc` run)
- Unit tests with Vitest through `scripts/test-affected.mjs`; a failing test, or coverage below the floor in `test-thresholds.json` (read by `vitest.config.ts` and by the script, raised toward the 80% target as tests are added), fails the PR:
  - **Coverage baseline:** every `main` run whose Web job succeeds publishes the artifact `web-coverage` (`coverage/coverage-baseline.json`: the full Istanbul coverage of that commit, keyed by paths relative to `Sigook.Web/`). Step *Find Coverage Baseline* takes the newest completed `main` run of the same definition that has it (`_apis/build/builds/{id}/artifacts?artifactName=web-coverage` answers 404 otherwise), fetches its commit shallow and downloads it
  - **Affected run** (`main` and PRs, when a baseline exists): `vitest related` runs only the specs that import a file of `Sigook.Web/src/` changed since the baseline's commit (a changed `<name>.spec.ts` also counts its `<name>.ts`/`<name>.vue`), with `COVERAGE_PARTIAL=1` so Vitest skips its thresholds. The script then takes the new coverage of the changed files, the baseline's for the rest, drops deleted files, writes Cobertura + the new baseline and checks the totals against `test-thresholds.json`. Since `vitest related` runs every spec importing a changed file, the merged totals equal a full run (verified locally: identical counts)
  - **Full run** (`vitest run --coverage`, same as `test:ci`): in the Web Full Suite stage of `main`, and on `release/*` when that content has no `web-validated-<hash>` tag; elsewhere when there is no baseline or the diff touches `package.json`, `pnpm-lock.yaml`/`pnpm-workspace.yaml`, `vite.config.ts`/`vitest.config.ts`, `tsconfig*.json`, `test-thresholds.json`, `scripts/` or `src/testing/`
  - Not detected by an affected run: a spec that `vi.mock`s a module it never imports, and coverage drift in unchanged files whose specs exercise a changed dependency; the full run catches both, and no Web content reaches production without one
  - JUnit results (`test-results/junit.xml`) go to the run's Tests tab and Cobertura coverage (`coverage/cobertura-coverage.xml`) to its Code Coverage tab, both published even when tests fail
- Release on `main`/`release/*` only: token replacement in `index.html`, `public/**/*.html` and `public/**/*.json` (version injection using `#{...}#` tokens)
- `pnpm exec vite build --mode staging|production` into `wwwroot/` — runs on PRs too (always `staging`) so bundling errors fail the PR
- Release on `main`/`release/*` only: Docker build + push. `Sigook.Web/Dockerfile` is Nginx alpine copying the prebuilt `wwwroot/`; `.dockerignore` allowlists only `wwwroot` and `nginx.conf`
- Image: `sigook.azurecr.io/web:<tag>` plus the immutable `$(Build.BuildId)`

**Deployed by Release:**
- Same slot swap as the API, deploying `sigook.azurecr.io/web:$(Build.BuildId)` to the `warmup` slot
- Staging: `https://sigook-web-staging.azurewebsites.net`
- Production: `https://sigook.azurewebsites.net`

### Zero-downtime deploys

All four container apps (`sigook-api`, `sigook`, `sigook-api-staging`, `sigook-web-staging`) live in resource group `Sigook` on the single App Service plan `Sigook` (**P0v3**; slots need Premium/Standard). Each app has a `warmup` slot (`<app>-warmup.azurewebsites.net`):

- The pipeline deploys to the slot, App Service warms it up by pinging `WEBSITE_SWAP_WARMUP_PING_PATH` (`/health`) until it returns `WEBSITE_SWAP_WARMUP_PING_STATUSES` (`200`), and only then swaps. Both are slot settings on both sides
- App Service Health Check is `/health` on every app and slot. The API maps it in `UseCovenantHealthChecks`; Sigook.Web answers it from `nginx.conf` (`location = /health`), and `sigook-web-staging` (plus its slot) lists `/health` in Easy Auth `globalValidation.excludedPaths` so the probe is not answered with 401
- The slot is stopped after the swap: the previous version would otherwise keep running `SigookBackgroundService` (Service Bus consumers). The next deploy starts it again
- Managed identities do **not** swap. Each slot has its own system identity with the same Key Vault roles as its app: API slots get `Key Vault Secrets User` on the vault plus `Key Vault Certificate User` on `sigook-identity-signing` and `sigook-identity-encryption`; `sigook-web-staging/warmup` gets `Key Vault Secrets User` on `staging-web--EasyAuth--ClientSecret`. Easy Auth (`authsettingsV2`) is configured on both `sigook-web-staging` and its slot
- Rollback: start the slot (it still holds the previous image) and swap again
- EF migrations run when the new version boots in the slot, so for the warm-up window the live version runs against the migrated schema; keep migrations backward compatible
- Open Sigook.Web tabs keep the old bundle after a swap. `App.vue` compares the running build (`<meta name="build">` in `index.html`) with `/version.json` (served `no-store`) every 5 minutes and whenever the tab becomes visible, and shows `AppVersionToast` when they differ. Lazy chunks of the old build no longer exist in the new image, so `main.ts` reloads the page on `vite:preloadError` (at most once every 10 s, tracked in `sessionStorage`)

### Covenant.Web (Vue.js 3 + Azure Static Web Apps)

**Build naming:** `CovenantWeb-YYYYMMDDr`

Two stages: Stage 1 `CI_CD` (job 1 "Build and Test", job 2 "Deploy"), Stage 2 "Notify".

**Stage 1 (CI_CD) - Job 1: Build and Test:**
- Node.js 22 via shared template
- pnpm via corepack, version resolved from the `packageManager` field in package.json (the `npm i -g` fallback reads the same field)
- Cache pnpm content-addressable store (by `pnpm-lock.yaml`, with an OS-only restore key)
- Type checking: `pnpm run type-check`
- Linting: `pnpm run lint`
- Unit tests with Vitest (`pnpm run test:ci`); a failing test, or coverage below the floor in `vitest.config.ts` (`coverage.thresholds`, raised toward the 80% target as tests are added), fails the run. JUnit results (`test-results/junit.xml`) go to the run's Tests tab and Cobertura coverage (`coverage/cobertura-coverage.xml`) to its Code Coverage tab, both published even when tests fail
- Build: `pnpm run build:staging` (`main` and PRs) or `pnpm run build:production` (`release/*`)
- Verify `dist/index.html` exists
- Publish `dist/` as artifact `covenantweb-dist` (only on direct push, not PRs)

**Stage 1 (CI_CD) - Job 2: Deploy** (only on push to `main` or a manual run on `release/*`; `deployment` job on environment `staging`/`production`):
- Deploy prebuilt `dist/` via `AzureStaticWebApp@0` (`skip_app_build: true`)
- Target SWA name and resource group are compile-time variables; the deployment token is fetched at deploy time via `AzureCLI@2` + `SigookPipelines` service connection (`az staticwebapp secrets list`) — no manual pipeline variables needed
- SPA routing handled by `Covenant.Web/public/staticwebapp.config.json` (navigationFallback to `index.html`)
- Staging: `https://lively-island-020c8260f.7.azurestaticapps.net` (SWA `covenantgroup-staging-swa`, Free tier)
- Production: `https://www.covenantgroupl.com` (SWA `covenantgroup-swa`, Free tier, default host `ambitious-bush-0eb4f540f.7.azurestaticapps.net`)

**Stage 2 - Notify** (production only, uses `Sigook-Notifications` variable group):
- Sends deployment email via Microsoft Graph API (template: `notify-deployment.yml`, appType: `website`)

### Sigook.App (Flutter iOS + Android)

**Build naming:** `Sigook.App-YYYYMMDDr`

**Environment mapping** — a single app identity per store (`com.all2job.all2job` / `com.sigook.sigook`); staging and production differ only in the entry point and the `--dart-define` values, and are separated in the stores by track/group:

| Branch | Environment | Android | iOS |
|--------|-------------|---------|-----|
| `main` (auto) | staging (`lib/main_staging.dart`, group `SigookApp-Staging`) | Google Play closed testing track `Closed Testing - SIGOOK V2` (custom track, addressed by its display name) | TestFlight internal group `Staging` |
| `release/YYYY.MM.DD` (manual run) | production (`lib/main_production.dart`, group `SigookApp-Production`) | Google Play `production` (live after Google review) | App Store, submitted for review automatically (`automatic_release`) |

The CI trigger uses `batch: true`: pushes that land while a run is in progress are grouped into one next run, so a burst of commits spends a single iOS build of hosted macOS minutes. All checkouts are shallow (`fetchDepth: 1`).

**Stage 1 - Validate & Test** (all pushes and PRs, Linux):
- Pinned Flutter via `templates/flutter-setup.yml` (fails if the version on PATH is not `flutterVersion`)
- `flutter analyze --no-fatal-infos`, `flutter test`
- Verify build config: `flutter build apk --debug --dry-run`

**Stage 2 - Version** (push to `main` / run on `release/*` only, Linux, no checkout). One job computes and exposes:
- `appVersionName` = `YYYY.M.D`
- `appVersionCode` = `YYYYMMDDFF` where `FF` is the fraction of the UTC day (`minuteOfDay * 100 / 1440`, 0-99, 14.4-minute slots). The Android `versionCode` cap is 2100000000, so `YYYYMMDD` leaves exactly two digits; slots beat hours because a re-run in the same slot is the only collision left
- `iosBuildNumber` = `YYYYMMDDHHMM` (`CFBundleVersion`; minute precision so a same-hour staging + production upload never collides in App Store Connect)

Both build stages read them as `stageDependencies.Version.Calculate.outputs['CalculateVersion.<name>']` at job level.

**Stage 3 - Build Android** (Linux, parallel with Build iOS):
- Variable groups: `SigookApp-Staging` or `SigookApp-Production` + `SigookApp-Android` (signing)
- Download keystore from secure files (`sigook.jks`)
- No pipeline caching: the self-hosted VM keeps `~/.gradle` and `~/.pub-cache` on disk between runs, so `Cache@2` only added upload/download time
- Android platform read from `compileSdk`/`compileSdkMinor` in `build.gradle.kts`; NDK 28.2.13676358
- `SCOPES` must equal `openid,profile,api1,offline_access` exactly (extra scopes make the authorization server answer `invalid_scope`)
- Build: `flutter build appbundle -t <entry> --release` with one `--dart-define` per env var
- AAB signing verification with `jarsigner`; publish artifact `sigookapp-android-<env>`

**Stage 4 - Build and Deploy iOS** (hosted macOS `macosImage`, parallel with Build Android, `timeoutInMinutes: 60`; a single job, so the upload does not boot a second hosted agent):
- Variable groups: `SigookApp-Staging` or `SigookApp-Production` + `SigookApp-iOS`
- `xcode-select` to `xcodeVersion` (fails listing the installed versions when the image no longer ships it)
- Cache: Flutter SDK (`flutter-setup.yml` with `cacheSdk: true`), Flutter pub (by `pubspec.lock`), CocoaPods (by `ios/Podfile` + `pubspec.lock`, not `Podfile.lock`, which `pod install` rewrites on the runner); `fastlane-setup.yml` (Bundler)
- `pod install` with a retry that only re-runs on transient network errors
- Same `SCOPES` check, then `bundle exec fastlane ios build entry_point: version: build_number: match_readonly:` (see Fastlane below)
- Publish artifact `sigookapp-ios-<env>`
- Upload step `DeployAppStoreConnect` (fastlane uploads through Apple's Transporter, which does not exist on Linux): `bundle exec fastlane ios <beta|release> ipa:<path> version:<appVersionName>`. A failed upload fails the run; the step also exposes `deployStatus` (`success`/`failed`) as an output variable
- Pipeline parameter `matchReadonly` (default `true`): set to `false` only on the first run so match creates the certificate and profile

**Stage 5 - Deploy Android to Google Play** (Linux): downloads the AAB and runs `fastlane android deploy aab:<path> track:"<Closed Testing - SIGOOK V2|production>"` with `GOOGLE_PLAY_JSON_KEY`. A failed upload fails the run; the step `DeployGooglePlay` also exposes `deployStatus` (`success`/`failed`) as an output variable.

**Store screenshots** (pipeline parameter `uploadStoreScreenshots`, default `false`): when set, the run also pushes the screenshots committed under `Sigook.App/fastlane/` to the store listings. Android (`fastlane android screenshots`, after the Play deploy) runs on any branch because the Play listing is shared by every track. iOS (`fastlane ios screenshots version:`) runs only on `release/*`, right before `ios release`: App Store Connect only accepts new screenshots on a version that is not live yet, so they are attached to the version the run is about to submit. Capturing the screenshots is a separate manual pipeline (see *Sigook.App Store Screenshots* below).

**Stage 6 - Notify** (production only, `Sigook-Notifications` variable group): deployment email via Microsoft Graph (template `notify-deployment.yml`, appType `mobile`, version `appVersionName`). Runs only when the previous stages succeeded and both `deployStatus` outputs are `success`.

**Fastlane** (`Sigook.App/fastlane/`): `Appfile` (bundle id, team, package), `Matchfile` (git storage, `appstore` type, `readonly`), `Fastfile`:
- `android deploy track:` — `upload_to_play_store` with `release_status: completed`, no metadata/screenshots
- `android screenshots` — `upload_to_play_store` with every upload skipped except screenshots: replaces the phone and tablet screenshots of the listing with `fastlane/metadata/android/<locale>/images/{phone,sevenInch,tenInch}Screenshots/*.png` (2-8 files per folder; phone 1080x1920, tablets 1600x2560). supply clears each image type it uploads, so a folder that exists replaces everything Play had in that slot. Fails when all three folders are empty
- `ios screenshots version:` — `upload_to_app_store` with `skip_binary_upload`, `skip_metadata`, `overwrite_screenshots`, `submit_for_review: false`: replaces the screenshots of that App Store version (creating it when it does not exist yet) with `fastlane/screenshots/<locale>/*.png`. deliver infers the device from the image size (1320x2868 = iPhone 6.9", 2064x2752 = iPad 13"; both are mandatory because the app targets iPad). The lane first resolves the listing locales (`store_locales`) and fails when a folder names a locale the listing does not have
- `ios build` — `setup_ci` (temporary keychain) → `match` (`git_basic_authorization` derived from `System.AccessToken`) → `update_code_signing_settings` on `Runner`/`Release` (manual signing, `Apple Distribution`, match profile; edits the checkout only) → `flutter build ios --release --no-codesign` with `--build-name/--build-number` and the nine `--dart-define` values from the environment → `build_app` (`app-store` export, `manageAppVersionAndBuildNumber: false`). The lane reads them from `ENV`, and Azure DevOps never exposes a **secret** variable as an environment variable, so every secret the lane needs is mapped explicitly in the `env:` block of the `Build iOS IPA` step (`APP_STORE_CONNECT_API_KEY`, `MATCH_PASSWORD`, `APP_INSIGHTS_CONNECTION_STRING`, `GOOGLE_MAPS_API_KEY`). `APP_INSIGHTS_CONNECTION_STRING` and `GOOGLE_MAPS_API_KEY` are optional for the lane, so forgetting the mapping does not fail the build: it silently ships an iOS binary that sends no telemetry (the Android step uses `$(VAR)` macros inside the script, which do expand secrets)
- `ios beta` — `upload_to_testflight` to the internal group `Staging` (`distribute_external: false`; an external group would trigger Beta App Review for every daily version)
- `ios release` — `upload_to_app_store` with `submit_for_review`, `automatic_release`, `reject_if_possible`, export compliance = no encryption. Release notes come from `IOS_RELEASE_NOTES` (default text) and are written to every locale the App Store listing already has (`store_locales` private lane, resolved through the App Store Connect API): submission fails with `You must provide a value for the attribute 'whatsNew'` when any locale is left empty
- iOS plugins are kept on CocoaPods (`config: enable-swift-package-manager: false` in `pubspec.yaml`) because `image_cropper` and `file_picker`'s `DKImagePickerController` require incompatible `TOCropViewController` majors under SPM

**Required Variable Groups:**
- `SigookApp-Staging`: `AUTH_AUTHORITY`, `API_BASE_URL`, `CLIENT_ID`, `REDIRECT_URI`, `POST_LOGOUT_REDIRECT_URI`, `SCOPES`, `APP_NAME`, `APP_INSIGHTS_CONNECTION_STRING`, `GOOGLE_MAPS_API_KEY` (the "Sigook App - Maps Static" key, shared by Android and iOS; optional, the job location card shows no map image without it), `GOOGLE_PLAY_JSON_KEY`, `SCREENSHOT_USER` / `SCREENSHOT_PASSWORD` (secret; the staging worker account the screenshots pipeline signs in with — a worker with presentable data, never the store review account)
- `SigookApp-Production`: Same variables with production values
- `SigookApp-Android`: `KEYSTORE_FILE`, `KEY_PASSWORD`, `KEY_ALIAS`
- `SigookApp-iOS`: `APP_STORE_CONNECT_KEY_ID`, `APP_STORE_CONNECT_ISSUER_ID`, `APP_STORE_CONNECT_API_KEY` (secret, base64 of the `.p8`, App Manager role), `MATCH_GIT_URL` (private Azure Repos git repo holding the encrypted certificate/profile), `MATCH_PASSWORD` (secret, match encryption passphrase), `IOS_RELEASE_NOTES` (optional)

**Required Secure Files:**
- `sigook.jks` - Android keystore for app signing

**Apple / Google prerequisites outside the repo:**
- App Store Connect API key (App Manager); the build service the jobs run as (the organization-level one unless the job authorization scope is limited to the project) needs `Contribute` on the `MATCH_GIT_URL` repo
- TestFlight internal group `Staging` with automatic distribution **off** (otherwise production uploads flow to staging testers). The `beta` lane adds the build to that group without submitting it for beta review (`submit_beta_review: false`): internal groups need no review, and a second `main` build in the same day's train would otherwise be rejected with "Another build is in review" before being added to the group
- Google Play closed testing track `Closed Testing - SIGOOK V2` with the tester list (a release on any other track is invisible to them); the service account behind `GOOGLE_PLAY_JSON_KEY` needs "Release to production" and "Manage testing tracks"; Managed publishing off
- Play serves every user the highest `versionCode` across all tracks they are enrolled in and never downgrades, so an enrolled tester runs the staging build whenever `main` was released after the last release branch (and sees the "(Beta)" suffix in the store). Only people who accept that belong in the closed track; anyone who needs the production app must be removed from it and reinstall. Staging and local builds show an orange environment banner, so a phone running the wrong backend is obvious
- Apple allows 3 active Apple Distribution certificates per team; match creates one on the first non-readonly run

### Sigook.App Forced Update (manual)

The pipeline never touches the forced-update gate. On every launch and every resume the app calls `GET api/mobileapp/version` and compares its installed `appVersionName` with `MobileAppConfiguration__MinimumVersion` (App Setting of the Api in each environment): below it, the whole UI is replaced by the update screen that links to the store; equal or above, the app opens normally. Nothing is stored on the phone, so once the user installs the store version the screen disappears on the next check. When the check fails (offline, Api down) the app is never blocked.

Raising the minimum is optional and only needed when older builds must stop working (a critical bug, an Api change that breaks them):

1. Release the version through a `release/YYYY.MM.DD` run as usual
2. Wait until it is approved and live in **both** the App Store and Google Play
3. Set `MobileAppConfiguration__MinimumVersion` in the production Api App Settings to that `appVersionName` (`YYYY.M.D`)

Never set a value higher than the version live in both stores: every user is locked out, installing from the store does not help, and the only way out is lowering the setting or shipping that version. Comparison uses `appVersionName` only, so builds released the same day count as the same version.

### Sigook.App iOS Bootstrap (manual)

`sigook-app-ios-bootstrap-pipeline.yml` runs `flutter build ios --release --no-codesign` on a hosted macOS agent with the pinned Flutter and publishes the artifact `ios-bootstrap` (`migration.patch` = `git diff --binary`, `untracked-files.txt`, `Podfile.lock`, `Gemfile.lock`, `toolchain.txt`). Use it whenever `flutterVersion` changes (nobody on the team has a Mac), so CI never mutates an unreviewed checkout and the lockfiles stay reproducible. Parameters: `macosImage`, `xcodeVersion`, `flutterVersion` (keep them equal to `sigook-app-pipeline.yml`).

Applying the artifact from the repo root (Git Bash):

```bash
git apply --exclude='Sigook.App/macos/*' ~/Downloads/ios-bootstrap/migration.patch
cp ~/Downloads/ios-bootstrap/Podfile.lock Sigook.App/ios/Podfile.lock
cp ~/Downloads/ios-bootstrap/Gemfile.lock Sigook.App/Gemfile.lock
git diff --stat
```

Review the diff under `Sigook.App/ios/` (the app has no macOS target, hence the exclude), then commit and push.

### Sigook.App Store Screenshots (manual)

`sigook-app-screenshots-pipeline.yml` captures the store screenshots in two jobs, iOS on a hosted macOS agent and Android on a hosted Linux agent (`androidImage`, needs `/dev/kvm`). The org has a single hosted parallel job, so they run one after the other and every minute counts against the 1800 free minutes per month. It publishes them as the artifacts `store-screenshots-ios` and `store-screenshots-android`, already in the folder layout fastlane reads. Uploading is done by the main pipeline from the committed files (`uploadStoreScreenshots`), so the images are reviewed in a PR like any other change.

Where the time goes on a cold hosted agent: the iOS simulator takes ~9 min to boot and the simulator build ~15 min (CocoaPods + Xcode from scratch), while the test itself runs in under 2 min. The iOS job keeps a single simulator booted at a time: two booted simulators, even idle, saturate the 3-core macOS agent and make everything else run about ten times slower (a 2 min Flutter install took 28 min, the iPhone capture never finished in an hour). The iPhone boots after Flutter and the packages are installed, the `.app` is built once, and the iPad boots only after the iPhone is shut down and reuses the `.app` with `SCREENSHOT_SKIP_BUILD=true`. The Android job installs the emulator and the AVD first, then starts the emulator, waits for the boot (10 min deadline, `emulator.log` is dumped and added to the artifact on failure) and drives it inside the same step, because the agent kills background processes when a step ends. Expect ~35 min for iOS and ~15 min for Android; the jobs time out at 90 (iOS) and 60 (Android) minutes.

What runs (`Sigook.App/scripts/store_screenshots.sh`, one call per device): the script builds the debug binary with `integration_test/store_screenshots_test.dart` as entry point against `.env.staging` plus `--dart-define=SCREENSHOT_MODE=true` (hides the environment banner), `SCREENSHOT_USER`, `SCREENSHOT_PASSWORD` and `GOOGLE_MAPS_API_KEY` (from the variable group; without it the job detail capture shows no map); installs it, resets the app data, grants the location permission and sets the device position to `SCREENSHOT_GEO` (`lat,lon`, pipeline parameter `screenshotLocation`); on Android sets the display to `1080x1920` (Play wants 9:16; the Flutter surface follows the window); then runs `flutter drive --use-application-binary`. The install-and-grant step has to happen before the drive: the punch card tab requests location, and the native permission dialog pauses the app, which stalls the test for good; without a position the punch card stays on "Checking your distance...", so the position should be the address of the first job of the screenshot account. The test signs in, waits for real data and takes `binding.takeScreenshot` of: welcome, jobs, job detail, punch card, filter sheet, menu, history, profile (8 = the Play maximum per device type). `test_driver/integration_test.dart` writes `<SCREENSHOT_PREFIX><name>.png` into `SCREENSHOT_DIR`. The captures are the Flutter surface only: the status bar strip is blank (no clock or battery), which is what `frameit`-style store images expect.

Devices (parameters): iPhone 6.9" simulator (`iPhone 17 Pro Max`, 1320x2868) and iPad 13" (`iPad Pro 13-inch (M4)`, 2064x2752, files prefixed `ipad_`) into `fastlane/screenshots/en-CA/` (`captureIos`); Android emulator (`captureAndroid`, system image parameter + host ABI) into `fastlane/metadata/android/en-CA/images/phoneScreenshots/` (1080x1920), then a second pass on the same emulator with the APK reused (`SCREENSHOT_SKIP_BUILD=true`), the display at `1600x2560` and density 320 (800 dp wide, so the app lays out as a tablet) into `tenInchScreenshots/`, copied as is to `sevenInchScreenshots/`. The simulator names must exist on the image; the step lists the available ones when they do not.

Applying the artifacts from the repo root:

```bash
rm -rf Sigook.App/fastlane/screenshots Sigook.App/fastlane/metadata/android/en-CA/images
cp -r ~/Downloads/store-screenshots-ios/fastlane/. Sigook.App/fastlane/
cp -r ~/Downloads/store-screenshots-android/fastlane/. Sigook.App/fastlane/
```

Review the PNGs (staging data is visible: pick an account with presentable jobs and profile), commit, then run the main pipeline with `uploadStoreScreenshots` on. The Android captures can also be produced locally on an emulator: `SCREENSHOT_USER=... SCREENSHOT_PASSWORD=... SCREENSHOT_GEO=lat,lon GOOGLE_MAPS_API_KEY=... bash scripts/store_screenshots.sh android emulator-5554 fastlane/metadata/android/en-CA/images/phoneScreenshots` from `Sigook.App/` (Git Bash); for the tablet slots add `SCREENSHOT_ANDROID_SIZE=1600x2560 SCREENSHOT_ANDROID_DENSITY=320` and write to `tenInchScreenshots` (copy it to `sevenInchScreenshots`). Locale folders are `en-CA` (the locale of both store listings); rename them if a listing changes locale (the iOS lane lists the real ones when they differ).

### Sigook.Functions (.NET 10 Azure Functions, isolated worker)

**Build naming:** `Sigook.Functions-YYYY.M.D.r`

**Trigger:** Manual only (production-only deployment). PRs to `main` touching `Covenant.Api/Sigook.Functions/**`, `Covenant.Api/Sigook.Functions.Tests/**` or `Covenant.Api/Covenant.Common/**` run the build stage.

**Single stage and job - Build and Deploy to Production:**
- .NET SDK 10.0.401
- Build `Covenant.Api/Sigook.Functions.Tests/Sigook.Functions.Tests.csproj` (pulls the Functions project and `Covenant.Common`) + unit tests
- Not on PRs (left out at compile time): `dotnet publish --no-build` of `Covenant.Api/Sigook.Functions/Sigook.Functions.csproj` with zip
- Deploy: `AzureFunctionApp@2` to `sigook-functions` (runtime stack `DOTNET-ISOLATED|10.0`, configured on the Function App, not in the repo)
- Production: `https://sigook-functions.azurewebsites.net`

### Sigook.Mcp (Node npm package, MCP server)

**Build naming:** `Sigook.Mcp-YYYY.M.D.r`

**Trigger:** pushes to `main` touching `Sigook.Mcp/**` and PRs to `main`; manual run from `release/*` for a stable version.

**Single stage and job - Build, Test and Publish:**
- Node 22
- `npm ci` + `npm test` in `Sigook.Mcp/` (compiles and runs the unit tests)
- Not on PRs (left out at compile time): `npmAuthenticate@0` → `npm publish` to `https://pkgs.dev.azure.com/sigook/sigook/_packaging/sigook-tools/npm/registry/`
- Version = `version` of `package.json`; `main` builds get the suffix `-dev.<BuildId>` and the dist-tag `dev` (prerelease), `release/*` runs publish the bare version with the dist-tag `latest` (stable). Bump `version` in `package.json` and `package-lock.json` before a stable release: a `release/*` run fails when that version is already in the feed. An already published prerelease version is skipped so re-runs stay green.
- Feed `sigook-tools` (project `sigook`, id `32651ba0-bb2e-4877-9fdf-d6ac5d0fc44a`): both build services are Contributor, `Project Collection Valid Users` are Reader, so anyone in the Azure DevOps org can install from it. No upstreams: `Sigook.Mcp/.npmrc` routes only the `@sigook` scope to the feed.

### Sigook.CognitiveServices (.NET 8 Web App)

**Build naming:** `CognitiveServices-YYYY.M.D.r`

**Trigger:** Manual only (production-only deployment).

**Single stage and job - Build and Deploy to Production:**
- .NET SDK 8.0.415
- Build solution (no tests)
- Not on PRs (left out at compile time): `dotnet publish --no-build` of `Sigook.CognitiveServices.UI`
- Deploy: `AzureWebApp@1` (Linux) to `sigook-cognitive-services`
- Production: `https://sigook-cognitive-services.azurewebsites.net`

### Staging Refresh (databases + files)

**Build naming:** `StagingRefresh-YYYY.M.D.r`

**Trigger:** Manual only (run from Azure DevOps). Two boolean parameters, both `true` by default: `refreshDatabases` and `refreshFiles`. The stages are independent (`dependsOn: []`), so either can run alone.

**Stage RefreshDatabases - Refresh Staging Databases** (refreshes **both** databases in one run):
- Fetches secrets from Key Vault `Sigook` via `AzureKeyVault@2` (`SigookPipelines` service connection): `production-api--ConnectionStrings--DefaultConnection` (`CovenantCore`), `production-api--ConnectionStrings--IdentityConnection` (`CovenantSecurity`) and `pipelines--DbRefresh--StagingPasswordHash`
- Runs `Sigook.Database/Scripts/database-refresh.sh` once per database. The script parses the Npgsql connection string (Server, Port, User Id, Password, Database), re-registers the extracted password with `##vso[task.setsecret]` so it stays masked in logs, and derives the target name as `<Database>Staging`
- Inside a `postgres:latest` container on the agent: `pg_dump` (tar) → `DROP DATABASE ... WITH (FORCE)` + `CREATE DATABASE` → `pg_restore --no-owner`
- `CovenantSecurity` only: post-restore `UPDATE "User"` sets all `PasswordHash` to the shared staging hash (from Key Vault) and `EmailConfirmed = TRUE`
- Final step restarts `sigook-api-staging` (resource group `Sigook`): the restore leaves staging with the production schema, and the Api applies pending EF migrations for both `CovenantContext` and `IdentityContext` on startup (`SigookBackgroundService`)

**Stage RefreshFiles - Refresh Staging Files:**
- `AzureCLI@2` (`SigookPipelines`) runs `azcopy sync` for each of the containers `files`, `invoices` and `paystubs`, from `https://sigookfiles.blob.core.windows.net/{container}` to `https://sigookfilesstaging.blob.core.windows.net/{container}`, with `--delete-destination=true` (staging ends up identical to production, anything that only existed in staging is removed) and `--s2s-preserve-access-tier=false` (blobs inherit the staging account's Cool tier instead of copying the Hot tier)
- The copy is server-to-server: the agent orchestrates but the bytes move between the two accounts. Only changed or missing blobs are transferred after the first run
- `azcopy` authenticates with the task's `az login` (`AZCOPY_AUTO_LOGIN_TYPE=AZCLI`); if the agent lacks the binary the step downloads it into `$(Agent.TempDirectory)`
- `invoices` and `paystubs` hold the cached PDFs keyed by the invoice/pay stub id; mirroring them keeps staging serving the same documents as production for the restored database instead of regenerating them from current data
- `cra-tables` is left alone on purpose: the staging Sigook.Functions blob trigger would re-import every CRA table dropped into it. The staging-only `scripts` container is not touched
- Object replication was rejected for this purpose: an active policy makes the destination container read-only (409 on every write), and the staging Api uploads files

**Requirements:**
- The `SigookPipelines` service principal has the `Key Vault Secrets User` role on the `Sigook` vault (RBAC model), `Storage Blob Data Reader` on `sigookfiles` and `Storage Blob Data Contributor` on `sigookfilesstaging`
- The agent (`sigook-build-vm`, Azure VM) reaches the Postgres server through the existing "Allow Azure services" firewall rule
- No connection data or credentials live in the repo — everything is resolved from Key Vault at runtime

## Reusable Templates

Located in `.azure-pipelines/templates/`:

### api-build-job.yml / web-build-job.yml
The build job of each app in Release. Parameters: `dockerTag` and `publishImage` (`false` = validation only, no image), plus `deployEnvironment` on the Web job (Vite mode).

### slot-prepare.yml / slot-swap.yml / slot-stop.yml
The three parts of a zero-downtime deploy. `slot-prepare.yml` takes `appName` and `image` (`api`, `web`); the other two take `appName`. All accept `resourceGroup` (`Sigook`) and `slot` (`warmup`). `slot-stop.yml` runs with `always()`.

### dotnet-setup.yml
Installs .NET SDK via `UseDotNet@2` task.

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `sdkVersion` | string | required | .NET SDK version (e.g., `10.0.401`) |
| `includePreviewVersions` | boolean | `false` | Include preview SDK versions |

### node-setup.yml
Installs Node.js via the official `UseNode@1` task (no NVM dependency) and verifies the installation. Used by the Sigook.Web and Covenant.Web pipelines.

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `nodeVersion` | string | `22.x` | Node.js version spec (e.g. `22.x`, `20.19.0`) |

### dotnet-build-test.yml
Builds solution, authenticates NuGet, and optionally runs tests.

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `buildProjects` | string | required | Glob pattern for projects/solutions |
| `buildConfiguration` | string | `Release` | Build config |
| `runUnitTests` | boolean | `true` | Run unit tests |
| `unitTestProjects` | string | `''` | Unit test project pattern |
| `runIntegrationTests` | boolean | `false` | Run integration tests |
| `integrationTestProjects` | string | `''` | Integration test project pattern |
| `coverageSettings` | string | `''` | Runsettings that enables code coverage; empty = no coverage steps |
| `coverageWorkingDirectory` | string | `''` | Folder with `dotnet-tools.json` (ReportGenerator) and `coverage-gate.cs` |
| `minLineCoverage` | number | `0` | Minimum merged line coverage (%) for the build to pass |

### cleanup.yml
Frees disk space on self-hosted agents after builds.

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `cleanDocker` | boolean | `false` | Remove dangling images, build cache, unused volumes |
| `cleanDotnet` | boolean | `false` | Remove `bin/`, `obj/`, NuGet temp cache |
| `cleanNodeModules` | boolean | `false` | Remove `node_modules/`, `dist/`, `wwwroot/` |
| `workingDirectory` | string | `$(System.DefaultWorkingDirectory)` | Root dir for cleanup |

Always cleans `$(Build.ArtifactStagingDirectory)` regardless of parameters.

### flutter-setup.yml
Installs an exact Flutter version with `FlutterInstall@0`, prepends `$(FlutterToolPath)` to `PATH` (the task alone does not touch `PATH`, so later `script:` steps would pick up the agent's own Flutter) and fails when `flutter --version` on `PATH` differs from the requested one. No `flutter doctor` (it cost ~2.5 min per hosted run and gated nothing).

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `flutterVersion` | string | required | Exact Flutter version (e.g. `3.47.4`) |
| `cacheSdk` | boolean | `false` | Restore `$(Agent.ToolsDirectory)/Flutter` through `Cache@2` (key: OS + arch + version) so `FlutterInstall@0` finds the SDK in its tool cache. Hosted agents only; self-hosted agents keep the tool cache on disk |

Used by every Flutter job of the Sigook.App pipelines.

### fastlane-setup.yml
Installs Fastlane via Bundler with gem caching (key: `Gemfile.lock`).

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `workingDirectory` | string | required | Directory containing `Gemfile` |
| `continueOnError` | boolean | `false` | Continue on installation error |

Used by the hosted macOS jobs of Sigook.App (`bundle exec fastlane`). The Linux Android jobs use the Fastlane pre-installed on the VM (`/home/azureuser/gems`).

### notify-deployment.yml
Sends a deployment notification email via Microsoft Graph API using Azure AD OAuth authentication. No SMTP credentials needed — authenticates with an Azure AD App Registration.

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `appType` | string | required | `api`, `agency-portal`, `platform`, `website`, or `mobile` |
| `recipients` | string | required | Semicolon-separated email recipients |
| `version` | string | `$(Build.BuildId)` | Version identifier for the email |
| `senderEmail` | string | `it@covenantgroupl.com` | Sender email (must match Azure AD user) |

**App type email bodies:**

| appType | Label | Description |
|---------|-------|-------------|
| `api` | Covenant API | Backend API services — covenant.sigook.ca |
| `agency-portal` | Sigook Web Portal | Agency web portal — covenant.sigook.ca |
| `platform` | Sigook Platform | Backend API services and agency web portal — covenant.sigook.ca |
| `website` | Covenant Group Website | Corporate website — covenantgroup.com |
| `mobile` | Sigook Mobile App | Mobile app — Google Play Store & App Store links |

**Required variables** (from `Sigook-Notifications` variable group): `GraphTenantId`, `GraphClientId`, `GraphClientSecret`.

**Azure AD prerequisites:**
- App Registration with `Mail.Send` (Application) permission and admin consent granted
- The sender email (`it@covenantgroupl.com`) must be a valid Azure AD user

---

## Common Pipeline Variables

All pipelines use these branch-detection variables:

```yaml
variables:
  isProduction: $[startsWith(variables['Build.SourceBranch'], 'refs/heads/release/')]
  isStaging: $[eq(variables['Build.SourceBranch'], 'refs/heads/main')]
  isPR: $[eq(variables['Build.Reason'], 'PullRequest')]
```

Compile-time targets use `${{ if startsWith(variables['Build.SourceBranch'], 'refs/heads/release/') }}` (production) with `${{ else }}` (staging).

---

## Deployment URLs Summary

| App | Staging | Production |
|-----|---------|------------|
| Covenant.Api | `sigook-api-staging.azurewebsites.net` | `sigook-api.azurewebsites.net` |
| Identity (OpenIddict, same App Service as the API) | `staging.accounts.sigook.ca` | `accounts.sigook.ca` |
| Sigook.Web | `sigook-web-staging.azurewebsites.net` | `sigook.azurewebsites.net` |
| Covenant.Web | `lively-island-020c8260f.7.azurestaticapps.net` | `www.covenantgroupl.com` (SWA) |
| Sigook.Functions | N/A | `sigook-functions.azurewebsites.net` |
| CognitiveServices | N/A | `sigook-cognitive-services.azurewebsites.net` |
| Sigook.App | Google Play closed testing (`Closed Testing - SIGOOK V2`) + TestFlight group `Staging` | Google Play `production` + App Store |

---

## Required Secrets & Service Connections

### Azure DevOps Service Connections
- **`SigookPipelines`** - Azure subscription for deployments
- **`acrServiceConnectionSigook`** - Azure Container Registry (`sigook.azurecr.io`)

### Pipeline Variables / Variable Groups
- **`SigookApp-Staging`** / **`SigookApp-Production`** - Flutter app env vars + Google Play key
- **`SigookApp-Android`** - Android keystore signing credentials
- **`SigookApp-iOS`** - App Store Connect API key + fastlane match settings (`MATCH_GIT_URL`, `MATCH_PASSWORD`)
- **`Sigook-Notifications`** - Microsoft Graph API credentials for deployment email notifications:
  - `GraphTenantId` - Azure AD tenant ID
  - `GraphClientId` - App Registration client ID
  - `GraphClientSecret` - App Registration client secret (secret)
  - `NotificationRecipients` - Semicolon-separated list of email recipients (use a Distribution List for company-wide notifications)

### Secure Files
- **`sigook.jks`** - Android keystore for Sigook.App signing

---

## Troubleshooting

### Pipeline not triggering
- Verify the change is in the correct path (e.g., `Covenant.Api/**`)
- Check that the file is not excluded (e.g., `*.md` files are excluded)
- Sigook.Functions and CognitiveServices are manual-only (no automatic triggers)
- Large pushes (more than 300 changed files, typically a big PR merge) can skip pipelines: Azure Pipelines evaluates `paths:` against the file list GitHub returns for the commit, GitHub caps it at 300 files sorted alphabetically and Azure Pipelines does not page further. Only the pipelines whose paths fall inside those first 300 entries fire; `Covenant.Api/**` usually does, `Sigook.Web/**` and `Sigook.App/**` usually do not. Check which runs have `reason: individualCI` for the merge commit and run the missing pipelines manually from `main`. Release only needs one of its two paths inside that list

### NuGet restore fails
- All packages come from nuget.org (`Covenant.Api/nuget.config`); there is no private feed, so no authentication step is needed
- Versions are pinned in `Covenant.Api/Directory.Packages.props` (central package management)

### Docker build fails
- Check disk space on self-hosted agent (cleanup template should help)
- Verify `Dockerfile` path and build context are correct

### Sigook.App build fails
- Verify Android SDK licenses are accepted
- Check NDK installation (version 28.2.13676358)
- Ensure keystore file (`sigook.jks`) is in secure files
- Verify variable groups have all required variables
- "expected Flutter X but PATH resolves Y": `FlutterInstall@0` succeeded but a different Flutter won on `PATH`; the template's prepend step must run before any `flutter` call
- "Xcode_X.app not found": Microsoft removed that Xcode from the hosted image; pick one from the listed versions and bump `xcodeVersion`
- match "no profile/certificate found" on a fresh signing repo: run the pipeline once with `matchReadonly = false`; a 403 from Apple while creating them means the API key role is too low (use Admin)
- App Store Connect rejects the upload with a duplicate build number: the same `iosBuildNumber` was already uploaded (a re-run of Build iOS reuses the Version stage outputs); run the pipeline again instead of re-running the stage
- Google Play rejects the AAB with `Version code N has already been used`: `versionCode` must exceed every code previously uploaded on any track, so a re-run (or a `main` + `release/*` run) inside the same 14.4-minute slot collides. Wait for the next slot and re-run; the earlier upload already reached its track
- Testers do not see a staging build: Play only offers a release to the testers of the track it was uploaded to, and each track has its own opt-in link; check the release landed on `Closed Testing - SIGOOK V2` and is "Available to testers" (the first release on a new closed track waits for Google review)
