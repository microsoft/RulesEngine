# RulesEngine documentation

RulesEngine is a highly extensible .NET library for building rule-based systems from C# expressions. You keep business rules, policies and validations **outside your code** (in JSON, a database or any store you choose), and change them without redeploying.

![RulesEngine in context: rules and inputs go in, rule results come out](images/diagrams/architecture-context.svg)

## Features

- JSON-based rule definitions that map onto plain classes.
- Several inputs per call, including typed objects, anonymous types, `ExpandoObject` and dictionaries.
- C# expressions with LINQ, extensible with your own types.
- Global and local parameters for readable rules, and nested `And`/`Or` rules.
- Actions after evaluation, including chaining rules, and custom actions.
- A standalone expression evaluator.
- Targets .NET 6, 8, 9, 10 and .NET Standard 2.0 and 2.1.

## Install

```shell
dotnet add package RulesEngine
```

## Find what you need

| I want to... | Go to |
| --- | --- |
| Learn the library by building something | [Your first workflow](getting-started/first-workflow.md), then [Nested rules and scoped parameters](getting-started/nested-rules-and-scoped-params.md) |
| Solve a specific problem | [Load rules](how-to/load-rules.md) · [Custom types and actions](how-to/custom-types-and-actions.md) · [Performance](how-to/performance.md) · [Troubleshooting](how-to/troubleshooting.md) · [Verify the package](how-to/verify-the-package.md) · [Upgrade](how-to/upgrade.md) |
| Look up exact details | [Workflow JSON](reference/workflow-schema.md) · [ReSettings](reference/resettings.md) · [Expression language](reference/expression-language.md) · [Error handling](reference/error-handling.md) · [API overview](reference/api-overview.md) |
| Understand how it works | [Architecture](explanation/architecture.md) · [Evaluation pipeline](explanation/evaluation-pipeline.md) · [Caching](explanation/caching-and-invalidation.md) · [Input typing](explanation/how-inputs-are-typed.md) · [Type security](explanation/type-security-model.md) · [Actions](explanation/actions.md) |
| See why it was designed this way | [Architecture decision records](decisions/README.md) |
| Improve these docs | [Contributing to the documentation](contributing/documentation.md) |
| Find a section of the old documentation | [Moved content](legacy-anchors.md) |

## Quick look

```json
[
  {
    "WorkflowName": "Discount",
    "Rules": [
      {
        "RuleName": "GiveDiscount10",
        "SuccessEvent": "10",
        "Expression": "input1.country == \"india\" AND input1.loyaltyFactor <= 2 AND input1.totalPurchasesToDate >= 5000"
      }
    ]
  }
]
```

```csharp
var engine = new RulesEngine.RulesEngine(workflows);
List<RuleResultTree> results = await engine.ExecuteAllRulesAsync("Discount", customer);
results.OnSuccess(eventName => Console.WriteLine($"Discount: {eventName}%"));
```

## Project

- Source, issues and discussions: <https://github.com/microsoft/RulesEngine>
- NuGet package: <https://www.nuget.org/packages/RulesEngine/>
- [Change log](https://github.com/microsoft/RulesEngine/blob/main/CHANGELOG.md)
- Maintained by [Purunjay Bhal](https://github.com/bhalpurunjay) and [Yogesh Prajapati](https://github.com/YogeshPraj). See [MAINTAINERS.md](https://github.com/microsoft/RulesEngine/blob/main/MAINTAINERS.md) and [CONTRIBUTING.md](https://github.com/microsoft/RulesEngine/blob/main/CONTRIBUTING.md).
- Licensed under the [MIT License](https://github.com/microsoft/RulesEngine/blob/main/LICENSE).
