// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace RulesEngine.Models
{
    /// <summary>
    /// The former name of <see cref="Workflow"/>.
    /// </summary>
    [Obsolete("WorkflowRules class is deprecated. Use Workflow class instead.")]
    [ExcludeFromCodeCoverage]
    public class WorkflowRules : Workflow {
    }

    /// <summary>
    /// Workflow rules class for deserialization  the json config file
    /// </summary>
    [ExcludeFromCodeCoverage]
    public class Workflow
    {
        /// <summary>
        /// Gets the workflow name.
        /// </summary>
        public string WorkflowName { get; set; }

        /// <summary>Gets or sets the workflow rules to inject.</summary>
        /// <value>The workflow rules to inject.</value>
        [Obsolete("WorkflowRulesToInject is deprecated. Use WorkflowsToInject instead.")]
        public IEnumerable<string> WorkflowRulesToInject {
          set { WorkflowsToInject = value; }
        }
        /// <summary>
        /// Gets or sets the names of other registered workflows whose rules are added to this workflow when it is compiled.
        /// Only rules are injected, not global parameters. A circular reference throws <see cref="InvalidOperationException"/>.
        /// </summary>
        public IEnumerable<string> WorkflowsToInject { get; set; }

        /// <summary>
        /// Gets or sets how the rules' expressions are interpreted. <see cref="RuleExpressionType.LambdaExpression"/> is the only value.
        /// </summary>
        public RuleExpressionType RuleExpressionType { get; set; } = RuleExpressionType.LambdaExpression;

        /// <summary>
        /// Gets or Sets the global params which will be applicable to all rules
        /// </summary>
        public IEnumerable<ScopedParam> GlobalParams { get; set; }

        /// <summary>
        /// list of rules.
        /// </summary>
        public IEnumerable<Rule> Rules { get; set; }
    }
}
