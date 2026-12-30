// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Linq.Dynamic.Core.CustomTypeProviders;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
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

        [Fact]
        public void Scan_DoesNotKeepAnUnloadedAssemblyInMemory()
        {
            var assembly = ScanAndUnloadAssembly();

            for (var i = 0; i < 20 && assembly.IsAlive; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
            Assert.False(assembly.IsAlive);
        }

        // Not inlined, so that no local variable of the test refers to the assembly.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference ScanAndUnloadAssembly()
        {
            var context = new AssemblyLoadContext("unloaded", isCollectible: true);
            var assembly = context.LoadFromAssemblyPath(typeof(AssemblyScanTest).Assembly.Location);
            Assert.Contains(assembly.GetType(typeof(MarkedType).FullName), GetTypes());
            context.Unload();
            return new WeakReference(assembly);
        }

        [DynamicLinqType]
        public static class LateType
        {
        }

        private sealed class FakeAssembly : Assembly
        {
            private readonly Func<Type[]> _getTypes;

            public FakeAssembly(Func<Type[]> getTypes) => _getTypes = getTypes;

            public int Scans { get; private set; }

            public override Type[] GetTypes()
            {
                Scans++;
                return _getTypes();
            }

            public override Type[] GetExportedTypes() => GetTypes();
        }

        private sealed class TypeWithMissingAttribute : TypeDelegator
        {
            public TypeWithMissingAttribute() : base(typeof(object))
            {
            }

            public override bool IsDefined(Type attributeType, bool inherit) => throw new FileNotFoundException();
        }

        [Theory]
        [InlineData("base class of one type")]
        [InlineData("everything")]
        [InlineData("attribute of one type")]
        public void Scan_TypesThatFailToLoad_AreFoundOnceTheyLoad(string missing)
        {
            var assembly = new FakeAssembly(() => missing switch {
                "base class of one type" => throw new ReflectionTypeLoadException(new[] { typeof(MarkedType), null }, new Exception[] { new FileNotFoundException() }),
                "everything" => throw new FileNotFoundException(),
                "attribute of one type" => new Type[] { typeof(MarkedType), new TypeWithMissingAttribute() },
                _ => new[] { typeof(MarkedType), typeof(LateType) }
            });

            Assert.DoesNotContain(typeof(LateType), new CustomTypeProvider(null).GetMarkedTypes(assembly));

            missing = "nothing";
            for (var i = 0; i < 2; i++)
            {
                Assert.Equal(new[] { typeof(MarkedType), typeof(LateType) }, new CustomTypeProvider(null).GetMarkedTypes(assembly));
            }
            // The incomplete scan and the complete one, which is remembered.
            Assert.Equal(2, assembly.Scans);
        }

        [Fact]
        public void Scan_ExceptionHandledWhileLoadingTypes_IsIgnored()
        {
            // For example an AssemblyResolve handler that looks in several folders.
            var assembly = new FakeAssembly(() => {
                try
                {
                    throw new FileNotFoundException();
                }
                catch (FileNotFoundException)
                {
                    return new[] { typeof(MarkedType) };
                }
            });

            for (var i = 0; i < 2; i++)
            {
                Assert.Equal(new[] { typeof(MarkedType) }, new CustomTypeProvider(null).GetMarkedTypes(assembly));
            }
            Assert.Equal(1, assembly.Scans);
        }

        [Fact]
        public void Scan_TreatsDynamicAssembliesLikeDynamicLinq()
        {
            var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("dynamic"), AssemblyBuilderAccess.RunAndCollect);
            var typeBuilder = assembly.DefineDynamicModule("dynamic").DefineType("MarkedDynamicType", TypeAttributes.Public);
            typeBuilder.SetCustomAttribute(new CustomAttributeBuilder(typeof(DynamicLinqTypeAttribute).GetConstructor(Type.EmptyTypes), Array.Empty<object>()));
            var type = typeBuilder.CreateType();
            Assert.True(type.IsDefined(typeof(DynamicLinqTypeAttribute), false));

            var expected = new DefaultDynamicLinqCustomTypeProvider(ParsingConfig.Default).GetCustomTypes();

            Assert.Equal(expected.Contains(type), GetTypes().Contains(type));
        }
    }
}
