// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.ExpressionBuilders;
using RulesEngine.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Dynamic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace RulesEngine.UnitTest
{
    /// <summary>
    /// The cache of <see cref="RuleExpressionParser"/> must keep the delegates of different input types apart, and must
    /// find the delegate again when a later call has the same expression and input types.
    /// </summary>
    [Trait("Category", "Unit")]
    [ExcludeFromCodeCoverage]
    public class CompiledExpressionKeyTest
    {
        [Fact]
        public void Keys_AreEqualOnlyWhenEveryPartIsEqual()
        {
            var keys = CreateDifferentKeys();
            var sameKeys = CreateDifferentKeys();

            for (var i = 0; i < keys.Length; i++)
            {
                for (var j = 0; j < keys.Length; j++)
                {
                    Assert.True(keys[i].Equals(sameKeys[j]) == (i == j), $"Keys {i} and {j}");
                }
                Assert.True(keys[i].Equals((object)sameKeys[i]));
                Assert.Equal(keys[i].GetHashCode(), sameKeys[i].GetHashCode());
            }

            // Different keys with the same hash code are not wrong, but they make lookups slower. Only three keys have the same one
            // here: their types differ in nothing but their assembly.
            Assert.Equal(keys.Length - 2, keys.Select(c => c.GetHashCode()).Distinct().Count());
        }

        private static CompiledExpressionKey[] CreateDifferentKeys()
        {
            RuleParameter Input(string name, Type type) => RuleParameter.Create(name, type);
            RuleExpressionParameter Scoped(string name, Type type, string source) => new RuleExpressionParameter {
                ParameterExpression = Expression.Parameter(type, name),
                SourceExpression = source
            };
            CompiledExpressionKey Lambda(int version, Type returnType, string expression, params RuleParameter[] inputs)
                => CompiledExpressionKey.ForExpression(version, expression, inputs, returnType);
            CompiledExpressionKey Params(int version, RuleParameter[] inputs, params RuleExpressionParameter[] scopedParams)
                => CompiledExpressionKey.ForScopedParams(version, inputs, scopedParams);

            var a = new[] { Input("a", typeof(int)) };
            var ab = new[] { Input("a", typeof(int)), Input("b", typeof(int)) };

            return new[] {
                Lambda(0, typeof(bool), "x", a),
                Lambda(1, typeof(bool), "x", a),
                Lambda(0, typeof(object), "x", a),
                Lambda(0, typeof(bool), "y", a),
                Lambda(0, typeof(bool), "a", Input("x", typeof(int))),
                Lambda(0, typeof(bool), "x", Input("b", typeof(int))),
                Lambda(0, typeof(bool), "x", Input(null, typeof(int))),
                Lambda(0, typeof(bool), "x", Input("", typeof(int))),
                Lambda(0, typeof(bool), "x", Input("a", typeof(long))),
                Lambda(0, typeof(int), "x", Input("a", typeof(bool))),
                Lambda(0, typeof(bool), "x", Input("a", typeof(CacheKeyInputScopeA.Input))),
                Lambda(0, typeof(bool), "x", Input("a", typeof(CacheKeyInputScopeB.Input))),
                // The second call of this method loads new copies of these types. They must get the same keys.
                Lambda(0, typeof(bool), "x", Input("a", CreateTypeInNewAssembly("CacheKeyInputs1"))),
                Lambda(0, typeof(bool), "x", Input("a", CreateTypeInNewAssembly("CacheKeyInputs2"))),
                Lambda(0, typeof(bool), "x", Input("a", CreateTypeInNewAssembly("CacheKeyInputs2, Version=2.0.0.0"))),
                Lambda(0, typeof(bool), "x", Input("a", typeof(List<int>))),
                Lambda(0, typeof(bool), "x", Input("a", typeof(List<string>))),
                Lambda(0, typeof(bool), "x", Input("a", typeof(List<CacheKeyInputScopeA.Input>))),
                Lambda(0, typeof(bool), "x", Input("a", typeof(List<CacheKeyInputScopeB.Input>))),
                Lambda(0, typeof(bool), "x"),
                Lambda(0, typeof(bool), "x", ab),
                Lambda(0, typeof(bool), "x", Input("b", typeof(int)), Input("a", typeof(int))),
                Lambda(0, typeof(bool), "x", Input("a", typeof(int)), Input("b", typeof(long))),
                Lambda(0, typeof(bool), "x", Input("a", typeof(long)), Input("b", typeof(int))),
                Params(0, a),
                Params(0, a, Scoped("b", typeof(int), "x")),
                Params(1, a, Scoped("b", typeof(int), "x")),
                Params(0, a, Scoped("c", typeof(int), "x")),
                Params(0, a, Scoped("x", typeof(int), "b")),
                Params(0, a, Scoped("b", typeof(int), "y")),
                Params(0, a, Scoped("b", typeof(long), "x")),
                Params(0, ab, Scoped("b", typeof(int), "x")),
                Params(0, new RuleParameter[0], Scoped("a", typeof(int), "b"), Scoped("x", typeof(int), "y")),
                Params(0, a, Scoped("b", typeof(int), "x"), Scoped("y", typeof(int), "z")),
                Params(0, a, Scoped("y", typeof(int), "z"), Scoped("b", typeof(int), "x")),
                Params(0, ab)
            };
        }

        [Fact]
        public void Keys_LongTypeName_StaySmall()
        {
            var ruleParams = new[] { RuleParameter.Create("input1", typeof(Dictionary<string, Dictionary<string, List<CacheKeyInputScopeA.Input>>>)) };
            CompiledExpressionKey CreateKey() => CompiledExpressionKey.ForExpression(0, "input1.Count > 0", ruleParams, typeof(bool));

            long GetAllocatedBytes()
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                var key = CreateKey();
                var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                GC.KeepAlive(key);
                return allocated;
            }

            // The lowest of several values: the runtime creates the type name again after a garbage collection.
            Assert.InRange(Enumerable.Range(0, 20).Min(_ => GetAllocatedBytes()), 1, ruleParams[0].Type.AssemblyQualifiedName.Length);
        }

        [Fact]
        public void Keys_DoNotReferToTypes()
        {
            var (key, type) = CreateKeyOfTemporaryType();

            GC.Collect();

            // A key can stay in memory longer than its delegate. It must not keep the assembly of the type loaded.
            Assert.False(type.IsAlive);
            GC.KeepAlive(key);
        }

        // Not inlined, so that no local variable of the test refers to the type.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static (CompiledExpressionKey, WeakReference) CreateKeyOfTemporaryType()
        {
            Type type = new CacheKeyTemporaryType();
            var ruleParams = new[] { RuleParameter.Create("input1", type) };
            return (CompiledExpressionKey.ForExpression(0, "input1 + 1", ruleParams, typeof(int)), new WeakReference(type));
        }

        [Fact]
        public void Compile_NullInput_ThrowsArgumentException()
        {
            var parser = new RuleExpressionParser(new ReSettings());

            Assert.Throws<ArgumentException>(() => parser.Compile<int>("1 + 1", new RuleParameter[] { null }));
        }

        [Fact]
        public void Evaluate_InputTypesWithTheSameName_DoNotShareDelegate()
        {
            var parser = new RuleExpressionParser(new ReSettings());
            int Evaluate(object input) => parser.Evaluate<int>("input1.Value", new[] { new RuleParameter("input1", input) });

            // The names of these types differ in the declaring type only.
            Assert.Equal(1, Evaluate(new CacheKeyInputScopeA.Input()));
            Assert.Equal(2, Evaluate(new CacheKeyInputScopeB.Input()));

            // The full names of these types are identical. Only their assemblies differ.
            var first = CreateInputInNewAssembly("CacheKeyInputs1", 3);
            var second = CreateInputInNewAssembly("CacheKeyInputs2", 4);
            Assert.Equal(first.GetType().FullName, second.GetType().FullName);
            Assert.Equal(3, Evaluate(first));
            Assert.Equal(4, Evaluate(second));
        }

        [Fact]
        public async Task ExecuteAllRules_InputFromAnotherCopyOfTheAssembly_DoesNotBreakLaterCalls()
        {
            var workflow = new Workflow {
                WorkflowName = "workflow",
                Rules = new[] { new Rule { RuleName = "rule", Expression = "input1.Value == 3" } }
            };
            var engine = new RulesEngine(new[] { workflow });
            var input = CreateInputInNewAssembly("CacheKeyInputs", 3);
            // As for an assembly that is loaded in two AssemblyLoadContexts.
            var inputFromOtherCopy = CreateInputInNewAssembly("CacheKeyInputs", 3);
            Assert.Equal(input.GetType().AssemblyQualifiedName, inputFromOtherCopy.GetType().AssemblyQualifiedName);

            Assert.True((await engine.ExecuteAllRulesAsync("workflow", input)).Single().IsSuccess);
            engine.AddOrUpdateWorkflow(workflow);
            // This result is an error, because the compiled rules are cached by the name of the type. Only the next call matters.
            await engine.ExecuteAllRulesAsync("workflow", inputFromOtherCopy);

            Assert.True((await engine.ExecuteAllRulesAsync("workflow", input)).Single().IsSuccess);
        }

        // Most of these inputs get a class that is generated from their shape.
        private static object CreateInput(string kind) => kind switch {
            "Expando" => CreateExpando("a", 1),
            "NestedExpando" => CreateExpando("a", CreateExpando("b", CreateExpando("c", 1))),
            "ListOfExpandos" => CreateExpando("a", new List<object> { CreateExpando("b", 1), CreateExpando("c", "x") }),
            "Dictionary" => new Dictionary<string, object> { { "a", new Dictionary<string, object> { { "b", 1 } } } },
            "JsonExpando" => JsonSerializer.Deserialize<ExpandoObject>("{ \"a\": 1, \"b\": { \"c\": 2 } }"),
            "Anonymous" => new { a = new { b = 1 } },
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        [Theory]
        [InlineData("Expando")]
        [InlineData("NestedExpando")]
        [InlineData("ListOfExpandos")]
        [InlineData("Dictionary")]
        [InlineData("JsonExpando")]
        [InlineData("Anonymous")]
        public void Compile_NewInputOfTheSameShape_ReusesDelegate(string kind)
        {
            var settings = new ReSettings();
            var parser = new RuleExpressionParser(settings);
            var compiler = new RuleCompiler(new RuleExpressionBuilderFactory(settings, parser), settings);

            (object, object) Compile()
            {
                var ruleParams = new[] { new RuleParameter("input1", CreateInput(kind)) };
                var scopedParams = compiler.GetRuleExpressionParameters(
                    RuleExpressionType.LambdaExpression,
                    new[] { new ScopedParam { Name = "value", Expression = "input1.a" } },
                    ruleParams);
                return (parser.Compile<object>("input1.a", ruleParams),
                    compiler.CompileScopedParams(RuleExpressionType.LambdaExpression, ruleParams, scopedParams));
            }

            var (expression, scoped) = Compile();
            for (var i = 0; i < 3; i++)
            {
                var (nextExpression, nextScoped) = Compile();
                Assert.Same(expression, nextExpression);
                Assert.Same(scoped, nextScoped);
            }
        }

        [Fact]
        public void Compile_NewWrapperOfTheSameType_ReusesDelegate()
        {
            var parser = new RuleExpressionParser(new ReSettings());
            Func<object[], int> Compile(Type type) => parser.Compile<int>("input1 + 1", new[] { RuleParameter.Create("input1", type) });

            Assert.Same(Compile(typeof(int)), Compile(new TypeDelegator(typeof(int))));
        }

        [Fact]
        public async Task Evaluate_ConcurrentCallsWithDifferentTypes_UseTheirOwnDelegate()
        {
            var inputs = new object[] { new CacheKeyGenericInput<int>(), new CacheKeyGenericInput<long>(), new CacheKeyGenericInput<string>(), new CacheKeyGenericInput<Guid>() };

            for (var attempt = 0; attempt < 5; attempt++)
            {
                var parser = new RuleExpressionParser(new ReSettings { EnableAssemblyScanning = false });
                Func<object[], string> Compile(object input) => parser.Compile<string>("input1.TypeName", new[] { new RuleParameter("input1", input) });

                using var barrier = new Barrier(8);
                // Dedicated threads: the thread pool may be too small to run all participants of the barrier at once.
                await Task.WhenAll(Enumerable.Range(0, barrier.ParticipantCount).Select(thread => Task.Factory.StartNew(() => {
                    barrier.SignalAndWait();
                    for (var i = 0; i < 5000; i++)
                    {
                        var input = inputs[(thread + i) % inputs.Length];
                        Assert.Equal(input.GetType().GenericTypeArguments[0].Name, Compile(input)(new[] { input }));
                    }
                }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)));

                Assert.All(inputs, input => Assert.Same(Compile(input), Compile(input)));
            }
        }

        private static ExpandoObject CreateExpando(string name, object value)
        {
            var expando = new ExpandoObject();
            ((IDictionary<string, object>)expando).Add(name, value);
            return expando;
        }

        private static CacheKeyInputBase CreateInputInNewAssembly(string assemblyName, int value)
        {
            var input = (CacheKeyInputBase)Activator.CreateInstance(CreateTypeInNewAssembly(assemblyName));
            input.Value = value;
            return input;
        }

        private static Type CreateTypeInNewAssembly(string assemblyName)
        {
            return AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(assemblyName), AssemblyBuilderAccess.Run)
                .DefineDynamicModule("Module")
                .DefineType("CacheKeyInput", TypeAttributes.Public, typeof(CacheKeyInputBase))
                .CreateType();
        }
    }

    // Unlike the type of a loaded assembly, nothing else can refer to an instance of this class.
    public class CacheKeyTemporaryType : TypeDelegator
    {
        public CacheKeyTemporaryType() : base(typeof(int)) { }

        public override Type UnderlyingSystemType => this;
    }

    public class CacheKeyInputBase
    {
        public int Value { get; set; }
    }

    public class CacheKeyGenericInput<T>
    {
        public string TypeName => typeof(T).Name;
    }

    public static class CacheKeyInputScopeA
    {
        public class Input
        {
            public int Value => 1;
        }
    }

    public static class CacheKeyInputScopeB
    {
        public class Input
        {
            public int Value => 2;
        }
    }
}
