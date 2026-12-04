// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Text;

namespace RulesEngine.Exceptions
{
    /// <summary>
    /// The exception thrown, when <see cref="global::RulesEngine.Models.ReSettings.EnableExceptionAsErrorMessage"/> is <c>false</c>,
    /// for a rule that cannot be parsed, compiled or run. <c>Data["RuleName"]</c> and <c>Data["Expression"]</c> identify the rule.
    /// </summary>
    public class RuleException : Exception
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="RuleException"/> class.
        /// </summary>
        /// <param name="message">The error message.</param>
        public RuleException(string message) : base(message)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="RuleException"/> class.
        /// </summary>
        /// <param name="message">The error message.</param>
        /// <param name="innerException">The exception that caused this one.</param>
        public RuleException(string message, Exception innerException) : base(message, innerException)
        {
        }
    }
}
