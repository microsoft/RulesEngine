# Caching and invalidation

Compiling an expression is the expensive part of evaluating a rule, so RulesEngine caches at several levels. Knowing what is cached and when it is refreshed explains most performance and "why did my change not apply" questions.

<!-- diagram: cache-layers -->
```mermaid
flowchart TB
    exec["ExecuteAllRulesAsync"] --> L2
    subgraph engine["Per RulesEngine instance"]
        L1[("1. Workflow store<br/>key: WorkflowName")]
        L2[("2. Compiled rules<br/>key: workflow + input names and types")]
        L3[("3. Compiled global params<br/>same key as compiled rules")]
        L4[("4. Expression delegate cache<br/>key: settings + parameters + expression")]
        L5["5. ParsingConfig and type provider<br/>reused until CustomTypes changes"]
    end
    L2 -- "stale or missing" --> L1
    L2 -- "needs compile" --> L4
    L4 -- "miss" --> L5
    L5 --> dlc["System.Linq.Dynamic.Core<br/>parse and compile"]
    AddOrUpdate["AddOrUpdateWorkflow"] -. "new version makes layers 2 and 3 stale" .-> L1
    Remove["RemoveWorkflow / ClearWorkflows"] -. "evicts" .-> L2
    Remove -. "evicts" .-> L3
```

_Figure 1. Cache layers inside one engine instance. Engine instances share none of these layers, only facts about types: which types of an assembly have `[DynamicLinqType]`, and the properties of input types._

| # | What | Key | Refreshed or evicted by |
| --- | --- | --- | --- |
| 1 | The `Workflow` objects you registered, each with a version number | `WorkflowName` | `AddOrUpdateWorkflow` replaces it; `RemoveWorkflow` and `ClearWorkflows` delete it. |
| 2 | Compiled rules (one delegate per rule), in one cache entry with layer 3 and the version they were compiled from | Workflow name plus every input's name and full type name | Stale when they were compiled from another version of the workflow, so the next call recompiles. Removed with the workflow. |
| 3 | The compiled delegate that evaluates global parameters | Same as layer 2 | Replaced or removed together with layer 2, so a workflow update that removes or breaks its global parameters never keeps running the old ones. |
| 4 | Compiled expression delegates | A version number of `ReSettings.CustomTypes`, return type, parameter names and types, expression text (for global and local parameters: the name and text of each) | Compiled again on next use when a type is removed from `CustomTypes` or replaced, because an expression can then refer to another type. Adding types keeps the delegates, except those of expressions that could not be parsed and return a default value (`EnableExceptionAsErrorMessageForRuleExpressionParsing` set to `false`): they are parsed again. First in, first out when the size limit is reached. Disabled when `CacheConfig.SizeLimit` is `0` or less. |
| 5 | The `ParsingConfig` and `CustomTypeProvider` used by the parser | Reference of `ReSettings.CustomTypes` | Rebuilt only when the `CustomTypes` array is replaced. |

## Things worth knowing

- **Changing a workflow.** Use `AddOrUpdateWorkflow` (or remove and add again). Every registration gets a new version number, so the next execution finds that its compiled rules are from another version and recompiles. This also holds when the workflow is updated while an earlier version is still being compiled.
- **One version per call.** A call looks up its compiled rules and global parameters once. Updates and evictions during the call do not change what it runs.
- **A new input shape recompiles.** The same workflow executed with a different input type, a different input name or an additional input has a different cache key and compiles again. Passing consistently shaped inputs keeps the hot path fast. See [How inputs are typed](how-inputs-are-typed.md).
- **Removing a workflow is exact.** Compiled entries are matched on the workflow name they were compiled from, so removing `A` never evicts `A-B`.
- **Size limit.** `MemCacheConfig.SizeLimit` (default 1000) is a count of entries per cache, not a size in bytes. Entries never expire by time.
- **Injected workflows.** `WorkflowsToInject` is resolved when a workflow is compiled, into a new combined workflow. The stored workflow is never modified, and circular injections raise `InvalidOperationException`.
- **Auto-registered input types.** With `AutoRegisterInputType` the engine adds input types to `CustomTypes` only when it discovers new ones, so the parser's configuration is not rebuilt (and assemblies are not rescanned) on every registration.
- **Warm-up cost.** The first execution of a large workflow pays the compile cost. `EnableParallelRuleCompilation` can shorten it for workflows with at least 32 enabled rules, and is ignored when `UseFastExpressionCompiler` is on. Calls that need the same rules while they are being compiled wait for that compilation instead of starting their own. If it throws, each waiting call compiles again, so that it gets its own exception.
