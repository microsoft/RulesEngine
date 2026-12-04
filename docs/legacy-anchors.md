# Moved content

Earlier versions of the documentation were one long page (`docs/index.md`) plus a set of wiki-format pages. The content was reorganized by purpose (see [Contributing to the documentation](contributing/documentation.md)). Use this table to find where a section went.

## Sections of the old `index.md`

| Old section | Now |
| --- | --- |
| Installation | [README](https://github.com/microsoft/RulesEngine#installation) |
| Basic usage: create a workflow file, initialise the engine, execute the rules | [Your first workflow](getting-started/first-workflow.md) |
| Using custom names for inputs | [How inputs are typed: naming inputs](explanation/how-inputs-are-typed.md#naming-inputs) |
| C# expression support | [Expression language](reference/expression-language.md) |
| Extending expressions via custom classes or types | [Custom types and actions](how-to/custom-types-and-actions.md) and the [type security model](explanation/type-security-model.md) |
| ScopedParams: GlobalParams, LocalParams, referencing ScopedParams in other ScopedParams | [Nested rules and scoped parameters](getting-started/nested-rules-and-scoped-params.md) and [Evaluation pipeline](explanation/evaluation-pipeline.md#global-and-local-parameters) |
| Post rule execution actions: OutputExpression, EvaluateRule | [Actions](explanation/actions.md) |
| Custom actions | [Custom types and actions](how-to/custom-types-and-actions.md#write-a-custom-action) |
| Standalone expression evaluator | [Custom types and actions: evaluate an expression without workflows](how-to/custom-types-and-actions.md#evaluate-an-expression-without-workflows) |
| Settings and NestedRuleExecutionMode | [ReSettings reference](reference/resettings.md) |

## Pages of the old wiki-format documentation

| Old page and section | Now |
| --- | --- |
| Home (welcome, about, contributing) | [Documentation home](index.md) and [CONTRIBUTING.md](https://github.com/microsoft/RulesEngine/blob/main/CONTRIBUTING.md) |
| Introduction: what is the Rules Engine, how it works | [Architecture](explanation/architecture.md) and the [evaluation pipeline](explanation/evaluation-pipeline.md) |
| Getting Started: Rules and the rules schema | [Workflow JSON reference](reference/workflow-schema.md) |
| Getting Started: Logger | Removed in version 4.0. See the [upgrade guide](how-to/upgrade.md#from-3x-to-40). |
| Getting Started: ReSettings | [ReSettings reference](reference/resettings.md) and [Custom types and actions](how-to/custom-types-and-actions.md) |
| Getting Started: RuleParameter | [How inputs are typed](explanation/how-inputs-are-typed.md) and [API overview](reference/api-overview.md#inputs-ruleparameter) |
| Getting Started: LocalParams | [Nested rules and scoped parameters](getting-started/nested-rules-and-scoped-params.md) |
| Getting Started: RuleResultTree | [API overview: results](reference/api-overview.md#results-ruleresulttree) |
| Getting Started: IRulesEngine and initiating the engine | [API overview](reference/api-overview.md) and [Load rules](how-to/load-rules.md) |
| Getting Started: Success and failure | [API overview: result extension methods](reference/api-overview.md#result-extension-methods) and [Your first workflow](getting-started/first-workflow.md) |
| Use Case (the discount scenario) | [Your first workflow](getting-started/first-workflow.md) |

The old `Getting Started` page also described APIs that no longer exist (`ILogger` and the `ExecuteRule` methods). They were replaced by `ExecuteAllRulesAsync`; see the [upgrade guide](how-to/upgrade.md).
