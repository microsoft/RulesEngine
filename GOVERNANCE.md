# Governance

This document describes how RulesEngine is run today. It is intentionally lightweight and can be changed with a pull request that all maintainers approve.

## Roles

### Contributors

Anyone who opens an issue, starts a discussion, improves the documentation, reviews a pull request or submits a change. Contributors follow [CONTRIBUTING.md](CONTRIBUTING.md) and the [Code of Conduct](CODE_OF_CONDUCT.md).

### Maintainers

Maintainers have write access to the repository. They triage issues and discussions, review and merge pull requests, publish releases and look after the long-term health of the project. The current maintainers are listed in [MAINTAINERS.md](MAINTAINERS.md). Maintainers who have write access are also code owners in [`.github/CODEOWNERS`](.github/CODEOWNERS), which routes review requests.

## Decision making

- **Everyday changes** (bug fixes, tests, documentation, internal refactoring) are merged when CI is green and a maintainer has approved the pull request. Whenever possible the reviewer is a maintainer other than the author.
- **Significant changes** are discussed in an issue or discussion before they are implemented, and need approval from all maintainers. These are changes to the public API, the workflow JSON schema, default `ReSettings` values, documented behavior, supported target frameworks, or the release process.
- **Disagreement** is resolved by discussion on the issue or pull request. If the maintainers cannot agree, the change is not merged and the existing behavior stands.

## Releases

Maintainers publish packages to NuGet by manually running the `publish-nuget` workflow from the `main` branch. Starting a workflow manually requires write access to the repository, and the workflow uses the signing and publishing secrets stored as repository secrets. It declares a `release` environment, but no protection rules (such as required reviewers) are configured on it today. User-visible changes are recorded in [CHANGELOG.md](CHANGELOG.md).

For what is signed in a release and how to check it, see [Verify the package and its signatures](https://microsoft.github.io/RulesEngine/how-to/verify-the-package.html).

Each run also creates a GitHub release `v<version>` (version from `RulesEngine.csproj`) that holds the package, the symbols package, a [CycloneDX](https://cyclonedx.org) software bill of materials (`*.cdx.json`) and a [Sigstore](https://www.sigstore.dev) signature bundle (`*.sigstore.json`) for the package and the SBOM. Running the workflow with **dry_run** checked builds, creates the SBOM and signs, then stops: it does not push to nuget.org or create a release. To verify a downloaded package with [cosign](https://docs.sigstore.dev/cosign/):

```bash
cosign verify-blob RulesEngine.<version>.nupkg \
  --bundle RulesEngine.<version>.nupkg.sigstore.json \
  --certificate-identity "https://github.com/microsoft/RulesEngine/.github/workflows/publish-nuget.yml@refs/heads/main" \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

The signature covers the package file attached to the release; nuget.org adds its own repository signature to the copy it serves.

## Becoming a maintainer

Contributors who make consistently high-quality changes and reviews, and show good judgment about the project's direction, can be nominated by a current maintainer. A nomination is accepted when all current maintainers agree. The new maintainer is then added to [MAINTAINERS.md](MAINTAINERS.md) and [`.github/CODEOWNERS`](.github/CODEOWNERS) and is granted repository write access, subject to the policies of the `microsoft` GitHub organization.

## Stepping down

A maintainer can step down at any time by opening a pull request that removes them from [MAINTAINERS.md](MAINTAINERS.md) and [`.github/CODEOWNERS`](.github/CODEOWNERS).

## Code of conduct and security

All participation is covered by the [Code of Conduct](CODE_OF_CONDUCT.md). Security vulnerabilities are handled as described in [SECURITY.md](SECURITY.md).

## Changing this document

Propose changes with a pull request. The change takes effect when all maintainers have approved it.
