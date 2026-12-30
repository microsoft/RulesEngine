// Copyright (c) Microsoft Corporation.
//  Licensed under the MIT License.

using RulesEngine.ExpressionBuilders;
using RulesEngine.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace RulesEngine.Actions
{
    /// <summary>
    /// The built-in <c>EvaluateRule</c> action. Runs another rule (and that rule's action) and returns its output.
    /// The context needs <c>workflowName</c> and <c>ruleName</c>, and accepts <c>inputFilter</c> and <c>additionalInputs</c>.
    /// </summary>
    public class EvaluateRuleAction : ActionBase
    {
        private readonly RulesEngine _ruleEngine;
        private readonly RuleExpressionParser _ruleExpressionParser;

        /// <summary>
        /// Initializes a new instance of the <see cref="EvaluateRuleAction"/> class.
        /// </summary>
        /// <param name="ruleEngine">The engine that runs the target rule.</param>
        /// <param name="ruleExpressionParser">The parser that evaluates <c>additionalInputs</c> expressions.</param>
        public EvaluateRuleAction(RulesEngine ruleEngine, RuleExpressionParser ruleExpressionParser)
        {
            _ruleEngine = ruleEngine;
            _ruleExpressionParser = ruleExpressionParser;
        }

        internal async override ValueTask<ActionRuleResult> ExecuteAndReturnResultAsync(ActionContext context, RuleParameter[] ruleParameters, bool includeRuleResults = false)
        {
            var innerResult = await base.ExecuteAndReturnResultAsync(context, ruleParameters, includeRuleResults);
            var output = innerResult.Output as ActionRuleResult;
            List<RuleResultTree> resultList = null;
            if (includeRuleResults)
            {
                resultList = new List<RuleResultTree>(output?.Results ?? new List<RuleResultTree>() { });
                resultList.AddRange(innerResult.Results);
            }
            return new ActionRuleResult {
                Output = output?.Output,
                Exception = innerResult.Exception,
                Results = resultList
            };
        }

        /// <inheritdoc />
        public async override ValueTask<object> Run(ActionContext context, RuleParameter[] ruleParameters)
        {
            var workflowName = context.GetContext<string>("workflowName");
            var ruleName = context.GetContext<string>("ruleName");
            var filteredRuleParameters = new List<RuleParameter>(ruleParameters);
            if(context.TryGetContext<List<string>>("inputFilter",out var inputFilter))
            {
                filteredRuleParameters = ruleParameters.Where(c => inputFilter.Contains(c.Name)).ToList();
            }
            // The forwarded inputs include the source rule's evaluated GlobalParams. The target workflow
            // evaluates its own globals again, so a same-named forwarded value would be defined twice (#626).
            var targetGlobals = _ruleEngine.GetEvaluatedGlobalParamNames(workflowName);
            filteredRuleParameters.RemoveAll(c => targetGlobals.Contains(c.Name));
            if (context.TryGetContext<List<ScopedParam>>("additionalInputs", out var additionalInputs))
            {
                foreach(var additionalInput in additionalInputs)
                {
                    dynamic value = _ruleExpressionParser.Evaluate<object>(additionalInput.Expression, ruleParameters);
                    filteredRuleParameters.Add(new RuleParameter(additionalInput.Name, value));
                    
                }
            }
   
            var ruleResult = await _ruleEngine.ExecuteActionWorkflowInternalAsync(
                workflowName, ruleName, filteredRuleParameters.ToArray(), allowAutoRegisterInputTypes: false);
            return ruleResult;
        }
    }
}
