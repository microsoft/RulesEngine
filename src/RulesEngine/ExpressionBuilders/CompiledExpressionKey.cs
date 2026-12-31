// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.Models;
using System;

namespace RulesEngine.ExpressionBuilders
{
    /// <summary>
    /// The key of a compiled delegate in the cache of <see cref="RuleExpressionParser"/>. The cache keeps a key for every
    /// expression and type names can be very long, so a key refers to the strings instead of joining them into a new one.
    /// </summary>
    internal sealed class CompiledExpressionKey : IEquatable<CompiledExpressionKey>
    {
        private const int PartsPerItem = 4;

        private readonly int _customTypesVersion;
        private readonly int _hashCode;
        // Four strings for each item: its name, the full name of its type, the assembly of its type and its source text.
        // The first item is the expression with its return type. Then come the inputs, which have no source text, and the
        // scoped params, which always have one. The runtime caches the names of a type until a garbage collection, so keys that
        // are created close together share them. The type itself is not in the key, because a key can outlive its delegate and
        // would keep the assembly of the type loaded.
        private readonly string[] _parts;

        private CompiledExpressionKey(int customTypesVersion, string expression, Type returnType, RuleParameter[] ruleParams, RuleExpressionParameter[] scopedParams)
        {
            var inputCount = ruleParams?.Length ?? 0;
            _customTypesVersion = customTypesVersion;
            _parts = new string[PartsPerItem * (1 + inputCount + scopedParams.Length)];

            _hashCode = SetItem(0, null, returnType, expression, customTypesVersion);
            for (var i = 0; i < inputCount; i++)
            {
                _hashCode = SetItem(1 + i, ruleParams[i]?.Name, ruleParams[i]?.Type, null, _hashCode);
            }
            for (var i = 0; i < scopedParams.Length; i++)
            {
                // Expression.ToString() would be ambiguous: it leaves out the declaring type of a static method, the type of
                // a constant and the escaping of quotes, among others.
                var param = scopedParams[i].ParameterExpression;
                _hashCode = SetItem(1 + inputCount + i, param.Name, param.Type, scopedParams[i].SourceExpression, _hashCode);
            }
        }

        // Returns the hash code of all items up to this one.
        private int SetItem(int item, string name, Type type, string source, int hashCode)
        {
            _parts[PartsPerItem * item] = name;
            _parts[PartsPerItem * item + 1] = type?.FullName;
            _parts[PartsPerItem * item + 2] = type?.Assembly.FullName;
            _parts[PartsPerItem * item + 3] = source;

            hashCode = hashCode * 31 + (name?.GetHashCode() ?? 0);
            hashCode = hashCode * 31 + (source?.GetHashCode() ?? 0);
            // Hashing a very long full name on every lookup is slow. ToString() leaves out the assemblies of the type arguments,
            // which are most of such a name. UnderlyingSystemType is the type itself, or the type inside a TypeDelegator.
            return hashCode * 31 + (type?.UnderlyingSystemType?.ToString().GetHashCode() ?? 0);
        }

        public static CompiledExpressionKey ForExpression(int customTypesVersion, string expression, RuleParameter[] ruleParams, Type returnType)
        {
            return new CompiledExpressionKey(customTypesVersion, expression, returnType, ruleParams, Array.Empty<RuleExpressionParameter>());
        }

        public static CompiledExpressionKey ForScopedParams(int customTypesVersion, RuleParameter[] ruleParams, RuleExpressionParameter[] scopedParams)
        {
            return new CompiledExpressionKey(customTypesVersion, null, null, ruleParams, scopedParams);
        }

        public bool Equals(CompiledExpressionKey other)
        {
            if (other == null || _customTypesVersion != other._customTypesVersion || _parts.Length != other._parts.Length)
            {
                return false;
            }

            for (var i = 0; i < _parts.Length; i++)
            {
                if (_parts[i] != other._parts[i])
                {
                    return false;
                }
            }
            return true;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as CompiledExpressionKey);
        }

        public override int GetHashCode()
        {
            return _hashCode;
        }
    }
}
