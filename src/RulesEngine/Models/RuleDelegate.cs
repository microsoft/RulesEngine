// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

namespace RulesEngine.Models
{
    /// <summary>
    /// A compiled rule: a delegate that evaluates the rule for the given inputs and returns its result.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="ruleParameters">The inputs, including global parameters.</param>
    /// <returns>The result of the rule.</returns>
    public delegate T RuleFunc<T>(params RuleParameter[] ruleParameters);
}
