// Copyright (c) Microsoft Corporation.
//  Licensed under the MIT License.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;

namespace RulesEngine.Models
{
    /// <summary>
    /// CompiledParam class.
    /// </summary>
    [ExcludeFromCodeCoverage]
    public class RuleExpressionParameter
    {
        /// <summary>
        /// Gets or sets the parameter that holds the value of the scoped parameter.
        /// </summary>
        public ParameterExpression ParameterExpression { get; set; }

        /// <summary>
        /// Gets or sets the expression that computes the value.
        /// </summary>
        public Expression ValueExpression { get; set; }

        /// <summary>
        /// Gets or sets the text that <see cref="ValueExpression"/> was parsed from. It identifies the value in cache keys.
        /// </summary>
        internal string SourceExpression { get; set; }

    }
}
