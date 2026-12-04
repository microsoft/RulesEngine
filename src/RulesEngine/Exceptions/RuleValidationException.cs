// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using FluentValidation;
using FluentValidation.Results;
using System.Collections.Generic;

namespace RulesEngine.Exceptions
{
    /// <summary>
    /// The exception thrown when a workflow or rule fails validation in <c>AddWorkflow</c> or <c>AddOrUpdateWorkflow</c>.
    /// The individual failures are in <see cref="FluentValidation.ValidationException.Errors"/>.
    /// </summary>
    public class RuleValidationException : ValidationException
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="RuleValidationException"/> class.
        /// </summary>
        /// <param name="message">The error message.</param>
        /// <param name="errors">The validation failures.</param>
        public RuleValidationException(string message, IEnumerable<ValidationFailure> errors) : base(message, errors)
        {
        }
    }
}
