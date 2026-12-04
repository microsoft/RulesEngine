// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Text;

namespace RulesEngine.Exceptions
{
    /// <summary>
    /// An exception that identifies the scoped parameter (global or local) that caused an error in <c>Data["ScopedParamName"]</c>.
    /// </summary>
    public class ScopedParamException: Exception
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ScopedParamException"/> class.
        /// </summary>
        /// <param name="message">The error message.</param>
        /// <param name="innerException">The exception that caused this one.</param>
        /// <param name="scopedParamName">The name of the scoped parameter.</param>
        public ScopedParamException(string message, Exception innerException, string scopedParamName): base(message,innerException)
        {
            Data.Add("ScopedParamName", scopedParamName);
        }
    }
}
