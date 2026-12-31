// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.Models;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace RulesEngine.HelperFunctions
{
    /// <summary>
    /// Replaces the <c>$(name)</c> and <c>$(name.path)</c> placeholders in the error messages of failed rules.
    /// Use one instance per engine call: it serializes an input once, however many failed rules refer to it.
    /// </summary>
    internal sealed class ErrorMessageFormatter
    {
        private const string PlaceholderStart = "$(";

        private static readonly JsonSerializerOptions SerializerOptions = new JsonSerializerOptions {
            ReferenceHandler = ReferenceHandler.IgnoreCycles
        };

        private Dictionary<object, SerializedInput> _serializedInputs;

        /// <summary>
        /// Formats the error message of a failed rule.
        /// </summary>
        /// <param name="errorMessage">The message with placeholders.</param>
        /// <param name="ruleResult">The result that holds the inputs.</param>
        /// <returns>The message. A placeholder without a value is left as it is.</returns>
        internal string Format(string errorMessage, RuleResultTree ruleResult)
        {
            var template = errorMessage;
            var start = template.IndexOf(PlaceholderStart, StringComparison.Ordinal);
            while (start >= 0)
            {
                var end = template.IndexOf(')', start);
                if (end < 0)
                {
                    break;
                }

                var next = end + 1;
                var placeholder = template.Substring(start, next - start);
                if (placeholder.IndexOf('\n') >= 0)
                {
                    // A placeholder can't span lines, but another one can start before the parenthesis.
                    next = start + PlaceholderStart.Length;
                }
                else
                {
                    var value = Resolve(placeholder.Substring(PlaceholderStart.Length, placeholder.Length - PlaceholderStart.Length - 1), ruleResult);
                    if (value != null)
                    {
                        errorMessage = errorMessage.Replace(placeholder, value);
                    }
                }
                start = template.IndexOf(PlaceholderStart, next, StringComparison.Ordinal);
            }
            return errorMessage;
        }

        private string Resolve(string path, RuleResultTree ruleResult)
        {
            var dot = path.IndexOf('.');
            if (!ruleResult.TryGetInput(dot < 0 ? path : path.Substring(0, dot), out var input) || input == null)
            {
                return null;
            }

            var serialized = Serialize(input);
            return dot < 0 ? serialized.Json : serialized.GetValue(path.Substring(dot + 1));
        }

        private SerializedInput Serialize(object input)
        {
            _serializedInputs ??= new Dictionary<object, SerializedInput>(InstanceComparer.Instance);
            if (!_serializedInputs.TryGetValue(input, out var serialized))
            {
                serialized = new SerializedInput(JsonSerializer.Serialize(input, SerializerOptions));
                _serializedInputs.Add(input, serialized);
            }
            return serialized;
        }

        private sealed class SerializedInput
        {
            private readonly Dictionary<string, string> _values = new Dictionary<string, string>();
            private JsonNode _node;

            internal SerializedInput(string json)
            {
                Json = json;
            }

            internal string Json { get; }

            /// <summary>
            /// Gets the value at a dotted path of any depth (see #696), or <c>null</c> when there is none.
            /// </summary>
            internal string GetValue(string path)
            {
                if (!_values.TryGetValue(path, out var value))
                {
                    value = ReadValue(path);
                    _values.Add(path, value);
                }
                return value;
            }

            private string ReadValue(string path)
            {
                var current = _node ??= JsonNode.Parse(Json);
                foreach (var segment in path.Split('.'))
                {
                    if (!(current is JsonObject jObj && jObj.TryGetPropertyValue(segment, out current)))
                    {
                        return null;
                    }
                }

                // JsonValue (leaf scalar) should render without quotes; objects/arrays render as JSON.
                return current is JsonValue v && v.TryGetValue<string>(out var stringValue)
                    ? stringValue
                    : current?.ToString();
            }
        }

        // Inputs can override Equals, so two different ones could be equal. ReferenceEqualityComparer needs .NET 5.
        private sealed class InstanceComparer : IEqualityComparer<object>
        {
            internal static readonly InstanceComparer Instance = new InstanceComparer();

            bool IEqualityComparer<object>.Equals(object x, object y) => ReferenceEquals(x, y);

            int IEqualityComparer<object>.GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
        }
    }
}
