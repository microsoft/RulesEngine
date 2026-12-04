// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.Models;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace RulesEngine.Interfaces
{
    /// <summary>
    /// The interface of the rules engine. Use it to depend on the engine, or to replace it with a test double.
    /// </summary>
    public interface IRulesEngine
    {
        /// <summary>
        /// This will execute all the rules of the specified workflow
        /// </summary>
        /// <param name="workflowName">The name of the workflow with rules to execute against the inputs</param>
        /// <param name="inputs">A variable number of inputs</param>
        /// <returns>List of rule results</returns>
        ValueTask<List<RuleResultTree>> ExecuteAllRulesAsync(string workflowName, params object[] inputs);

        /// <summary>
        /// This will execute all the rules of the specified workflow
        /// </summary>
        /// <param name="workflowName">The name of the workflow with rules to execute against the inputs</param>
        /// <param name="ruleParams">A variable number of rule parameters</param>
        /// <returns>List of rule results</returns>
        ValueTask<List<RuleResultTree>> ExecuteAllRulesAsync(string workflowName, params RuleParameter[] ruleParams);

        /// <summary>
        /// This will execute all the rules of the specified workflow with cooperative cancellation.
        /// </summary>
        /// <param name="workflowName">The name of the workflow with rules to execute against the inputs</param>
        /// <param name="ruleParams">The rule parameters</param>
        /// <param name="cancellationToken">Token observed between rules and before each action</param>
        /// <returns>List of rule results</returns>
        ValueTask<List<RuleResultTree>> ExecuteAllRulesAsync(string workflowName, RuleParameter[] ruleParams, CancellationToken cancellationToken);

        /// <summary>
        /// Evaluates one top-level rule of a workflow and returns its result. The other rules of the workflow are not evaluated.
        /// Global parameters, formatted error messages, actions and the error settings work as in <c>ExecuteAllRulesAsync</c>.
        /// </summary>
        /// <param name="workflowName">The name of the workflow that contains the rule.</param>
        /// <param name="ruleName">The name of the rule. It must be an enabled top-level rule of the workflow, including injected rules.</param>
        /// <param name="inputs">A variable number of inputs</param>
        /// <returns>The result of the rule, with the results of its nested rules in <c>ChildResults</c>.</returns>
        /// <exception cref="System.ArgumentException">The workflow or the rule does not exist.</exception>
        ValueTask<RuleResultTree> ExecuteRuleAsync(string workflowName, string ruleName, params object[] inputs);

        /// <summary>
        /// Evaluates one top-level rule of a workflow and returns its result. The other rules of the workflow are not evaluated.
        /// Global parameters, formatted error messages, actions and the error settings work as in <c>ExecuteAllRulesAsync</c>.
        /// </summary>
        /// <param name="workflowName">The name of the workflow that contains the rule.</param>
        /// <param name="ruleName">The name of the rule. It must be an enabled top-level rule of the workflow, including injected rules.</param>
        /// <param name="ruleParams">A variable number of rule parameters</param>
        /// <returns>The result of the rule, with the results of its nested rules in <c>ChildResults</c>.</returns>
        /// <exception cref="System.ArgumentException">The workflow or the rule does not exist.</exception>
        ValueTask<RuleResultTree> ExecuteRuleAsync(string workflowName, string ruleName, params RuleParameter[] ruleParams);

        /// <summary>
        /// Evaluates one top-level rule of a workflow with cooperative cancellation and returns its result.
        /// The other rules of the workflow are not evaluated.
        /// </summary>
        /// <param name="workflowName">The name of the workflow that contains the rule.</param>
        /// <param name="ruleName">The name of the rule. It must be an enabled top-level rule of the workflow, including injected rules.</param>
        /// <param name="ruleParams">The rule parameters</param>
        /// <param name="cancellationToken">Token observed before the rule and before each action</param>
        /// <returns>The result of the rule, with the results of its nested rules in <c>ChildResults</c>.</returns>
        /// <exception cref="System.ArgumentException">The workflow or the rule does not exist.</exception>
        /// <exception cref="System.OperationCanceledException">The token was cancelled.</exception>
        ValueTask<RuleResultTree> ExecuteRuleAsync(string workflowName, string ruleName, RuleParameter[] ruleParams, CancellationToken cancellationToken);

        /// <summary>
        /// Evaluates one top-level rule of a workflow and always runs its action (even when
        /// <c>ReSettings.AutoExecuteActions</c> is <c>false</c>).
        /// </summary>
        /// <param name="workflowName">The name of the workflow that contains the rule.</param>
        /// <param name="ruleName">The name of the rule. It must be an enabled top-level rule of the workflow, including injected rules.</param>
        /// <param name="ruleParameters">The inputs.</param>
        /// <returns>The output of the action and the rule results, including those of chained rules.</returns>
        /// <exception cref="System.ArgumentException">The workflow or the rule does not exist.</exception>
        ValueTask<ActionRuleResult> ExecuteActionWorkflowAsync(string workflowName, string ruleName, RuleParameter[] ruleParameters);

        /// <summary>
        /// Adds new workflows to RulesEngine
        /// </summary>
        /// <param name="Workflows">The workflows to add.</param>
        /// <exception cref="global::RulesEngine.Exceptions.RuleValidationException">A workflow is invalid or its name is already registered.</exception>
        void AddWorkflow(params Workflow[] Workflows);

        /// <summary>
        /// Removes all registered workflows from RulesEngine
        /// </summary>
        void ClearWorkflows();

        /// <summary>
        /// Removes the workflow from RulesEngine
        /// </summary>
        /// <param name="workflowNames"></param>
        void RemoveWorkflow(params string[] workflowNames);

        /// <summary>
        /// Checks is workflow exist.
        /// </summary>
        /// <param name="workflowName">The workflow name.</param>
        /// <returns> <c>true</c> if contains the specified workflow name; otherwise, <c>false</c>.</returns>
        bool ContainsWorkflow(string workflowName);

        /// <summary>
        /// Returns the list of all registered workflow names
        /// </summary>
        /// <returns></returns>
        List<string> GetAllRegisteredWorkflowNames();
        /// <summary>
        /// Adds new workflows, or replaces existing workflows that have the same name. The next execution recompiles a replaced workflow.
        /// </summary>
        /// <param name="Workflows">The workflows to add or replace.</param>
        /// <exception cref="global::RulesEngine.Exceptions.RuleValidationException">A workflow is invalid.</exception>
        void AddOrUpdateWorkflow(params Workflow[] Workflows);
    }
}
