// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.Exceptions;
using RulesEngine.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace RulesEngine.HelperFunctions
{
    /// <summary>
    /// Helpers
    /// </summary>
    internal static class Helpers
    {
        /// <summary>
        /// Creates the delegate that evaluates a rule and builds its result.
        /// </summary>
        /// <param name="reSettings">The engine settings.</param>
        /// <param name="rule">The rule.</param>
        /// <param name="childRuleResults">The results of the child rules, or <c>null</c>.</param>
        /// <param name="isSuccessFunc">Evaluates the rule for the values of its inputs.</param>
        /// <param name="exceptionMessage">The message of a rule that is already known to fail.</param>
        /// <param name="hasUniqueInputNames">Whether the inputs are known to have unique names (see <see cref="HasUniqueNames"/>).
        /// Otherwise a repeated name fails the rule each time it is evaluated.</param>
        /// <returns>The delegate.</returns>
        internal static RuleFunc<RuleResultTree> ToResultTree(ReSettings reSettings, Rule rule, IEnumerable<RuleResultTree> childRuleResults, Func<object[], bool> isSuccessFunc, string exceptionMessage = "", bool hasUniqueInputNames = false)
        {
            return (inputs) => {
                var isSuccess = false;
                Dictionary<string, object> inputsDict = null;
                string finalMessage = exceptionMessage;
                try
                {
                    if (!hasUniqueInputNames)
                    {
                        inputsDict = ToInputDictionary(inputs);
                    }
                    isSuccess = isSuccessFunc(GetValues(inputs));
                }
                catch (Exception ex)
                {
                    finalMessage = GetExceptionMessage($"Error while executing rule : {rule?.RuleName} - {ex.Message}", reSettings);
                    HandleRuleException(new RuleException(exceptionMessage,ex), rule, reSettings);
                    isSuccess = false;
                }

                var result = new RuleResultTree {
                    Rule = rule,
                    IsSuccess = isSuccess,
                    ChildResults = childRuleResults,
                    ExceptionMessage = finalMessage
                };
                if (hasUniqueInputNames)
                {
                    result.SetInputs(inputs);
                }
                else
                {
                    result.Inputs = inputsDict ?? new Dictionary<string, object>();
                }
                return result;
            };
        }

        internal static object[] GetValues(RuleParameter[] ruleParameters)
        {
            var values = new object[ruleParameters.Length];
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = ruleParameters[i].Value;
            }
            return values;
        }

        internal static Dictionary<string, object> ToInputDictionary(RuleParameter[] ruleParameters)
        {
            return ruleParameters.ToDictionary(c => c.Name, c => c.Value);
        }

        /// <summary>
        /// Checks that <see cref="ToInputDictionary"/> can't fail. The names are part of the key that compiled rules are
        /// cached by, so checking them once when a rule is compiled is enough.
        /// </summary>
        internal static bool HasUniqueNames(RuleParameter[] ruleParameters)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            return ruleParameters.All(c => c.Name != null && names.Add(c.Name));
        }

        internal static RuleFunc<RuleResultTree> ToRuleExceptionResult(ReSettings reSettings, Rule rule,Exception ex)
        {
            HandleRuleException(ex, rule, reSettings);
            return ToResultTree(reSettings, rule, null, (args) => false, ex.Message);
        }

        internal static void HandleRuleException(Exception ex, Rule rule, ReSettings reSettings)
        {
            ex.Data.Add(nameof(rule.RuleName), rule.RuleName);
            ex.Data.Add(nameof(rule.Expression), rule.Expression);

            if (!reSettings.EnableExceptionAsErrorMessage)
            {
                throw ex;
            }
        }

        /// <summary>
        /// Returns the message to store for a rule error: empty when <see cref="ReSettings.IgnoreException"/> is set.
        /// </summary>
        /// <param name="message">The message.</param>
        /// <param name="reSettings">The engine settings.</param>
        /// <returns>The message, or an empty string.</returns>
        internal static string GetExceptionMessage(string message,ReSettings reSettings)
        {
            return reSettings.IgnoreException ? "" : message;
        }
    }
}
