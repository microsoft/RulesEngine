// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.HelperFunctions;
using RulesEngine.Models;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace RulesEngine
{
    /// <summary>Class RulesCache.</summary>
    internal class RulesCache
    {
        /// <summary>The compiled workflows, by workflow name and input names and types.</summary>
        private readonly MemCache _compiledWorkflows;

        /// <summary>The workflow rules with their version</summary>
        private readonly ConcurrentDictionary<string, (Workflow, long)> _workflow = new ConcurrentDictionary<string, (Workflow, long)>();

        private long _lastVersion;

        public RulesCache(ReSettings reSettings)
        {
            _compiledWorkflows = new MemCache(reSettings.CacheConfig);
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
            // Every registration gets its own version, also when the workflow was removed in between. Versions are only
            // compared for equality.
            _workflow[workflowName] = (rules, Interlocked.Increment(ref _lastVersion));
        }

        /// <summary>Adds or replaces a compiled workflow, unless the workflow was updated or removed since it was compiled.</summary>
        /// <param name="compiledRulesKey">The compiled rules key.</param>
        /// <param name="compiledWorkflow">The compiled workflow.</param>
        public void AddOrUpdateCompiledWorkflow(string compiledRulesKey, CompiledWorkflow compiledWorkflow)
        {
            if (!IsCurrentVersion(compiledWorkflow.WorkflowName, compiledWorkflow.Version))
            {
                return;
            }
            _compiledWorkflows.Set(compiledRulesKey, compiledWorkflow);

            // The workflow may have been updated or removed since the check above. Remove and Clear only delete what is in the
            // cache at that time. This may delete the entry of a newer version, which is then compiled again.
            if (!IsCurrentVersion(compiledWorkflow.WorkflowName, compiledWorkflow.Version))
            {
                _compiledWorkflows.Remove(compiledRulesKey);
            }
        }

        private bool IsCurrentVersion(string workflowName, long version)
        {
            return _workflow.TryGetValue(workflowName, out (Workflow rules, long version) current) && current.version == version;
        }

        /// <summary>Gets the compiled workflow if it is up to date.</summary>
        /// <param name="compiledRulesKey">The compiled rules key.</param>
        /// <param name="workflowName">The workflow name.</param>
        /// <param name="compiledWorkflow">The compiled workflow. Only valid when the method returns <c>true</c>.</param>
        /// <returns>
        ///   <c>true</c> if it was compiled from the current version of the workflow; otherwise, <c>false</c>.</returns>
        public bool TryGetCompiledWorkflow(string compiledRulesKey, string workflowName, out CompiledWorkflow compiledWorkflow)
        {
            compiledWorkflow = GetCompiledWorkflow(compiledRulesKey);
            return compiledWorkflow != null && IsCurrentVersion(workflowName, compiledWorkflow.Version);
        }

        /// <summary>Gets the compiled workflow of any version.</summary>
        /// <param name="compiledRulesKey">The compiled rules key.</param>
        /// <returns>The compiled workflow, or <c>null</c> if there is none.</returns>
        internal CompiledWorkflow GetCompiledWorkflow(string compiledRulesKey)
        {
            return _compiledWorkflows.Get<CompiledWorkflow>(compiledRulesKey);
        }

        /// <summary>Clears this instance.</summary>
        public void Clear()
        {
            _workflow.Clear();
            _compiledWorkflows.Clear();
        }

        /// <summary>Gets the work flow rules.</summary>
        /// <param name="workflowName">Name of the workflow.</param>
        /// <returns>Workflows.</returns>
        /// <exception cref="Exception">Could not find injected Workflow: {wfname}</exception>
        public Workflow GetWorkflow(string workflowName)
        {
            return GetWorkflow(workflowName, null, out _);
        }

        /// <summary>Gets the workflow together with its current version.</summary>
        /// <param name="workflowName">Name of the workflow.</param>
        /// <param name="version">The version to store with the rules compiled from it.</param>
        /// <returns>The workflow, or <c>null</c> if it does not exist.</returns>
        public Workflow GetWorkflow(string workflowName, out long version)
        {
            return GetWorkflow(workflowName, null, out version);
        }

        private Workflow GetWorkflow(string workflowName, HashSet<string> visited, out long version)
        {
            version = 0;
            if (_workflow.TryGetValue(workflowName, out (Workflow rules, long version) WorkflowsObj))
            {
                version = WorkflowsObj.version;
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

        /// <summary>Removes the specified workflow name.</summary>
        /// <param name="workflowName">Name of the workflow.</param>
        public void Remove(string workflowName)
        {
            if (_workflow.TryRemove(workflowName, out var workflowObj))
            {
                // Match on the stored workflow name: a key prefix can't tell workflow "A" from "A-B".
                var compiledKeysToRemove = _compiledWorkflows.GetKeys()
                    .Where(key => _compiledWorkflows.TryGetValue(key, out CompiledWorkflow entry)
                        && string.Equals(entry.WorkflowName, workflowName, StringComparison.Ordinal))
                    .ToList();
                foreach (var key in compiledKeysToRemove)
                {
                    _compiledWorkflows.Remove(key);
                }
            }
        }
    }
}
