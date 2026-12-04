# Support

## How to file issues and get help

| You want to... | Go to |
| --- | --- |
| Report a bug or request a feature | [GitHub Issues](https://github.com/microsoft/RulesEngine/issues). Search existing issues first to avoid duplicates, then use the matching form. |
| Ask a usage question or share an idea | [GitHub Discussions](https://github.com/microsoft/RulesEngine/discussions) |
| Read the documentation | <https://microsoft.github.io/RulesEngine/> and the [README](README.md) |
| Report a security vulnerability | Follow [SECURITY.md](SECURITY.md). **Do not** open a public issue. |
| Contribute a fix | See [CONTRIBUTING.md](CONTRIBUTING.md) |

## What to include in a bug report

A report that can be reproduced is fixed much faster. Please include:

- the RulesEngine package version and the target framework / runtime you use,
- the workflow JSON (or the `Workflow` / `Rule` objects you build in code),
- the inputs you pass to `ExecuteAllRulesAsync` (a small, self-contained sample),
- the `ReSettings` you configured, if any,
- what you expected and what you got, including the `ExceptionMessage` of the failing `RuleResultTree` or the exception and stack trace.

## Microsoft Support Policy

Support for RulesEngine is limited to the resources listed above.
