# Azure Pipelines to GitHub Actions: .NET case study

This repository migrates the supplied [Azure Pipelines configuration](azure-pipelines/case-study-platform-engineer.yml) to [GitHub Actions](.github/workflows/ci.yml). It includes a small .NET calculator API and unit tests so the pipeline can be exercised without the original application.

> **Support note:** .NET 8 reached end of support on 10 November 2026. It is retained here to match the supplied pipeline, not as a recommendation for a new production service. For production, retarget and validate on a supported LTS version such as .NET 10. See the [.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy).

## What the workflow does

On the GitHub-hosted `windows-latest` runner, in the same order as the Azure pipeline:

1. Checks out the code and installs the .NET 8 SDK.
2. Installs the Visual C++ Redistributable x64.
3. Locates the solution file and runs a NuGet restore from `nuget.config`.
4. Builds the solution with MSBuild (x64, `Release`, `Any CPU`, `PlatformToolset=v143`).
5. Runs a second MSBuild with `OutputPath` set to an artifact staging directory.
6. Discovers `*Tests.dll` in the staging directory and runs them with VSTest, collecting code coverage and TRX results.
7. Uploads the test results as `test-results-and-coverage` (even when tests fail) and the staging directory as `CalculatorApi`.
8. Writes a build summary to the job summary page.

The workflow runs on pull requests targeting `main`, skipping the job for drafts. It does not run on pushes or by manual dispatch. It runs when a draft is marked ready for review.

Open the **Actions** tab, select a run, and download the artifacts at the bottom of its summary. Artifacts expire after seven days. The application artifact is framework-dependent: running it requires the .NET 8 ASP.NET Core runtime. Coverage is collected, not enforced against a threshold, and the XML and TRX files are artifacts rather than a hosted test dashboard.

## Migration: Azure Pipelines to GitHub Actions

Every Azure step has a counterpart in the same order. Where a GitHub Marketplace Action or Bash does the job better than the original task, it is used and called out as an optimisation.

| Azure Pipelines | GitHub Actions | Notes |
| --- | --- | --- |
| `trigger: none`, `pr` to `main`, `drafts: false` | `pull_request` to `main`, job skipped for drafts | No push or manual trigger. |
| `pool: windows-latest` | `runs-on: windows-latest` | Same runner label. |
| Variables `solution`, `buildPlatform`, `buildConfiguration` | `env` plus a Bash step that finds the single `*.sln` | MSBuild does not expand `**/*.sln`, so Bash resolves it and fails if there is not exactly one. |
| PowerShell: install .NET 8 with `dotnet-install.ps1` | `actions/setup-dotnet` | **Optimisation.** No custom download script, and NuGet packages are cached by `packages.lock.json`. |
| PowerShell: install VC++ Redistributable x64 | PowerShell step with the same installer | Exit codes 1638 (already installed) and 3010 (reboot pending) are treated as success. The original gives no reason for this step. It is kept for parity, but it is most likely redundant for this pure managed C# sample, because hosted runners usually have the runtime already. |
| `NuGetToolInstaller@1`, `NuGetCommand@2` restore with `nuget.config` | `dotnet restore --locked-mode --configfile nuget.config` | The .NET SDK bundles NuGet, so no separate tool installer. Locked mode is stricter than the original. |
| `VSBuild@1` build: `PlatformToolset=v143`, `Any CPU`, `Release`, x64 MSBuild | `microsoft/setup-msbuild` (`msbuild-architecture: x64`), then `msbuild` with the same properties | **Optimisation.** The action finds MSBuild, so no `vswhere` scripting. |
| `VSBuild@1` publish: `OutputPath=$(Build.ArtifactStagingDirectory)` | `msbuild` with `OutputPath` set to `$RUNNER_TEMP/artifacts` | Same approach as the original. The original passed `PlatformToolset=v1`, which looks like a typo for `v143`, so `v143` is used. |
| `VSTest@3`: `**\*Tests.dll`, excluding `*TestAdapter.dll` and `obj`, searched in the staging directory; coverage on; not parallel | Bash `find` with the same patterns, then `dotnet vstest` with the coverlet collector and the TRX logger | Same VSTest engine, same input folder, not parallel by default. Coverage is Cobertura XML from `coverlet.collector` (already in the test project) rather than Visual Studio's `.coverage` format. |
| `PublishBuildArtifacts@1`, artifact `CalculatorApi` | `actions/upload-artifact`, artifact `CalculatorApi` | Test results are uploaded as a separate artifact because GitHub has no equivalent of Azure's Tests tab. |

### Optimisations (extra credit)

**GitHub Marketplace Actions**

| Action | Replaces or adds |
| --- | --- |
| `actions/checkout` | Source checkout without persisting credentials. |
| `actions/setup-dotnet` | The `dotnet-install.ps1` script, plus NuGet package caching. |
| `microsoft/setup-msbuild` | Manual discovery of MSBuild and Visual Studio. |
| `actions/upload-artifact` | `PublishBuildArtifacts@1`, with 7-day retention. |

**Bash**

- Resolves the solution file and fails clearly if there is not exactly one.
- Prepares the staging directory and exports `ARTIFACT_STAGING_DIR` to later steps.
- Discovers test assemblies with the same include and exclude patterns as the Azure task, and fails if none are found.
- Locates the `coverlet.collector` folder in the NuGet cache and passes it to VSTest. `dotnet test` does this automatically, but `dotnet vstest` does not, and without it no coverage is collected.
- Writes the build summary to `$GITHUB_STEP_SUMMARY`.

**Shell choice:** native Windows tools (`msbuild`, the VC++ installer) run in PowerShell, which passes arguments like `/p:Configuration=Release` unchanged. Git Bash on Windows can rewrite arguments that start with `/` as paths. Bash is used for file and text handling such as `find` and the job summary.

**Platform hygiene:** concurrency cancels superseded runs, the token has read-only permissions, actions are pinned to full commit SHAs, and the job has a 20-minute timeout.

### Known differences from the original

- `dotnet vstest` runs the VSTest engine without installing Visual Studio's `vstest.console.exe` or its `.coverage` collector, so coverage output is Cobertura XML. Use the `darenm/Setup-VSTest` community action and `vstest.console.exe /EnableCodeCoverage` if Visual Studio's format is required.
- `dotnet restore` replaces `nuget.exe`. For SDK-style projects it is the same NuGet restore, and the .NET SDK already bundles NuGet.
- GitHub shows no hosted test results page. Download the `test-results-and-coverage` artifact for the TRX and XML files.
- The staging directory holds MSBuild output for the whole solution, as in the original. It includes the test assembly and its dependencies as well as the API. Publish only the API project for a production artifact.
- Locked-mode restore and SHA-pinned actions are additions, not part of the original pipeline.

## Pull request security and quality validation

[PR validation](.github/workflows/pr-validation.yml) runs for PRs targeting `main`, including drafts, alongside the existing .NET CI workflow. It runs independent jobs so a failure in one check does not hide the others:

| Check | Coverage and failure policy |
| --- | --- |
| CodeQL (C#) | Builds the solution and runs CodeQL's `security-extended` queries. Results are uploaded to GitHub code scanning. The analysis job reports scanner/build failures; GitHub's separate code-scanning results check reports new alerts and determines its own conclusion based on severity. |
| Dependency review | Reviews dependency changes in the PR and fails on known vulnerabilities of any severity in runtime, development, or unknown scopes. It requires the GitHub dependency graph. This is not a license-policy gate: no allowlist or denylist is configured. |
| NuGet vulnerability audit | Forces a locked restore and audits direct and transitive packages, including existing dependencies, against NuGet advisories. Vulnerabilities at any severity and errors retrieving advisory data fail the job. The .NET 8 SDK audits the configured NuGet package source; it does not support the newer separate `auditSources` configuration. |
| Secret scan | Runs a SHA-256-verified Gitleaks binary over PR commit history and the checked-out files, failing if it detects a potential secret. Output is redacted; no findings artifact or PR comment is published. A secret added and subsequently removed can still be present in Git history: rotate any real leaked credential. |
| Workflow lint (actionlint) | Runs a SHA-256-verified `actionlint` binary over `.github/workflows`. It catches YAML errors, invalid expression contexts and ShellCheck problems in `run` scripts before they fail on the runner. |
| Code format (dotnet format) | Runs a locked restore, then `dotnet format --verify-no-changes`. It fails if the C# code is not formatted as `dotnet format` would produce. Fix it locally with `dotnet format Calculator.sln`. |

CodeQL also runs on pushes to `main` to establish and refresh a baseline for PR comparisons. The other checks run only on PRs, and manual dispatch is disabled. A C# baseline may be unavailable for the first PR; inspect the full CodeQL results rather than relying solely on new-alert comparisons. The baseline becomes available after a successful scan on `main`.

### Repository setup and merge protection

1. Enable GitHub Actions and the dependency graph in repository settings. CodeQL and dependency review are available for this public repository; private repositories may require GitHub security licensing. If CodeQL default setup is already enabled, switch to **advanced** setup so this workflow can upload its analysis.
2. Open a PR to `main` and review its **Checks** and **Security** results. After the checks appear, configure a branch protection rule or ruleset for `main` to require `build-test-publish`, `CodeQL (C#)`, `Dependency review`, `NuGet vulnerability audit`, `Secret scan`, `Workflow lint (actionlint)`, and `Code format (dotnet format)`. Configure the code-scanning results check or code-scanning protection rule separately to block the alert severities appropriate for the project; a successful CodeQL analysis job alone does not mean there are no alerts.
3. Protect workflow files and security configuration through required reviews and restricted bypass permissions. Enable GitHub secret scanning and push protection where available as additional safeguards.

These are automated checks, not a guarantee of security: they depend on scanner rules, advisory databases, GitHub configuration, and review. They do not replace threat modeling, dependency/license review, runtime testing, or keeping the unsupported .NET 8 runtime updated to a supported version. Updates to pinned actions and the Gitleaks version and checksum should be reviewed regularly.

## Run locally

Install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), then from the repository root:

```powershell
dotnet restore Calculator.sln --locked-mode --configfile nuget.config
dotnet build Calculator.sln --configuration Release --no-restore
dotnet test Calculator.sln --configuration Release --no-build --no-restore --collect "XPlat Code Coverage"
dotnet run --project src\CalculatorApi\CalculatorApi.csproj --configuration Release --no-build --urls http://localhost:5000
```

In another terminal:

```powershell
Invoke-RestMethod 'http://localhost:5000/health'
Invoke-RestMethod 'http://localhost:5000/calculate/add?left=10&right=4'
```

The calculator supports `add`, `subtract`, `multiply`, and `divide` with decimal operands. Unsupported operations, division by zero, and arithmetic overflow return HTTP 400. Stop the application with Ctrl+C.

After intentionally changing package dependencies, regenerate and commit lock files using `dotnet restore Calculator.sln --use-lock-file --force-evaluate --configfile nuget.config`, then run the locked restore and tests again.

## Test the application artifact

Download `CalculatorApi` from the workflow run summary and extract it. It needs the [.NET 8 ASP.NET Core Runtime](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
cd .\CalculatorApi
dotnet CalculatorApi.dll --urls http://localhost:5050
```

In another terminal:

```powershell
Invoke-RestMethod 'http://localhost:5050/health'
Invoke-RestMethod 'http://localhost:5050/calculate/add?left=10&right=4'
```

Use a different port if 5050 is taken.

## Repository layout

```text
.github/workflows/ci.yml             Migrated Azure pipeline (build, test, publish)
azure-pipelines/                     Original Azure Pipelines definition, kept for reference (not executed here)
.github/workflows/pr-validation.yml  Security and quality checks on pull requests
src/CalculatorApi/                   ASP.NET Core 8 minimal API
tests/CalculatorApi.Tests/           xUnit tests
Calculator.sln, nuget.config         Solution and NuGet configuration
```
