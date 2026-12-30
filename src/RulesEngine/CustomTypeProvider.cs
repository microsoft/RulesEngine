// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.HelperFunctions;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Linq.Dynamic.Core.CustomTypeProviders;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace RulesEngine
{
    /// <summary>
    /// Decides which types a rule expression may call methods and static members on. The set contains the types you
    /// pass in, <see cref="ExpressionUtils"/>, <see cref="System.Linq.Enumerable"/> and <see cref="System.Collections.IEnumerable"/>,
    /// plus every base type and interface of those, and optionally every type marked <c>[DynamicLinqType]</c> in the loaded assemblies.
    /// </summary>
    public class CustomTypeProvider : DefaultDynamicLinqCustomTypeProvider
    {
        // The [DynamicLinqType] types of each completely scanned assembly, shared by all providers. They don't change once
        // they are loaded. Weak keys, so that an unloadable assembly is not kept alive.
        private static readonly ConditionalWeakTable<Assembly, Type[]> MarkedTypesByAssembly = new ConditionalWeakTable<Assembly, Type[]>();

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
            // The provider's type set is fixed after construction, so merge exactly once.
            if (_mergedTypes == null)
            {
                var all = _enableAssemblyScanning
                    ? GetMarkedTypes()
                    : new HashSet<Type>();
                all.UnionWith(_types);
                _mergedTypes = all;
            }
            return _mergedTypes;
        }

        // Finds the same types as base.GetCustomTypes(), which scans every loaded assembly again for each provider.
        // A provider is created whenever a new input type is registered, so that scan dominated the cost of a new input shape.
        private HashSet<Type> GetMarkedTypes()
        {
            if (ParsingConfig.Default.LoadAdditionalAssembliesFromCurrentDomainBaseDirectory)
            {
                return new HashSet<Type>(base.GetCustomTypes());
            }

            var markedTypes = new HashSet<Type>();
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                markedTypes.UnionWith(GetMarkedTypes(assembly));
            }
            return markedTypes;
        }

        internal Type[] GetMarkedTypes(Assembly assembly)
        {
            if (MarkedTypesByAssembly.TryGetValue(assembly, out var types))
            {
                return types;
            }

            types = FindMarkedTypes(assembly, out var isComplete);
            // Types that can't be loaded now may load later, for example when a plugin's dependency becomes available, so only
            // a complete scan is remembered.
            return isComplete ? MarkedTypesByAssembly.GetValue(assembly, _ => types) : types;
        }

        // Does the same as FindTypesMarkedWithDynamicLinqTypeAttribute of the base class, which also leaves out types that can't
        // be loaded but doesn't tell whether there were any.
        private static Type[] FindMarkedTypes(Assembly assembly, out bool isComplete)
        {
            isComplete = true;
            if (assembly.IsDynamic)
            {
                return Array.Empty<Type>();
            }
#if NETSTANDARD
            if (assembly.GlobalAssemblyCache)
            {
                return Array.Empty<Type>();
            }
#endif
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                types = ex.Types.Where(type => type != null).ToArray();
                isComplete = false;
            }
            catch
            {
                types = Array.Empty<Type>();
                isComplete = false;
            }

            var markedTypes = new List<Type>();
            foreach (var type in types)
            {
                try
                {
                    if (type.IsDefined(typeof(DynamicLinqTypeAttribute), false))
                    {
                        markedTypes.Add(type);
                    }
                }
                catch
                {
                    isComplete = false;
                }
            }
            return markedTypes.ToArray();
        }
    }
}
