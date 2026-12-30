// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.HelperFunctions;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;

namespace RulesEngine.Models
{
    /// <summary>
    /// Rule result class with child result heirarchy
    /// </summary>
    [ExcludeFromCodeCoverage]
    public class RuleResultTree
    {
        private Dictionary<string, object> _inputs;

        // What _inputs is built from. Null once it is built, or a kept result would still hold inputs that were removed from it.
        private RuleParameter[] _ruleParameters;

        /// <summary>
        /// Gets or sets the rule.
        /// </summary>
        /// <value>
        /// The rule.
        /// </value>
        public Rule Rule { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether this instance is success.
        /// </summary>
        /// <value>
        ///   <c>true</c> if this instance is success; otherwise, <c>false</c>.
        /// </value>
        public bool IsSuccess { get; set; }

        /// <summary>
        /// Gets or sets the child result.
        /// </summary>
        /// <value>
        /// The child result.
        /// </value>
        public IEnumerable<RuleResultTree> ChildResults { get; set; }

        /// <summary>
        /// Gets or sets the input object
        /// </summary>
        public Dictionary<string, object> Inputs
        {
            get
            {
                // Threads that get here at the same time must return the same dictionary. _inputs is set before
                // _ruleParameters is cleared, so a thread that finds no parameters finds the dictionary.
                var ruleParameters = Volatile.Read(ref _ruleParameters);
                if (ruleParameters != null)
                {
                    Interlocked.CompareExchange(ref _inputs, Helpers.ToInputDictionary(ruleParameters), null);
                    Volatile.Write(ref _ruleParameters, null);
                }
                return _inputs;
            }
            set
            {
                _ruleParameters = null;
                _inputs = value;
            }
        }

        /// <summary>
        /// Sets the parameters that <see cref="Inputs"/> is built from when it is first read. Most results are only asked
        /// for their outcome, and a dictionary per rule is the largest cost of evaluating a compiled rule.
        /// </summary>
        /// <param name="ruleParameters">The parameters. Their names must be unique.</param>
        internal void SetInputs(RuleParameter[] ruleParameters)
        {
            _inputs = null;
            _ruleParameters = ruleParameters;
        }

        /// <summary>
        /// Gets the value of one input without building <see cref="Inputs"/>.
        /// </summary>
        /// <param name="name">The name of the input.</param>
        /// <param name="value">The value, or <c>null</c> when there is no such input.</param>
        /// <returns><c>true</c> if the input exists; otherwise, <c>false</c>.</returns>
        internal bool TryGetInput(string name, out object value)
        {
            var ruleParameters = Volatile.Read(ref _ruleParameters);
            if (ruleParameters != null)
            {
                foreach (var ruleParameter in ruleParameters)
                {
                    if (string.Equals(ruleParameter.Name, name))
                    {
                        value = ruleParameter.Value;
                        return true;
                    }
                }
            }
            else if (_inputs != null)
            {
                return _inputs.TryGetValue(name, out value);
            }
            value = null;
            return false;
        }

        /// <summary>
        /// Gets or sets the outcome of the rule's action, when one ran.
        /// </summary>
        public ActionResult ActionResult { get; set; }

        /// <summary>
        /// Gets the exception message in case an error is thrown during rules calculation.
        /// </summary>
        public string ExceptionMessage { get; set; }

    }

    /// <summary>
    /// This class will hold the error messages
    /// </summary>
    [ExcludeFromCodeCoverage]
    public class RuleResultMessage
    {
        /// <summary>
        /// Constructor will initialize the List 
        /// </summary>
        public RuleResultMessage()
        {
            ErrorMessages = new List<string>();
            WarningMessages = new List<string>();
        }

        /// <summary>
        /// This will hold the list of error messages
        /// </summary>
        public List<string> ErrorMessages { get; set; }

        /// <summary>
        /// This will hold the list of warning messages
        /// </summary>
        public List<string> WarningMessages { get; set; }
    }
}
