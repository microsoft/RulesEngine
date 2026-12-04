// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.HelperFunctions;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Linq.Dynamic.Core.CustomTypeProviders;

namespace RulesEngine
{
    /// <summary>
    /// Decides which types a rule expression may call methods and static members on. The set contains the types you
    /// pass in, <see cref="ExpressionUtils"/>, <see cref="System.Linq.Enumerable"/> and <see cref="System.Collections.IEnumerable"/>,
    /// plus every base type and interface of those, and optionally every type marked <c>[DynamicLinqType]</c> in the loaded assemblies.
    /// </summary>
    public class CustomTypeProvider : DefaultDynamicLinqCustomTypeProvider
    {
        private readonly HashSet<Type> _types;
        private readonly bool _enableAssemblyScanning;

        /// <summary>
        /// Initializes a new instance of the <see cref="CustomTypeProvider"/> class with assembly scanning enabled.
        /// </summary>
        /// <param name="types">The types expressions may use.</param>
        public CustomTypeProvider(Type[] types) : this(types, true)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="CustomTypeProvider"/> class.
        /// </summary>
        /// <param name="types">The types expressions may use.</param>
        /// <param name="enableAssemblyScanning">When <c>true</c>, types marked <c>[DynamicLinqType]</c> in the loaded assemblies are also available.</param>
        public CustomTypeProvider(Type[] types, bool enableAssemblyScanning) : base(ParsingConfig.Default)
        {
            _enableAssemblyScanning = enableAssemblyScanning;
            _types = new HashSet<Type>(types ?? Array.Empty<Type>());

            _types.Add(typeof(ExpressionUtils));

            _types.Add(typeof(Enumerable));

            var queue = new Queue<Type>(_types);
            while (queue.Count > 0)
            {
                var t = queue.Dequeue();

                var baseType = t.BaseType;
                if (baseType != null && _types.Add(baseType))
                    queue.Enqueue(baseType);

                foreach (var interfaceType in t.GetInterfaces())
                {
                    if (_types.Add(interfaceType))
                        queue.Enqueue(interfaceType);
                }
            }

            _types.Add(typeof(IEnumerable));
        }

        private HashSet<Type> _mergedTypes;

        /// <summary>
        /// Gets the types that expressions may use. The set is computed once per provider.
        /// </summary>
        /// <returns>The available types.</returns>
        public override HashSet<Type> GetCustomTypes()
        {
            // base.GetCustomTypes() scans every assembly in the AppDomain for [DynamicLinqType].
            // The provider's type set is fixed after construction, so merge exactly once.
            if (_mergedTypes == null)
            {
                var all = _enableAssemblyScanning
                    ? new HashSet<Type>(base.GetCustomTypes())
                    : new HashSet<Type>();
                all.UnionWith(_types);
                _mergedTypes = all;
            }
            return _mergedTypes;
        }
    }
}
