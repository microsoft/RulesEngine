// Copyright (c) Microsoft Corporation.
//  Licensed under the MIT License.

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace RulesEngine.Models
{
    /// <summary>
    /// The outcome of running one rule's action with <c>ExecuteActionWorkflowAsync</c>.
    /// </summary>
    [ExcludeFromCodeCoverage]
    public class ActionRuleResult : ActionResult
    {
        /// <summary>
        /// Gets or sets the results of the evaluated rule, including the rules evaluated by chained <c>EvaluateRule</c> actions.
        /// </summary>
        public List<RuleResultTree> Results { get; set; }
    }
}
