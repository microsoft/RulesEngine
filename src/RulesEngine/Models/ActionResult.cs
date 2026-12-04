// Copyright (c) Microsoft Corporation.
//  Licensed under the MIT License.

using System;
using System.Diagnostics.CodeAnalysis;

namespace RulesEngine.Models
{
    /// <summary>
    /// The outcome of an action.
    /// </summary>
    [ExcludeFromCodeCoverage]
    public class ActionResult
    {
        /// <summary>
        /// Gets or sets the value returned by the action.
        /// </summary>
        public object Output { get; set; }

        /// <summary>
        /// Gets or sets the exception thrown by the action, if any.
        /// </summary>
        public Exception Exception { get; set; }
    }
}
