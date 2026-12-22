// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Linq.Dynamic.Core.CustomTypeProviders;
using System.Runtime.Loader;
using Xunit;

namespace RulesEngine.UnitTest
{
    /// <summary>
    /// Not run in parallel with other tests, because it loads a second copy of the marked types.
    /// </summary>
    [CollectionDefinition(nameof(AssemblyScanTest), DisableParallelization = true)]
    [ExcludeFromCodeCoverage]
    public class AssemblyScanTestCollection
    {
    }

    [Collection(nameof(AssemblyScanTest))]
    [Trait("Category", "Unit")]
    [ExcludeFromCodeCoverage]
    public class AssemblyScanTest
    {
        [DynamicLinqType]
        public static class MarkedType
        {
        }

        private static HashSet<Type> GetTypes(bool enableAssemblyScanning = true)
        {
            return new CustomTypeProvider(null, enableAssemblyScanning).GetCustomTypes();
        }

        [Fact]
        public void Scan_FindsEveryTypeThatDynamicLinqFinds()
        {
            var expected = new DefaultDynamicLinqCustomTypeProvider(ParsingConfig.Default).GetCustomTypes();

            Assert.Contains(typeof(MarkedType), expected);
            Assert.Superset(expected, GetTypes());
            // The cached scan must not leak into a provider that opted out.
            Assert.DoesNotContain(typeof(MarkedType), GetTypes(enableAssemblyScanning: false));
        }

        [Fact]
        public void Scan_FindsTypesOfAssembliesLoadedLater()
        {
            GetTypes();
            var context = new AssemblyLoadContext("loaded later", isCollectible: true);
            try
            {
                var loadedLater = context.LoadFromAssemblyPath(typeof(AssemblyScanTest).Assembly.Location).GetType(typeof(MarkedType).FullName);
                Assert.NotEqual(typeof(MarkedType), loadedLater);

                var types = GetTypes();

                Assert.Contains(loadedLater, types);
                Assert.Contains(typeof(MarkedType), types);
            }
            finally
            {
                context.Unload();
            }
        }
    }
}
