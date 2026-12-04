// Copyright (c) Microsoft Corporation.
//  Licensed under the MIT License.

using System;
using System.Diagnostics.CodeAnalysis;

namespace RulesEngine.Models
{
    /// <summary>
    /// The former name of <see cref="RuleActions"/>.
    /// </summary>
    [Obsolete("RuleAction class is deprecated. Use RuleActions class instead.")]
    [ExcludeFromCodeCoverage]
    public class RuleAction : RuleActions
    {
    }
  
    /// <summary>
    /// The actions of a rule.
    /// </summary>
    [ExcludeFromCodeCoverage]
    public class RuleActions
    {
        /// <summary>
        /// Gets or sets the action that runs when the rule succeeds.
        /// </summary>
        public ActionInfo OnSuccess { get; set; }

        /// <summary>
        /// Gets or sets the action that runs when the rule fails.
        /// </summary>
        public ActionInfo OnFailure { get; set; }
    }
}
