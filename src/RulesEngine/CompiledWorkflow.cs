// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.Models;
using System;
using System.Collections.Generic;

namespace RulesEngine
{
    /// <summary>
    /// One version of a workflow, compiled for one set of input names and types. A call gets this object once and uses
    /// nothing else, so another call that evicts or replaces the cache entry can't change what it runs.
    /// </summary>
    internal sealed class CompiledWorkflow
    {
        internal CompiledWorkflow(string workflowName, long version, Dictionary<string, (Rule rule, RuleFunc<RuleResultTree> evaluate)> rules,
            Func<object[], Dictionary<string, object>> evaluateGlobalParams)
        {
            WorkflowName = workflowName;
            Version = version;
            Rules = rules;
            EvaluateGlobalParams = evaluateGlobalParams;
        }

        internal string WorkflowName { get; }

        /// <summary>The version of the workflow, as returned by <see cref="RulesCache.GetWorkflow(string, out long)"/>.</summary>
        internal long Version { get; }

        /// <summary>The enabled rules by name, in the order of the workflow. Not changed after construction.</summary>
        internal Dictionary<string, (Rule rule, RuleFunc<RuleResultTree> evaluate)> Rules { get; }

        /// <summary>Evaluates all global params for the values of the inputs. <c>null</c> if the workflow has none.</summary>
        internal Func<object[], Dictionary<string, object>> EvaluateGlobalParams { get; }
    }
}
