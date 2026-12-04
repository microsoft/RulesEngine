// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

namespace RulesEngine.Models
{
    /// <summary>
    /// This is rule expression type which will use in rule config files 
    /// </summary>
    public enum RuleExpressionType
    {
        /// <summary>
        /// The expression is a C# lambda-style expression, parsed by System.Linq.Dynamic.Core. This is the only supported type.
        /// </summary>
        LambdaExpression = 0
    }
}
