// Copyright (c) Microsoft Corporation.
//  Licensed under the MIT License.

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace RulesEngine.Models
{
    /// <summary>
    /// Describes an action to run: its name and the values passed to it.
    /// </summary>
    [ExcludeFromCodeCoverage]
    public class ActionInfo
    {
        /// <summary>
        /// Gets or sets the name of the action. It is not case-sensitive. Built-in actions are <c>OutputExpression</c> and
        /// <c>EvaluateRule</c>; custom actions are registered in <see cref="ReSettings.CustomActions"/>.
        /// </summary>
        public string Name { get; set; }

        /// <summary>
        /// Gets or sets the values passed to the action. The action reads them through <c>ActionContext</c>.
        /// </summary>
        public Dictionary<string, object> Context { get; set; }
    }
}
