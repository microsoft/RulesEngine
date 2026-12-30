// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using FluentValidation;
using RulesEngine.Actions;
using RulesEngine.Exceptions;
using RulesEngine.ExpressionBuilders;
using RulesEngine.Extensions;
using RulesEngine.HelperFunctions;
using RulesEngine.Interfaces;
using RulesEngine.Models;
using RulesEngine.Validators;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace RulesEngine
{
    using System.Text.Json;

    /// <summary>
    /// Evaluates workflows of rules against inputs. Register workflows with the constructor or <c>AddWorkflow</c>,
    /// then call <c>ExecuteAllRulesAsync</c>. Compiled rules are cached inside the instance, so create
    /// one engine and reuse it.
    /// </summary>
    /// <seealso cref="IRulesEngine" />
    public class RulesEngine : IRulesEngine
    {
        #region Variables
        private readonly ReSettings _reSettings;
        private readonly RulesCache _rulesCache;
        private readonly RuleExpressionParser _ruleExpressionParser;
        private readonly RuleCompiler _ruleCompiler;
        private readonly ActionFactory _actionFactory;

        // Compilations in progress, by compiled-rules key and workflow version. Entries only live while compiling.
        private readonly ConcurrentDictionary<(string compiledRulesKey, long workflowVersion), Lazy<CompiledWorkflow>> _runningCompilations
            = new ConcurrentDictionary<(string compiledRulesKey, long workflowVersion), Lazy<CompiledWorkflow>>();

        // Below this rule count, Parallel.For's scheduling cost exceeds the speedup from
        // distributing CompileRule across threads. See ReSettings.EnableParallelRuleCompilation.
        private const int MinRulesForParallelCompilation = 32;
        #endregion

        #region Constructor
        /// <summary>
        /// Initializes a new instance of the <see cref="RulesEngine"/> class from workflows in JSON.
        /// </summary>
        /// <param name="jsonConfig">One JSON object per workflow (not an array).</param>
        /// <param name="reSettings">The settings, or <c>null</c> for the defaults.</param>
        /// <exception cref="RuleValidationException">A workflow is invalid.</exception>
        public RulesEngine(string[] jsonConfig, ReSettings reSettings = null) : this(reSettings)
        {
            var workflow = jsonConfig.Select(item => JsonSerializer.Deserialize<Workflow>(item)).ToArray();
            AddWorkflow(workflow);
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="RulesEngine"/> class with workflows.
        /// </summary>
        /// <param name="Workflows">The workflows to register.</param>
        /// <param name="reSettings">The settings, or <c>null</c> for the defaults.</param>
        /// <exception cref="RuleValidationException">A workflow is invalid or two workflows have the same name.</exception>
        public RulesEngine(Workflow[] Workflows, ReSettings reSettings = null) : this(reSettings)
        {
            AddWorkflow(Workflows);
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="RulesEngine"/> class without workflows. Add them with <c>AddWorkflow</c>.
        /// </summary>
        /// <param name="reSettings">The settings, or <c>null</c> for the defaults. The engine keeps a copy.</param>
        public RulesEngine(ReSettings reSettings = null)
        {
            _reSettings = reSettings == null ? new ReSettings(): new ReSettings(reSettings);
            if(_reSettings.CacheConfig == null)
            {
                _reSettings.CacheConfig = new MemCacheConfig();         
            }
            _rulesCache = new RulesCache(_reSettings);
            _ruleExpressionParser = new RuleExpressionParser(_reSettings);
            _ruleCompiler = new RuleCompiler(new RuleExpressionBuilderFactory(_reSettings, _ruleExpressionParser),_reSettings);
            _actionFactory = new ActionFactory(GetActionRegistry(_reSettings));
        }

        private IDictionary<string, Func<ActionBase>> GetActionRegistry(ReSettings reSettings)
        {
            var actionDictionary = GetDefaultActionRegistry();
            var customActions = reSettings.CustomActions ?? new Dictionary<string, Func<ActionBase>>();
            foreach (var customAction in customActions)
            {
                actionDictionary.Add(customAction);
            }
            return actionDictionary;

        }
        #endregion

        #region Public Methods

        /// <summary>
        /// This will execute all the rules of the specified workflow
        /// </summary>
        /// <param name="workflowName">The name of the workflow with rules to execute against the inputs</param>
        /// <param name="inputs">A variable number of inputs</param>
        /// <returns>List of rule results</returns>
        public async ValueTask<List<RuleResultTree>> ExecuteAllRulesAsync(string workflowName, params object[] inputs)
        {
            var ruleParams = new List<RuleParameter>();

            for (var i = 0; i < inputs.Length; i++)
            {
                var input = inputs[i];
                ruleParams.Add(new RuleParameter($"input{i + 1}", input));
            }

            return await ExecuteAllRulesAsync(workflowName, ruleParams.ToArray());
        }

        /// <summary>
        /// This will execute all the rules of the specified workflow
        /// </summary>
        /// <param name="workflowName">The name of the workflow with rules to execute against the inputs</param>
        /// <param name="ruleParams">A variable number of rule parameters</param>
        /// <returns>List of rule results</returns>
        public async ValueTask<List<RuleResultTree>> ExecuteAllRulesAsync(string workflowName, params RuleParameter[] ruleParams)
        {
            return await ExecuteAllRulesAsync(workflowName, ruleParams, default);
        }

        /// <summary>
        /// This will execute all the rules of the specified workflow with cooperative cancellation.
        /// </summary>
        /// <param name="workflowName">The name of the workflow with rules to execute against the inputs</param>
        /// <param name="ruleParams">The rule parameters</param>
        /// <param name="cancellationToken">Token observed between rules and before each action. A single
        /// rule's compiled expression is not interrupted mid-evaluation; cancellation is cooperative at
        /// rule and action boundaries.</param>
        /// <returns>List of rule results</returns>
        public async ValueTask<List<RuleResultTree>> ExecuteAllRulesAsync(string workflowName, RuleParameter[] ruleParams, CancellationToken cancellationToken)
        {
            var ruleResultList = ValidateWorkflowAndExecuteRule(workflowName, SortByName(ruleParams), cancellationToken);
            if (_reSettings.AutoExecuteActions)
            {
                await ExecuteActionAsync(ruleResultList, cancellationToken);
            }
            return ruleResultList;
        }

        // Compiled rules are cached by input names and types, so the order of the inputs must not matter.
        private static RuleParameter[] SortByName(RuleParameter[] ruleParameters)
        {
            var sorted = ruleParameters.ToArray();
            Array.Sort(sorted, (a, b) => string.Compare(a.Name, b.Name));
            return sorted;
        }

        private async ValueTask ExecuteActionAsync(IEnumerable<RuleResultTree> ruleResultList, CancellationToken cancellationToken = default)
        {
            foreach (var ruleResult in ruleResultList)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if(ruleResult.ChildResults !=  null)
                {
                    await ExecuteActionAsync(ruleResult.ChildResults, cancellationToken);
                }
                if (GetActionInfo(ruleResult) == null)
                {
                    ruleResult.ActionResult = new ActionResult();
                    continue;
                }
                var actionResult = await ExecuteActionForRuleResult(ruleResult, false);
                ruleResult.ActionResult = new ActionResult {
                    Output = actionResult.Output,
                    Exception = actionResult.Exception
                };
                ThrowIfActionExceptionShouldPropagate(actionResult, ruleResult);
            }
        }

        /// <inheritdoc />
        public ValueTask<ActionRuleResult> ExecuteActionWorkflowAsync(string workflowName, string ruleName, RuleParameter[] ruleParameters)
            => ExecuteActionWorkflowInternalAsync(workflowName, ruleName, ruleParameters, allowAutoRegisterInputTypes: true);

        internal async ValueTask<ActionRuleResult> ExecuteActionWorkflowInternalAsync(
            string workflowName, string ruleName, RuleParameter[] ruleParameters, bool allowAutoRegisterInputTypes)
        {
            // Sort to match the cache-key convention used by ExecuteAllRulesAsync.
            var sortedArr = SortByName(ruleParameters);

            // Compile the whole workflow once and reuse — was previously recompiled every call,
            // which was the hot path the reporter of #471 saw.
            var compiledWorkflow = RegisterRule(workflowName, sortedArr, allowAutoRegisterInputTypes);
            if (compiledWorkflow == null)
            {
                throw new ArgumentException($"Rule config file is not present for the {workflowName} workflow");
            }

            if (!compiledWorkflow.Rules.TryGetValue(ruleName, out var compiledRule))
            {
                throw new ArgumentException($"Workflow `{workflowName}` does not contain any rule named `{ruleName}`");
            }

            var extendedRuleParameters = AppendGlobals(sortedArr, compiledWorkflow.EvaluateGlobalParams);
            var resultTree = compiledRule.evaluate(extendedRuleParameters);
            // Mirror ExecuteAllRulesAsync's behavior: format the per-rule ErrorMessage template
            // into ExceptionMessage before any action runs / before returning. See #519.
            FormatErrorMessages(new[] { resultTree });
            var actionResult = await ExecuteActionForRuleResult(resultTree, true);
            ThrowIfActionExceptionShouldPropagate(actionResult, resultTree);
            return actionResult;
        }

        // GlobalParams the workflow evaluates itself, compared the way the expression parser compares identifiers.
        // Used by EvaluateRuleAction to drop forwarded values the target workflow recomputes (#626).
        internal ISet<string> GetEvaluatedGlobalParamNames(string workflowName)
        {
            var comparer = _reSettings.IsExpressionCaseSensitive ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
            if (!_reSettings.EnableScopedParams)
            {
                return new HashSet<string>(comparer);
            }
            return new HashSet<string>(_rulesCache.GetGlobalParamNames(workflowName), comparer);
        }

        // Invokes the supplied globals delegate (if any) and appends the results as RuleParameters.
        private static RuleParameter[] AppendGlobals(RuleParameter[] ruleParameters, Func<object[], Dictionary<string, object>> globalParamsDelegate)
        {
            if (globalParamsDelegate == null)
            {
                return ruleParameters;
            }
            var inputs = ruleParameters.Select(c => c.Value).ToArray();
            var evaluated = globalParamsDelegate(inputs);

            // Catch input/global name collisions here with a clear error instead of letting
            // Helpers.ToResultTree's ToDictionary throw the cryptic "key already added" message.
            var inputNames = new HashSet<string>(ruleParameters.Select(c => c.Name), StringComparer.Ordinal);
            foreach (var key in evaluated.Keys)
            {
                if (inputNames.Contains(key))
                {
                    throw new RuleException(string.Format(Constants.GLOBAL_PARAM_INPUT_COLLISION_ERRMSG, key));
                }
            }

            var globals = evaluated.Select(kv => new RuleParameter(kv.Key, kv.Value));
            return ruleParameters.Concat(globals).ToArray();
        }

        private void ThrowIfActionExceptionShouldPropagate(ActionRuleResult actionResult, RuleResultTree resultTree)
        {
            if (actionResult?.Exception == null)
            {
                return;
            }
            if (_reSettings.IgnoreException || _reSettings.EnableExceptionAsErrorMessage)
            {
                return;
            }
            actionResult.Exception.Data[nameof(Rule.RuleName)] = resultTree?.Rule?.RuleName;
            throw actionResult.Exception;
        }

        private static ActionInfo GetActionInfo(RuleResultTree resultTree)
        {
            var ruleActions = resultTree?.Rule?.Actions;
            return resultTree?.IsSuccess == true ? ruleActions?.OnSuccess : ruleActions?.OnFailure;
        }

        private async ValueTask<ActionRuleResult> ExecuteActionForRuleResult(RuleResultTree resultTree, bool includeRuleResults = false)
        {
            var actionInfo = GetActionInfo(resultTree);

            if (actionInfo != null)
            {
                var action = _actionFactory.Get(actionInfo.Name);
                var ruleParameters = resultTree.Inputs.Select(kv => new RuleParameter(kv.Key, kv.Value)).ToArray();
                return await action.ExecuteAndReturnResultAsync(new ActionContext(actionInfo.Context, resultTree), ruleParameters, includeRuleResults);
            }
            else
            {
                //If there is no action,return output as null and return the result for rule
                return new ActionRuleResult {
                    Output = null,
                    Results = includeRuleResults ? new List<RuleResultTree>() { resultTree } : null
                };
            }
        }

        #endregion

        #region Private Methods

        /// <summary>
        /// Adds the workflow if the workflow name is not already added. Ignores the rest.
        /// </summary>
        /// <param name="workflows">The workflow rules.</param>
        /// <exception cref="RuleValidationException"></exception>
        public void AddWorkflow(params Workflow[] workflows)
        {
            try
            {
                foreach (var workflow in workflows)
                {                    
                    var validator = new WorkflowsValidator();
                    validator.ValidateAndThrow(workflow);
                    if (!_rulesCache.ContainsWorkflows(workflow.WorkflowName))
                    {
                        _rulesCache.AddOrUpdateWorkflows(workflow.WorkflowName, workflow);
                    }
                    else
                    {
                        throw new ValidationException($"Cannot add workflow `{workflow.WorkflowName}` as it already exists. Use `AddOrUpdateWorkflow` to update existing workflow");
                    }
                }
            }
            catch (ValidationException ex)
            {
                throw new RuleValidationException(ex.Message, ex.Errors);
            }
        }

        /// <summary>
        /// Adds new workflow rules if not previously added.
        /// Or updates the rules for an existing workflow.
        /// </summary>
        /// <param name="workflows">The workflow rules.</param>
        /// <exception cref="RuleValidationException"></exception>
        public void AddOrUpdateWorkflow(params Workflow[] workflows)
        {
            try
            {
                foreach (var workflow in workflows)
                {
                    var validator = new WorkflowsValidator();
                    validator.ValidateAndThrow(workflow);
                    _rulesCache.AddOrUpdateWorkflows(workflow.WorkflowName, workflow);
                }
            }
            catch (ValidationException ex)
            {
                throw new RuleValidationException(ex.Message, ex.Errors);
            }
        }

        /// <inheritdoc />
        public List<string> GetAllRegisteredWorkflowNames()
        {
            return _rulesCache.GetAllWorkflowNames();
        }

        /// <summary>
        /// Checks is workflow exist.
        /// </summary>
        /// <param name="workflowName">The workflow name.</param>
        /// <returns> <c>true</c> if contains the specified workflow name; otherwise, <c>false</c>.</returns>
        public bool ContainsWorkflow(string workflowName)
        {
            return _rulesCache.ContainsWorkflows(workflowName);
        }

        /// <summary>
        /// Clears the workflow.
        /// </summary>
        public void ClearWorkflows()
        {
            _rulesCache.Clear();
        }

        /// <summary>
        /// Removes the workflows.
        /// </summary>
        /// <param name="workflowNames">The workflow names.</param>
        public void RemoveWorkflow(params string[] workflowNames)
        {
            foreach (var workflowName in workflowNames)
            {
                _rulesCache.Remove(workflowName);
            }
        }

        /// <summary>
        /// This will validate workflow rules then call execute method
        /// </summary>
        /// <param name="workflowName">workflow name</param>
        /// <param name="ruleParams">The inputs.</param>
        /// <param name="cancellationToken">Observed between rules and before each action.</param>
        /// <returns>list of rule result set</returns>
        private List<RuleResultTree> ValidateWorkflowAndExecuteRule(string workflowName, RuleParameter[] ruleParams, CancellationToken cancellationToken = default)
        {
            List<RuleResultTree> result;

            var compiledWorkflow = RegisterRule(workflowName, ruleParams, allowAutoRegisterInputTypes: true);
            if (compiledWorkflow != null)
            {
                result = ExecuteAllRuleByWorkflow(compiledWorkflow, ruleParams, cancellationToken);
            }
            else
            {
                // if rules are not registered with Rules Engine
                throw new ArgumentException($"Rule config file is not present for the {workflowName} workflow");
            }
            return result;
        }

        /// <summary>
        /// Gets the compiled rules of the workflow's current version, and compiles them if they are not cached.
        /// </summary>
        /// <param name="workflowName">workflow name</param>
        /// <param name="ruleParams">The rule parameters.</param>
        /// <param name="allowAutoRegisterInputTypes">Whether the inputs were supplied by the host.</param>
        /// <returns>The compiled workflow, or <c>null</c> if the workflow does not exist. Use this object for the whole call
        /// instead of reading the cache again, because other calls can evict or replace the entry at any time.</returns>
        private CompiledWorkflow RegisterRule(string workflowName, RuleParameter[] ruleParams, bool allowAutoRegisterInputTypes)
        {
            var compiledRulesKey = GetCompiledRulesKey(workflowName, ruleParams, allowAutoRegisterInputTypes);
            return _rulesCache.TryGetCompiledWorkflow(compiledRulesKey, workflowName, out var compiledWorkflow)
                ? compiledWorkflow
                : CompileOnce(workflowName, compiledRulesKey, ruleParams, allowAutoRegisterInputTypes);
        }

        /// <summary>
        /// Compiles the workflow's current version, or waits for another call that is already doing that. Calls that need the
        /// same rules at the same time, typically right after start-up, share one compilation.
        /// </summary>
        /// <remarks>Separate from <see cref="RegisterRule"/> because the lambda would cost every call an allocation.</remarks>
        private CompiledWorkflow CompileOnce(string workflowName, string compiledRulesKey, RuleParameter[] ruleParams, bool allowAutoRegisterInputTypes)
        {
            var workflow = _rulesCache.GetWorkflow(workflowName, out var workflowVersion);
            if (workflow == null)
            {
                return null;
            }

            var ownCompilation = new Lazy<CompiledWorkflow>(() => {
                // Another call may have finished compiling since this one looked in the cache.
                if (!_rulesCache.TryGetCompiledWorkflow(compiledRulesKey, workflowName, out var compiledWorkflow))
                {
                    compiledWorkflow = CompileWorkflow(workflow, workflowName, workflowVersion, ruleParams, allowAutoRegisterInputTypes);
                    _rulesCache.AddOrUpdateCompiledWorkflow(compiledRulesKey, compiledWorkflow);
                }
                return compiledWorkflow;
            });

            // The version is part of the key so that a call made after AddOrUpdateWorkflow never joins a compilation of
            // the previous version.
            var compilationKey = (compiledRulesKey, workflowVersion);
            var compilation = _runningCompilations.GetOrAdd(compilationKey, ownCompilation);
            try
            {
                return compilation.Value;
            }
            catch (Exception) when (compilation != ownCompilation)
            {
                // That exception object goes to the call that started the compilation. Compile again so that this call
                // throws its own, because callers may add to Exception.Data.
                return ownCompilation.Value;
            }
            finally
            {
                if (compilation == ownCompilation)
                {
                    _runningCompilations.TryRemove(compilationKey, out _);
                }
            }
        }

        private CompiledWorkflow CompileWorkflow(Workflow workflow, string workflowName, long workflowVersion, RuleParameter[] ruleParams, bool allowAutoRegisterInputTypes)
        {
            var compiledRules = new Dictionary<string, (Rule rule, RuleFunc<RuleResultTree> evaluate)>();
            if (allowAutoRegisterInputTypes && _reSettings.AutoRegisterInputType)
            {
                var collector = new HashSet<Type>(_reSettings.CustomTypes.Safe());
                var originalCount = collector.Count;

                foreach (var rp in ruleParams)
                {
                    CollectAllElementTypes(rp.Type, collector);
                }

                // Only swap the array when new types were actually discovered. Reassigning it
                // unconditionally replaces the reference on every registration, which breaks the
                // ReferenceEquals-based cache in RuleExpressionParser and forces a fresh assembly
                // scan each time workflows are added. See #749.
                if (collector.Count != originalCount)
                {
                    _reSettings.CustomTypes = collector.ToArray();
                }
            }

            // Compile global params ONCE per workflow registration. The resulting delegate is
            // invoked once per ExecuteAllRulesAsync call (in ExecuteAllRuleByWorkflow) and its
            // results passed as extra RuleParameters to each rule. See #714.
            RuleExpressionParameter[] globalParamValues;
            try
            {
                globalParamValues = _ruleCompiler.GetRuleExpressionParameters(workflow.RuleExpressionType, workflow.GlobalParams, ruleParams);
            }
            catch (Exception ex)
            {
                // Mirror the legacy per-rule error reporting when global-param compilation fails.
                foreach (var rule in workflow.Rules.Where(c => c.Enabled))
                {
                    var msg = $"Error while compiling rule `{rule.RuleName}`: {ex.Message}";
                    compiledRules.Add(rule.RuleName, (rule, Helpers.ToRuleExceptionResult(_reSettings, rule, new RuleException(msg, ex))));
                }
                return new CompiledWorkflow(workflowName, workflowVersion, compiledRules, null);
            }

            var globalParamExp = new Lazy<RuleExpressionParameter[]>(() => globalParamValues);

            var globalParamsDelegate = globalParamValues.Length > 0
                ? _ruleCompiler.CompileScopedParams(workflow.RuleExpressionType, ruleParams, globalParamValues)
                : null;

            var enabledRules = workflow.Rules.Where(c => c.Enabled).ToArray();
            var compiledFuncs = new RuleFunc<RuleResultTree>[enabledRules.Length];

            // Parallel compilation helps only when:
            //   - the user opted in,
            //   - they're not also on UseFastExpressionCompiler (which regresses ~3× under
            //     parallel contention; FEC's internal locking serializes effort), and
            //   - there are enough rules to amortize Parallel.For's scheduling cost.
            var shouldParallelize = _reSettings.EnableParallelRuleCompilation
                                 && !_reSettings.UseFastExpressionCompiler
                                 && enabledRules.Length >= MinRulesForParallelCompilation;

            if (shouldParallelize)
            {
                try
                {
                    Parallel.For(0, enabledRules.Length, i => {
                        compiledFuncs[i] = CompileRule(enabledRules[i], workflow.RuleExpressionType, ruleParams, globalParamExp);
                    });
                }
                catch (AggregateException ae) when (ae.InnerExceptions.Count > 0)
                {
                    // Preserve the serial-compilation contract: the first rule that fails
                    // to compile surfaces its own exception, not an AggregateException.
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ae.InnerExceptions[0]).Throw();
                }
            }
            else
            {
                for (var i = 0; i < enabledRules.Length; i++)
                {
                    compiledFuncs[i] = CompileRule(enabledRules[i], workflow.RuleExpressionType, ruleParams, globalParamExp);
                }
            }
            for (var i = 0; i < enabledRules.Length; i++)
            {
                compiledRules.Add(enabledRules[i].RuleName, (enabledRules[i], compiledFuncs[i]));
            }
            return new CompiledWorkflow(workflowName, workflowVersion, compiledRules, globalParamsDelegate);
        }


        private RuleFunc<RuleResultTree> CompileRule(Rule rule, RuleExpressionType ruleExpressionType, RuleParameter[] ruleParams, Lazy<RuleExpressionParameter[]> scopedParams)
        {
            return _ruleCompiler.CompileRule(rule, ruleExpressionType, ruleParams, scopedParams);
        }

        private static void CollectAllElementTypes(Type t, ISet<Type> collector)
        {
            if (t == null || collector.Contains(t))
                return;

            collector.Add(t);

            if (t.IsGenericType)
            {
                foreach (var ga in t.GetGenericArguments())
                    CollectAllElementTypes(ga, collector);
            }

            if (t.IsArray)
            {
                CollectAllElementTypes(t.GetElementType(), collector);
            }

            if (Nullable.GetUnderlyingType(t) is Type underly && !collector.Contains(underly))
            {
                CollectAllElementTypes(underly, collector);
            }
        }

        /// <summary>
        /// This will execute the compiled rules 
        /// </summary>
        /// <param name="compiledWorkflow">The compiled workflow.</param>
        /// <param name="ruleParameters">The inputs.</param>
        /// <param name="cancellationToken">Observed between rules.</param>
        /// <returns>list of rule result set</returns>
        private List<RuleResultTree> ExecuteAllRuleByWorkflow(CompiledWorkflow compiledWorkflow, RuleParameter[] ruleParameters, CancellationToken cancellationToken = default)
        {
            var result = new List<RuleResultTree>(compiledWorkflow.Rules.Count);

            RuleParameter[] extendedRuleParameters;
            Exception globalEvaluationException = null;
            try
            {
                extendedRuleParameters = AppendGlobals(ruleParameters, compiledWorkflow.EvaluateGlobalParams);
            }
            catch (Exception ex)
            {
                globalEvaluationException = ex;
                extendedRuleParameters = ruleParameters;
            }

            // Only called because it throws when an injected workflow was removed or became circular after the rules
            // were compiled.
            _rulesCache.GetWorkflow(compiledWorkflow.WorkflowName);

            foreach (var (rule, evaluate) in compiledWorkflow.Rules.Values)
            {
                cancellationToken.ThrowIfCancellationRequested();
                RuleResultTree resultTree;
                if (globalEvaluationException != null)
                {
                    var msg = $"Error while executing scoped params for rule `{rule.RuleName}` - {globalEvaluationException.Message}";
                    var errFn = Helpers.ToRuleExceptionResult(_reSettings, rule, new RuleException(msg, globalEvaluationException));
                    resultTree = errFn(ruleParameters);
                }
                else
                {
                    resultTree = evaluate(extendedRuleParameters);
                }
                result.Add(resultTree);
            }

            FormatErrorMessages(result);
            return result;
        }

        private string GetCompiledRulesKey(string workflowName, RuleParameter[] ruleParams, bool allowAutoRegisterInputTypes)
        {
            var ruleParamsKey = string.Join("-", ruleParams.Select(c => $"{c.Name}_{c.Type?.FullName ?? c.Type?.Name}"));
            // A rule-triggered compile must not prevent a later host call from registering its own input types.
            var registrationMode = _reSettings.AutoRegisterInputType && allowAutoRegisterInputTypes ? "host:" : "no-registration:";
            return $"{registrationMode}{workflowName}-{ruleParamsKey}";
        }

        private IDictionary<string, Func<ActionBase>> GetDefaultActionRegistry()
        {
            return new Dictionary<string, Func<ActionBase>>{
                {"OutputExpression",() => new OutputExpressionAction(_ruleExpressionParser) },
                {"EvaluateRule", () => new EvaluateRuleAction(this,_ruleExpressionParser) }
            };
        }

        /// <summary>
        /// The result
        /// </summary>
        /// <param name="ruleResultList">The result.</param>
        /// <returns>Updated error message.</returns>
        private IEnumerable<RuleResultTree> FormatErrorMessages(IEnumerable<RuleResultTree> ruleResultList)
        {
            if (_reSettings.EnableFormattedErrorMessage)
            {
                FormatErrorMessages(ruleResultList, new ErrorMessageFormatter());
            }
            return ruleResultList;
        }

        private static void FormatErrorMessages(IEnumerable<RuleResultTree> ruleResultList, ErrorMessageFormatter formatter)
        {
            if (ruleResultList != null)
            {
                foreach (var ruleResult in ruleResultList)
                {
                    if (ruleResult?.ChildResults != null)
                    {
                        FormatErrorMessages(ruleResult.ChildResults, formatter);
                    }

                    if (ruleResult == null || ruleResult.IsSuccess)
                    {
                        continue;
                    }

                    var errorMessage = ruleResult.Rule?.ErrorMessage;
                    if (string.IsNullOrWhiteSpace(ruleResult.ExceptionMessage) && errorMessage != null)
                    {
                        ruleResult.ExceptionMessage = formatter.Format(errorMessage, ruleResult);
                    }
                }
            }
        }
        #endregion
    }
}
