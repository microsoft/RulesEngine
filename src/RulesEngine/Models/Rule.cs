// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace RulesEngine.Models
{
    using System.Text.Json.Serialization;

    /// <summary>
    /// Rule class
    /// </summary>
    [ExcludeFromCodeCoverage]
    public class Rule
    {
        /// <summary>
        /// Rule name for the Rule
        /// </summary>
        public string RuleName { get; set; }
        /// <summary>	
        /// Gets or sets the custom property or tags of the rule.	
        /// </summary>	
        /// <value>	
        /// The properties of the rule.	
        /// </value>	
        public Dictionary<string, object> Properties { get; set; }
        /// <summary>
        /// Gets or sets the operator that combines the child rules of a nested rule: <c>And</c>, <c>AndAlso</c>, <c>Or</c>
        /// or <c>OrElse</c> (not case-sensitive). Leave it <c>null</c> for a rule that has an <see cref="Expression"/>.
        /// </summary>
        public string Operator { get; set; }

        /// <summary>
        /// Gets or sets the message copied to <see cref="RuleResultTree.ExceptionMessage"/> when the rule fails. It can contain
        /// <c>$(name)</c> and <c>$(name.path)</c> placeholders that are replaced with values from the inputs.
        /// </summary>
        public string ErrorMessage { get; set; }

        /// <summary>
        /// Gets or sets whether the rule is enabled.
        /// </summary>
        public bool Enabled { get; set; } = true;

        /// <summary>
        /// Gets or sets how the expression is interpreted. <see cref="RuleExpressionType.LambdaExpression"/> is the only value.
        /// </summary>
        [JsonConverter(typeof(JsonStringEnumConverter<RuleExpressionType>))]
        public RuleExpressionType RuleExpressionType { get; set; } = RuleExpressionType.LambdaExpression;

        /// <summary>
        /// Gets or sets the names of workflows to inject. This property is validated but not used when the rule is evaluated;
        /// to reuse rules of other workflows use <see cref="Workflow.WorkflowsToInject"/>.
        /// </summary>
        public IEnumerable<string> WorkflowsToInject { get; set; }

        /// <summary>
        /// Gets or sets the child rules of a nested rule. Use together with <see cref="Operator"/>.
        /// </summary>
        public IEnumerable<Rule> Rules { get; set; }

        /// <summary>
        /// Gets or sets the named expressions that are available to this rule and its child rules.
        /// Names must be unique within the rule.
        /// </summary>
        public IEnumerable<ScopedParam> LocalParams { get; set; }

        /// <summary>
        /// Gets or sets the expression of a leaf rule. It must evaluate to <c>bool</c>.
        /// </summary>
        public string Expression { get; set; }

        /// <summary>
        /// Gets or sets the actions to run after the rule is evaluated.
        /// </summary>
        public RuleActions Actions { get; set; }

        /// <summary>
        /// Gets or sets the value passed to the <c>OnSuccess</c> callback of the result extensions. When <c>null</c> the rule name is used.
        /// </summary>
        public string SuccessEvent { get; set; }

    }
}
