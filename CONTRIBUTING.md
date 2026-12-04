# Contributing to RulesEngine

Thank you for your interest in improving RulesEngine! This project welcomes contributions of every size: bug reports, feature ideas, documentation fixes, tests, code and reviews.

## Before you start

- Read the [Code of Conduct](CODE_OF_CONDUCT.md). By participating you agree to follow it.
- Most contributions require you to agree to a Contributor License Agreement (CLA) declaring that you have the right to, and actually do, grant us the rights to use your contribution. For details, visit <https://cla.opensource.microsoft.com>. A CLA bot comments on your pull request if you still need to sign.
- Search [existing issues](https://github.com/microsoft/RulesEngine/issues) and [discussions](https://github.com/microsoft/RulesEngine/discussions) before opening a new one.
- Report security vulnerabilities **privately**, as described in [SECURITY.md](SECURITY.md). Do not open a public issue.
- Open an issue or discussion before starting a large change, a new feature, or anything that affects the public API, the workflow JSON schema or default `ReSettings` values, so the approach can be agreed first (see [GOVERNANCE.md](GOVERNANCE.md)).

## Ways to contribute

| I want to... | Do this |
| --- | --- |
| Report a bug | Open an issue with the *Bug report* form and include a minimal workflow, input and the observed `ExceptionMessage`. |
| Propose a feature | Open an issue with the *Feature request* form (or start a discussion). |
| Fix or improve documentation | Open an issue with the *Documentation improvement* form, or send a pull request directly. |
| Ask a question | Use [GitHub Discussions](https://github.com/microsoft/RulesEngine/discussions); see [SUPPORT.md](SUPPORT.md). |

## Development setup

### Prerequisites

- A .NET SDK that satisfies [`global.json`](global.json). It pins SDK `10.0.403` with `rollForward: latestFeature`, so a **.NET 10 SDK** is required to build the solution.
- The library multi-targets `net6.0`, `net8.0`, `net9.0`, `net10.0`, `netstandard2.0` and `netstandard2.1`, and the unit tests target `net6.0`, `net8.0`, `net9.0` and `net10.0`. CI installs the 6.0, 8.0, 9.0 and 10.0 SDKs; locally you only need the runtimes of the frameworks you run.
- PowerShell, only to run the coverage scripts in [`scripts/`](scripts).

### Build and test

These are the same steps CI runs (see [`.github/workflows/dotnetcore-build.yml`](.github/workflows/dotnetcore-build.yml)):

```powershell
dotnet restore RulesEngine.sln
dotnet build RulesEngine.sln --configuration Release --no-restore
dotnet test RulesEngine.sln --collect:"XPlat Code Coverage" --no-build --configuration Release --verbosity m
```

To run the tests for a single target framework:

```powershell
dotnet test test/RulesEngine.UnitTest/RulesEngine.UnitTest.csproj --framework net8.0
```

### Dependencies and lock files

Every project has a committed `packages.lock.json`, and CI restores in locked mode (`dotnet restore --locked-mode`), so a build only ever uses the exact packages, with the exact content hashes, that were reviewed. If you add, remove or update a package, run `dotnet restore RulesEngine.sln` locally and commit the changed `packages.lock.json` files with your change. If CI fails with `NU1004` (the lock file is out of date), run `dotnet restore RulesEngine.sln --force-evaluate` and commit the result. This also applies to Dependabot pull requests that only changed a project file. The lock files are also scanned for known vulnerabilities (OpenSSF Scorecard uses [OSV](https://osv.dev)); an advisory that has no fix and does not affect the shipped package is recorded with a reason in an `osv-scanner.toml` next to the lock file (see `demo/DemoApp`).

### Coverage

CI fails when line coverage drops below **94%**. To check it locally after running the tests with the coverage collector:

```powershell
./scripts/generate-coverage-report.ps1
./scripts/check-coverage.ps1 -reportPath coveragereport/Cobertura.xml -threshold 94
```

### Demo and benchmarks

```powershell
dotnet run --project demo/DemoApp/DemoApp.csproj
dotnet run --project benchmark/RulesEngineBenchmark/RulesEngineBenchmark.csproj --configuration Release
```

## Code conventions

- Follow [`.editorconfig`](.editorconfig): spaces for indentation, Allman braces, braces always, `var` where the type is apparent, and block bodies for constructors and methods.
- Every source file starts with the header:

  ```csharp
  // Copyright (c) Microsoft Corporation.
  // Licensed under the MIT License.
  ```

- **Preserve each file's existing UTF-8 BOM and line endings.** Most `.cs` files in `src/` start with a BOM; an editor that silently strips it produces a noisy whole-file diff. Files are stored with LF line endings; on Windows let Git's `core.autocrlf` handle checkouts instead of converting files yourself.
- **Public API parity:** every public instance method declared on `RulesEngine` must also be declared on `IRulesEngine`; a unit test compares the two. Add new public engine APIs to the interface (or keep them `internal`).
- Keep changes focused. Do not mix refactoring, formatting and behavior changes in one pull request.

## Tests

- Tests use xUnit, Moq and AutoFixture and live in [`test/RulesEngine.UnitTest`](test/RulesEngine.UnitTest).
- Mark test classes with `[ExcludeFromCodeCoverage]` (and `[Trait("Category", "Unit")]` where the surrounding tests do).
- Regression tests for a reported problem are named `Issue<number>Test.cs`.
- JSON fixtures go in `test/RulesEngine.UnitTest/TestData` and must be listed in the test project so they are copied to the output directory.
- New or changed behavior needs a test that fails without the change.
- [`PropertyBasedTests.cs`](test/RulesEngine.UnitTest/PropertyBasedTests.cs) uses [FsCheck](https://fscheck.github.io/FsCheck/) to fuzz the engine with random rules, workflows and inputs. If it fails, the output names the failing input and a seed; replay it with `[Property(Replay = "<seed>")]` on the failing test, fix the engine (or, if the input is genuinely invalid, the property), and add a regular regression test.

## Documentation

- Update the documentation (`docs/` and `README.md`) in the same pull request as any behavior change.
- Add an entry under **[Unreleased]** in [`CHANGELOG.md`](CHANGELOG.md) for every user-visible change.

## Submitting a pull request

1. Fork the repository and create a branch from `main`.
2. Make your change, with tests and documentation.
3. Run the build and tests locally (see above).
4. Open a pull request against `main` and complete the pull request template.
5. Make sure CI is green. [Code owners](.github/CODEOWNERS) are requested for review automatically; address review comments with follow-up commits.

Write clear, imperative commit and pull request titles that reference the issue they address, for example `Fix RulesCache.Remove prefix collision (#758)`.

## Releases

Maintainers publish releases; contributors do not need to bump versions. See [GOVERNANCE.md](GOVERNANCE.md) for how releases are made, signed and verified.
