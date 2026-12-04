// Copyright (c) Microsoft Corporation.
//  Licensed under the MIT License.

using RulesEngine.Models;
using System;
using System.Collections.Generic;

namespace RulesEngine.Actions
{
    using System.Text.Json;

    /// <summary>
    /// Gives an action access to the values from the <c>Context</c> of the rule's action and to the result of the
    /// rule that triggered it. Context names are not case-sensitive.
    /// </summary>
    public class ActionContext
    {
        private readonly IDictionary<string, string> _context;
        private readonly RuleResultTree _parentResult;

        /// <summary>
        /// Initializes a new instance of the <see cref="ActionContext"/> class.
        /// </summary>
        /// <param name="context">The context values. Strings and <c>JsonElement</c> values are kept as text; other values are serialized to JSON. May be <c>null</c>.</param>
        /// <param name="parentResult">The result of the rule that triggered the action.</param>
        public ActionContext(IDictionary<string, object> context, RuleResultTree parentResult)
        {
            _context = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (context != null)
            {
                foreach (var kv in context)
                {
                    string key = kv.Key;
                    string value;
                    if (kv.Value == null)
                    {
                        value = null;
                    }
                    else
                    {
                        switch (kv.Value.GetType().Name)
                        {
                            case "String":
                            case "JsonElement":
                                value = kv.Value.ToString();
                                break;
                            default:
                                value = JsonSerializer.Serialize(kv.Value);
                                break;
                        }
                    }
                    _context.Add(key, value);
                }
            }
            _parentResult = parentResult;
        }

        /// <summary>
        /// Gets the result of the rule that triggered the action.
        /// </summary>
        /// <returns>The parent rule result.</returns>
        public RuleResultTree GetParentRuleResult()
        {
            return _parentResult;
        }

        /// <summary>
        /// Tries to read a context value and convert it to <typeparamref name="T"/>.
        /// </summary>
        /// <typeparam name="T">The type to convert the value to.</typeparam>
        /// <param name="name">The name of the context value.</param>
        /// <param name="output">The converted value, or the default value of <typeparamref name="T"/> when it is missing or cannot be converted.</param>
        /// <returns><c>true</c> when the value exists and could be converted; otherwise <c>false</c>.</returns>
        public bool TryGetContext<T>(string name,out T output)
        {
            try
            {
                //key not found return
                //Returning a KeyNotFoundException has a significant impact on performance.
                if (!_context.ContainsKey(name))
                {
                    output = default(T);
                    return false;
                }
                output =  GetContext<T>(name);
                return true;
            }
            catch(ArgumentException)
            {
                output = default(T);
                return false;
            }
        }

        /// <summary>
        /// Reads a context value and converts it to <typeparamref name="T"/>. A string is returned as is; any other
        /// type is deserialized from JSON.
        /// </summary>
        /// <typeparam name="T">The type to convert the value to.</typeparam>
        /// <param name="name">The name of the context value.</param>
        /// <returns>The converted value.</returns>
        /// <exception cref="ArgumentException">The name was not found, or the value cannot be converted to <typeparamref name="T"/>.</exception>
        public T GetContext<T>(string name)
        {
            try
            {
                if (typeof(T) == typeof(string))
                {
                    return (T)Convert.ChangeType(_context[name], typeof(T));
                }
                return JsonSerializer.Deserialize<T>(_context[name]);
            }
            catch (KeyNotFoundException)
            {
                throw new ArgumentException($"Argument `{name}` was not found in the action context");
            }
            catch (JsonException)
            {
                throw new ArgumentException($"Failed to convert argument `{name}` to type `{typeof(T).Name}` in the action context");
            }
        }
    }
}
