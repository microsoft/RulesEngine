// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Text;

namespace RulesEngine.Exceptions
{
    /// <summary>
    /// The exception thrown when a rule expression cannot be parsed. The expression is available in <c>Data["Expression"]</c>.
    /// </summary>
    public class ExpressionParserException: Exception
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ExpressionParserException"/> class.
        /// </summary>
        /// <param name="message">The parser's error message.</param>
        /// <param name="expression">The expression that could not be parsed.</param>
        public ExpressionParserException(string message, string expression) : base(message)
        {
            Data.Add("Expression", expression);
        }
    }
}
