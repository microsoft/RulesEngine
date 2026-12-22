// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.HelperFunctions;
using RulesEngine.Models;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace RulesEngine
{
    /// <summary>Class RulesCache.</summary>
    internal class RulesCache
    {
        /// <summary>The compile rules</summary>
        private readonly MemCache _compileRules;

        /// <summary>Per-workflow compiled delegate that evaluates all global params once.</summary>
        private readonly MemCache _compiledGlobalParams;

        /// <summary>The workflow rules</summary>
        private readonly ConcurrentDictionary<string, (Workflow, long)> _workflow = new ConcurrentDictionary<string, (Workflow, long)>();


        public RulesCache(ReSettings reSettings)
        {
            _compileRules = new MemCache(reSettings.CacheConfig);
            _compiledGlobalParams = new MemCache(reSettings.CacheConfig);
        }

        /// <summary>Adds or updates the workflow-level global-params delegate.</summary>
        public void AddOrUpdateGlobalParamsDelegate(string compiledRuleKey, Func<object[], Dictionary<string, object>> globalParamsDelegate)
        {
            _compiledGlobalParams.Set(compiledRuleKey, globalParamsDelegate);
        }

        /// <summary>Gets the workflow-level global-params delegate, or null if the workflow has no globals.</summary>
        public Func<object[], Dictionary<string, object>> GetGlobalParamsDelegate(string compiledRuleKey)
        {
            return _compiledGlobalParams.Get<Func<object[], Dictionary<string, object>>>(compiledRuleKey);
        }

        /// <summary>Removes any cached workflow-level global-params delegate for the specified compiled rule key.</summary>
        public void RemoveGlobalParamsDelegate(string compiledRuleKey)
        {
            _compiledGlobalParams.Remove(compiledRuleKey);
        }


        /// <summary>Determines whether [contains workflow rules] [the specified workflow name].</summary>
        /// <param name="workflowName">Name of the workflow.</param>
        /// <returns>
        ///   <c>true</c> if [contains workflow rules] [the specified workflow name]; otherwise, <c>false</c>.</returns>
        public bool ContainsWorkflows(string workflowName)
        {
            return _workflow.ContainsKey(workflowName);
        }

        public List<string> GetAllWorkflowNames()
        {
            return _workflow.Keys.ToList();
        }

        /// <summary>Names of the workflow's own GlobalParams; empty if the workflow is unknown.</summary>
        /// <remarks>Reads the stored workflow directly: GetWorkflow resolves WorkflowsToInject, which only adds rules, not globals.</remarks>
        internal IEnumerable<string> GetGlobalParamNames(string workflowName)
        {
            if (string.IsNullOrEmpty(workflowName) || !_workflow.TryGetValue(workflowName, out var entry))
            {
                return Enumerable.Empty<string>();
            }
            return entry.Item1.GlobalParams?.Where(p => !string.IsNullOrEmpty(p?.Name)).Select(p => p.Name)
                ?? Enumerable.Empty<string>();
        }

        /// <summary>Adds the or update workflow rules.</summary>
        /// <param name="workflowName">Name of the workflow.</param>
        /// <param name="rules">The rules.</param>
        public void AddOrUpdateWorkflows(string workflowName, Workflow rules)
        {
            long ticks = DateTime.UtcNow.Ticks;
            // Always later than the version it replaces, even within one clock tick or when the clock is set back.
            _workflow.AddOrUpdate(workflowName, (rules, ticks), (k, v) => (rules, Math.Max(ticks, v.Item2 + 1)));
        }

        /// <summary>Adds the or update compiled rule.</summary>
        /// <param name="compiledRuleKey">The compiled rule key.</param>
        /// <param name="workflowName">The workflow the rules were compiled from.</param>
        /// <param name="workflowTimestamp">The timestamp of the workflow version the rules were compiled from, as returned by
        /// <see cref="GetWorkflow(string, out long)"/>. The time of compilation would hide an update made while compiling.</param>
        /// <param name="compiledRule">The compiled rule.</param>
        public void AddOrUpdateCompiledRule(string compiledRuleKey, string workflowName, long workflowTimestamp, IDictionary<string, RuleFunc<RuleResultTree>> compiledRule)
        {
            _compileRules.Set(compiledRuleKey, (compiledRule, workflowTimestamp, workflowName));
        }

        /// <summary>Checks if the compiled rules are up-to-date.</summary>
        /// <param name="compiledRuleKey">The compiled rule key.</param>
        /// <param name="workflowName">The workflow name.</param>
         /// <returns>
        ///   <c>true</c> if the rules were compiled from the current version of the workflow; otherwise, <c>false</c>.</returns>
        public bool AreCompiledRulesUpToDate(string compiledRuleKey, string workflowName)
        {
            if (_compileRules.TryGetValue(compiledRuleKey, out (IDictionary<string, RuleFunc<RuleResultTree>> rules, long tick, string workflowName) compiledRulesObj))
            {
                if (_workflow.TryGetValue(workflowName, out (Workflow rules, long tick) WorkflowsObj))
                {
                    return compiledRulesObj.tick == WorkflowsObj.tick;
                }
            }

            return false;
        }

        /// <summary>Clears this instance.</summary>
        public void Clear()
        {
            _workflow.Clear();
            _compileRules.Clear();
            _compiledGlobalParams.Clear();
        }

        /// <summary>Gets the work flow rules.</summary>
        /// <param name="workflowName">Name of the workflow.</param>
        /// <returns>Workflows.</returns>
        /// <exception cref="Exception">Could not find injected Workflow: {wfname}</exception>
        public Workflow GetWorkflow(string workflowName)
        {
            return GetWorkflow(workflowName, null, out _);
        }

        /// <summary>Gets the workflow together with the timestamp of its current version.</summary>
        /// <param name="workflowName">Name of the workflow.</param>
        /// <param name="timestamp">The timestamp to store with the rules compiled from it.</param>
        /// <returns>The workflow, or <c>null</c> if it does not exist.</returns>
        public Workflow GetWorkflow(string workflowName, out long timestamp)
        {
            return GetWorkflow(workflowName, null, out timestamp);
        }

        private Workflow GetWorkflow(string workflowName, HashSet<string> visited, out long timestamp)
        {
            timestamp = 0;
            if (_workflow.TryGetValue(workflowName, out (Workflow rules, long tick) WorkflowsObj))
            {
                timestamp = WorkflowsObj.tick;
                var workflow = WorkflowsObj.rules;
                if (workflow.WorkflowsToInject?.Any() == true)
                {
                    visited ??= new HashSet<string>(StringComparer.Ordinal);
                    if (!visited.Add(workflowName))
                    {
                        throw new InvalidOperationException($"Circular WorkflowsToInject reference detected involving workflow: {workflowName}");
                    }

                    var combinedRules = workflow.Rules?.ToList() ?? new List<Rule>();
                    foreach (string wfname in workflow.WorkflowsToInject)
                    {
                        if (visited.Contains(wfname))
                        {
                            throw new InvalidOperationException($"Circular WorkflowsToInject reference detected involving workflow: {wfname}");
                        }

                        var injectedWorkflow = GetWorkflow(wfname, visited, out _);
                        if (injectedWorkflow == null)
                        {
                            throw new Exception($"Could not find injected Workflow: {wfname}");
                        }

                        if (injectedWorkflow.Rules != null)
                        {
                            combinedRules.AddRange(injectedWorkflow.Rules);
                        }
                    }

                    visited.Remove(workflowName);

                    return new Workflow
                    {
                        WorkflowName = workflow.WorkflowName,
                        RuleExpressionType = workflow.RuleExpressionType,
                        GlobalParams = workflow.GlobalParams,
                        WorkflowsToInject = workflow.WorkflowsToInject,
                        Rules = combinedRules
                    };
                }

                return workflow;
            }
            else
            {
                return null;
            }
        }


        /// <summary>Gets the compiled rules.</summary>
        /// <param name="compiledRulesKey">The compiled rules key.</param>
        /// <returns>CompiledRule.</returns>
        public IDictionary<string, RuleFunc<RuleResultTree>> GetCompiledRules(string compiledRulesKey)
        {
            return _compileRules.Get<(IDictionary<string, RuleFunc<RuleResultTree>> rules, long tick, string workflowName)>(compiledRulesKey).rules;
        }

        /// <summary>Removes the specified workflow name.</summary>
        /// <param name="workflowName">Name of the workflow.</param>
        public void Remove(string workflowName)
        {
            if (_workflow.TryRemove(workflowName, out var workflowObj))
            {
                // Match on the stored workflow name: a key prefix can't tell workflow "A" from "A-B".
                var compiledKeysToRemove = _compileRules.GetKeys()
                    .Where(key => _compileRules.TryGetValue(key, out (IDictionary<string, RuleFunc<RuleResultTree>> rules, long tick, string workflowName) entry)
                        && string.Equals(entry.workflowName, workflowName, StringComparison.Ordinal))
                    .ToList();
                foreach (var key in compiledKeysToRemove)
                {
                    _compileRules.Remove(key);
                    _compiledGlobalParams.Remove(key);
                }
            }
        }
    }
}
