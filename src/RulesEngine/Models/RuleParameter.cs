// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.HelperFunctions;
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Threading;

namespace RulesEngine.Models
{
    /// <summary>
    /// A named input of a rule evaluation. Expressions refer to the input by <see cref="Name"/>.
    /// </summary>
    [ExcludeFromCodeCoverage]
    public class RuleParameter
    {
        private ParameterExpression _parameterExpression;

        /// <summary>
        /// Initializes a new instance of the <see cref="RuleParameter"/> class. The type of the parameter is the runtime
        /// type of <paramref name="value"/>, or <c>object</c> when it is <c>null</c>.
        /// </summary>
        /// <param name="name">The name expressions use to refer to the input.</param>
        /// <param name="value">The value. An <c>ExpandoObject</c> or dictionary is converted to a typed object (see <see cref="Utils.GetTypedObject(object)"/>).</param>
        public RuleParameter(string name, object value)
        {
            Value = Utils.GetTypedObject(value);
            Init(name, Value?.GetType());
        }

       
        internal RuleParameter(string name, Type type,object value = null)
        {
            Value = Utils.GetTypedObject(value);
            Init(name, type);
        }

        /// <summary>
        /// Gets the type that expressions are compiled against.
        /// </summary>
        public Type Type { get; private set; }

        /// <summary>
        /// Gets the name expressions use to refer to the input.
        /// </summary>
        public string Name { get; private set; }

        /// <summary>
        /// Gets the value of the input, converted to a typed object when it was dynamic.
        /// </summary>
        public object Value { get; private set; }

        /// <summary>
        /// Gets the expression parameter that represents this input in compiled expressions.
        /// </summary>
        public ParameterExpression ParameterExpression
        {
            get
            {
                // Created on first use: compiling a rule needs it, but a RuleParameter is also created for every input and
                // scoped param of every call. Rules that compile in parallel must all get the same instance.
                if (_parameterExpression == null)
                {
                    Interlocked.CompareExchange(ref _parameterExpression, Expression.Parameter(Type, Name), null);
                }
                return _parameterExpression;
            }
        }

        private void Init(string name, Type type)
        {
            Name = name;
            Type = type ?? typeof(object);
        }

        /// <summary>
        /// Creates a parameter that has a type but no value, for compiling expressions.
        /// </summary>
        /// <param name="name">The name of the input.</param>
        /// <param name="type">The type of the input.</param>
        /// <returns>The parameter.</returns>
        public static RuleParameter Create(string name, Type type)
        {
            var ruleParameter = new RuleParameter(name, type);
            // Rejects a type that expressions can't use (for example void) here instead of when a rule is compiled.
            _ = ruleParameter.ParameterExpression;
            return ruleParameter;
        }
      
        /// <summary>
        /// Creates a parameter from a value. Unlike the constructor it keeps the declared type <typeparamref name="T"/>
        /// when <paramref name="value"/> is <c>null</c>, so expressions can still be compiled.
        /// </summary>
        /// <typeparam name="T">The declared type of the input.</typeparam>
        /// <param name="name">The name of the input.</param>
        /// <param name="value">The value, which may be <c>null</c>.</param>
        /// <returns>The parameter.</returns>
        public static RuleParameter Create<T>(string name, T value)
        {
            var typedValue = Utils.GetTypedObject(value);
            var type = typedValue?.GetType() ?? typeof(T);
            return new RuleParameter(name, type, typedValue);
        }


    }
}
