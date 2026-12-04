# RulesEngine

A fast and reliable .NET rules engine with extensive dynamic expression support. It lets you keep business rules, policies and validations **outside your code**, in JSON or any store you choose, and change them without redeploying your application.

- Rules are plain JSON (or `Workflow` objects) with C# expressions such as `input1.country == "india" AND input1.loyaltyFactor <= 2`.
- Inputs can be typed objects, anonymous types, `ExpandoObject` or dictionaries, and you can pass several inputs per call.
- Rules compile once and are cached, so evaluation is fast.
- Nested `And`/`Or` rules, scoped parameters (`GlobalParams` and `LocalParams`), post-evaluation actions and a standalone expression evaluator.
- Targets `net6.0`, `net8.0`, `net9.0`, `net10.0`, `netstandard2.0` and `netstandard2.1`.

## Install

```shell
dotnet add package RulesEngine
```

## Quick start

Describe your rules as a workflow (stored wherever you like):

```json
[
  {
    "WorkflowName": "Discount",
    "Rules": [
      {
        "RuleName": "GiveDiscount10",
        "SuccessEvent": "10",
        "ErrorMessage": "Not eligible for a 10% discount.",
        "Expression": "input1.country == \"india\" AND input1.loyaltyFactor <= 2 AND input1.totalPurchasesToDate >= 5000"
      },
      {
        "RuleName": "GiveDiscount20",
        "SuccessEvent": "20",
        "ErrorMessage": "Not eligible for a 20% discount.",
        "Expression": "input1.country == \"india\" AND input1.loyaltyFactor >= 3 AND input1.totalPurchasesToDate >= 10000"
      }
    ]
  }
]
```

Load it, evaluate an input and react to the result:

```csharp
using System.Text.Json;
using RulesEngine.Extensions;
using RulesEngine.Models;

var workflows = JsonSerializer.Deserialize<Workflow[]>(File.ReadAllText("discount.json"));
var engine = new RulesEngine.RulesEngine(workflows);

var customer = new { country = "india", loyaltyFactor = 2, totalPurchasesToDate = 6000 };

List<RuleResultTree> results = await engine.ExecuteAllRulesAsync("Discount", customer);

results.OnSuccess(eventName => Console.WriteLine($"Discount: {eventName}%"));
results.OnFail(() => Console.WriteLine("No discount."));

foreach (var result in results)
{
    Console.WriteLine($"{result.Rule.RuleName}: {result.IsSuccess} {result.ExceptionMessage}");
}
```

Every rule of the workflow is evaluated and one `RuleResultTree` is returned per rule, with `IsSuccess`, the inputs that were used, the formatted `ErrorMessage` of failed rules and the results of nested rules.

## How it works

Your application loads the rules from your store, passes them to the engine together with the input(s), and acts on the results.

![RulesEngine in context](https://raw.githubusercontent.com/microsoft/RulesEngine/main/docs/images/diagrams/architecture-context.svg)

Each call sorts and names the inputs, compiles the rules the first time a workflow is used with a given input shape, evaluates global parameters once, runs every enabled rule and finally runs any actions.

![Evaluation sequence](https://raw.githubusercontent.com/microsoft/RulesEngine/main/docs/images/diagrams/execute-sequence.svg)

## Feature highlights

| Feature | What it gives you |
| --- | --- |
| Custom input names | `new RuleParameter("customer", value)` so expressions read `customer.country`. |
| Custom types | `ReSettings.CustomTypes` makes your static helpers and types callable from expressions. |
| Scoped parameters | Name sub-expressions once (`GlobalParams` per workflow, `LocalParams` per rule) and reuse them. |
| Nested rules | `Operator` of `And`, `AndAlso`, `Or` or `OrElse` with child `Rules`; `NestedRuleExecutionMode.Performance` short-circuits. |
| Actions | `OutputExpression`, `EvaluateRule` (chain rules) and your own `ActionBase` implementations. |
| Error policy | Errors become `ExceptionMessage` values by default, or exceptions with `EnableExceptionAsErrorMessage = false`. |
| Standalone evaluator | `RuleExpressionParser.Evaluate<T>` to evaluate an expression without workflows. |

Rules can only call methods on **registered types**. Register what your rules need through `ReSettings.CustomTypes`; input types are registered automatically.

## Documentation

- Documentation site: <https://microsoft.github.io/RulesEngine/>
- Source, issues and discussions: <https://github.com/microsoft/RulesEngine>
- Workflow JSON schema: <https://github.com/microsoft/RulesEngine/blob/main/schema/workflow-schema.json>
- Release notes: <https://github.com/microsoft/RulesEngine/blob/main/CHANGELOG.md>
- Demo application: <https://github.com/microsoft/RulesEngine/tree/main/demo>

## Feedback and contributing

Report bugs and ideas at <https://github.com/microsoft/RulesEngine/issues> and ask questions in <https://github.com/microsoft/RulesEngine/discussions>. Contributions are welcome; see <https://github.com/microsoft/RulesEngine/blob/main/CONTRIBUTING.md>.

RulesEngine is maintained by [Purunjay Bhal](https://github.com/bhalpurunjay) and [Yogesh Prajapati](https://github.com/YogeshPraj) and is licensed under the [MIT License](https://github.com/microsoft/RulesEngine/blob/main/LICENSE).
