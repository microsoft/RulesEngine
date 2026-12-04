// Copyright (c) Microsoft Corporation.
//  Licensed under the MIT License.

using RulesEngine.Models;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace RulesEngine.Actions
{
    /// <summary>
    /// Base class for actions that run after a rule has been evaluated. Derive from it, register a factory in
    /// <see cref="global::RulesEngine.Models.ReSettings.CustomActions"/> and refer to it by name in a rule's actions.
    /// </summary>
    public abstract class ActionBase
    {
        internal async virtual ValueTask<ActionRuleResult> ExecuteAndReturnResultAsync(ActionContext context, RuleParameter[] ruleParameters, bool includeRuleResults = false)
        {
            var result = new ActionRuleResult();
            try
            {
                result.Output = await Run(context, ruleParameters);
            }
            catch (Exception ex)
            {
                result.Exception = new Exception($"Exception while executing {GetType().Name}: {ex.Message}", ex);
            }
            finally
            {
                if (includeRuleResults)
                {
                    result.Results = new List<RuleResultTree>()
                    {
                        context.GetParentRuleResult()
                    };
                }
            }
            return result;
        }
        /// <summary>
        /// Runs the action.
        /// </summary>
        /// <param name="context">The values from the action's <c>Context</c> in the rule, and the result of the rule that triggered the action.</param>
        /// <param name="ruleParameters">The inputs of the rule, including global and local parameters.</param>
        /// <returns>The output of the action, available as <see cref="global::RulesEngine.Models.ActionResult.Output"/>.</returns>
        public abstract ValueTask<object> Run(ActionContext context, RuleParameter[] ruleParameters);
    }
}
