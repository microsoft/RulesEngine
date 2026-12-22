// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.ExpressionBuilders;
using RulesEngine.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Xunit;

namespace RulesEngine.UnitTest
{
    /// <summary>
    /// Different expressions must not share a compiled delegate in the cache of <see cref="RuleExpressionParser"/>,
    /// and identical ones must keep sharing it.
    /// </summary>
    [Trait("Category", "Unit")]
    [ExcludeFromCodeCoverage]
    public class CompiledExpressionCacheKeyTest
    {
        private static readonly Type[] CustomTypes = {
            typeof(CacheKeyExtA), typeof(CacheKeyExtB), typeof(CacheKeyLevelA), typeof(CacheKeyLevelB)
        };

        // Expression.ToString() is the same for both expressions of each pair.
        public static IEnumerable<object[]> AmbiguousExpressions()
        {
            // The declaring type of a static method is not printed.
            yield return new object[] { "CacheKeyExtA.Limit(input1)", "10", "CacheKeyExtB.Limit(input1)", "20" };
            // The type of a numeric constant is not printed.
            yield return new object[] { "Convert.ToInt32(7 / 2 * 2)", "6", "Convert.ToInt32(7M / 2M * 2M)", "7" };
            yield return new object[] { "CacheKeyExtA.Kind(1)", "int", "CacheKeyExtA.Kind(1L)", "long" };
            // The type of an enum constant is not printed.
            yield return new object[] { "Convert.ToInt32(CacheKeyLevelA.High)", "1", "Convert.ToInt32(CacheKeyLevelB.High)", "2" };
            // Quotes in a string constant are not escaped.
            yield return new object[] { "CacheKeyExtA.Count(\"a\", \"b\")", "2", "CacheKeyExtA.Count(\"a\\\", \\\"b\")", "1" };
        }

        [Theory]
        [MemberData(nameof(AmbiguousExpressions))]
        public async Task LocalParams_DifferentExpressions_DoNotShareDelegate(string first, string firstValue, string second, string secondValue)
        {
            var workflow = new Workflow {
                WorkflowName = "LocalParams",
                Rules = new List<Rule> {
                    CreateRule("First", firstValue, first),
                    CreateRule("Second", secondValue, second)
                }
            };

            var engine = new RulesEngine(new[] { workflow }, new ReSettings { CustomTypes = CustomTypes });

            AssertAllSucceed(await engine.ExecuteAllRulesAsync("LocalParams", 30));
        }

        [Fact]
        public async Task LocalParamsOfNestedRules_DifferentExpressions_DoNotShareDelegate()
        {
            var workflow = new Workflow {
                WorkflowName = "NestedLocalParams",
                Rules = new List<Rule> {
                    new Rule {
                        RuleName = "Parent",
                        Operator = "And",
                        Rules = new List<Rule> {
                            CreateRule("First", "10", "CacheKeyExtA.Limit(input1)"),
                            CreateRule("Second", "20", "CacheKeyExtB.Limit(input1)")
                        }
                    }
                }
            };

            var engine = new RulesEngine(new[] { workflow }, new ReSettings { CustomTypes = CustomTypes });

            AssertAllSucceed(await engine.ExecuteAllRulesAsync("NestedLocalParams", 30));
        }

        [Fact]
        public async Task GlobalParamsOfTwoWorkflows_DifferentExpressions_DoNotShareDelegate()
        {
            var first = new Workflow {
                WorkflowName = "First",
                GlobalParams = new[] { new ScopedParam { Name = "value", Expression = "CacheKeyExtA.Limit(input1)" } },
                Rules = new List<Rule> { CreateRule("First", "10") }
            };
            var second = new Workflow {
                WorkflowName = "Second",
                GlobalParams = new[] { new ScopedParam { Name = "value", Expression = "CacheKeyExtB.Limit(input1)" } },
                Rules = new List<Rule> { CreateRule("Second", "20") }
            };

            var engine = new RulesEngine(new[] { first, second }, new ReSettings { CustomTypes = CustomTypes });

            AssertAllSucceed(await engine.ExecuteAllRulesAsync("First", 30));
            AssertAllSucceed(await engine.ExecuteAllRulesAsync("Second", 30));
        }

        [Fact]
        public void ScopedParams_IdenticalDefinitions_ShareDelegate()
        {
            var settings = new ReSettings { CustomTypes = CustomTypes };
            var compile = CreateScopedParamsCompiler(settings);

            var first = compile("CacheKeyExtA.Limit(input1)");
            var second = compile("CacheKeyExtA.Limit(input1)");
            // An equal set of types in a new array changes nothing about how the expression is parsed.
            settings.CustomTypes = CustomTypes.ToArray();
            var third = compile("CacheKeyExtA.Limit(input1)");

            Assert.Same(first, second);
            Assert.Same(first, third);
        }

        [Fact]
        public void ScopedParams_CustomTypeAdded_ShareDelegate()
        {
            var settings = new ReSettings { CustomTypes = CustomTypes };
            var compile = CreateScopedParamsCompiler(settings);

            var first = compile("CacheKeyExtA.Limit(input1)");
            settings.CustomTypes = CustomTypes.Append(typeof(CacheKeyScopeA.CacheKeyLimits)).ToArray();
            var second = compile("CacheKeyExtA.Limit(input1)");

            Assert.Same(first, second);
        }

        [Fact]
        public async Task OutputExpression_InputTypeNamedLikeCustomType_KeepsResult()
        {
            var workflow = new Workflow {
                WorkflowName = "Output",
                Rules = new List<Rule> {
                    new Rule {
                        RuleName = "Rule",
                        Expression = "true",
                        Actions = new RuleActions {
                            OnSuccess = new ActionInfo {
                                Name = "OutputExpression",
                                Context = new Dictionary<string, object> { { "expression", "CacheKeyLimits.Max(30)" } }
                            }
                        }
                    }
                }
            };
            var engine = new RulesEngine(new[] { workflow }, new ReSettings { CustomTypes = new[] { typeof(CacheKeyScopeA.CacheKeyLimits) } });

            var before = await engine.ExecuteAllRulesAsync("Output", 30);
            // The engine registers the type of this input, which has the same name as the custom type.
            await engine.ExecuteAllRulesAsync("Output", new CacheKeyScopeB.CacheKeyLimits());
            var after = await engine.ExecuteAllRulesAsync("Output", 30);

            Assert.Equal(1, before[0].ActionResult.Output);
            Assert.Equal(1, after[0].ActionResult.Output);
        }

        [Fact]
        public void ScopedParams_CustomTypesSwapped_DoNotReuseDelegate()
        {
            var settings = new ReSettings { CustomTypes = new[] { typeof(CacheKeyScopeA.CacheKeyLimits) } };
            var compile = CreateScopedParamsCompiler(settings);

            var first = compile("CacheKeyLimits.Max(input1)");
            settings.CustomTypes = new[] { typeof(CacheKeyScopeB.CacheKeyLimits) };
            var second = compile("CacheKeyLimits.Max(input1)");

            Assert.Equal(1, first(new object[] { 30 })["value"]);
            Assert.Equal(2, second(new object[] { 30 })["value"]);
        }

        [Fact]
        public void ScopedParams_WithoutSourceText_DoNotShareDelegate()
        {
            var parser = new RuleExpressionParser(new ReSettings());
            Func<object[], Dictionary<string, object>> Compile(object value) => parser.CompileRuleExpressionParameters(
                Array.Empty<RuleParameter>(),
                new[] {
                    new RuleExpressionParameter {
                        ParameterExpression = Expression.Parameter(typeof(object), "value"),
                        ValueExpression = Expression.Constant(value, typeof(object))
                    }
                });

            Assert.Equal(1, Compile(1)(Array.Empty<object>())["value"]);
            Assert.Equal(1L, Compile(1L)(Array.Empty<object>())["value"]);
        }

        [Fact]
        public void Compile_CustomTypesSwapped_DoesNotReuseDelegate()
        {
            var settings = new ReSettings { CustomTypes = new[] { typeof(CacheKeyScopeA.CacheKeyLimits) } };
            var parser = new RuleExpressionParser(settings);
            var ruleParams = new[] { RuleParameter.Create("input1", 30) };

            Assert.Equal(1, parser.Evaluate<int>("CacheKeyLimits.Max(input1)", ruleParams));

            settings.CustomTypes = new[] { typeof(CacheKeyScopeB.CacheKeyLimits) };

            Assert.Equal(2, parser.Evaluate<int>("CacheKeyLimits.Max(input1)", ruleParams));
        }

        // Without scoped params, the rule reads the workflow's global param `value`.
        private static Rule CreateRule(string name, string expectedValue, string valueExpression = null)
        {
            return new Rule {
                RuleName = name,
                LocalParams = valueExpression == null
                    ? null
                    : new[] { new ScopedParam { Name = "value", Expression = valueExpression } },
                Expression = $"Convert.ToString(value) == \"{expectedValue}\""
            };
        }

        private static Func<string, Func<object[], Dictionary<string, object>>> CreateScopedParamsCompiler(ReSettings settings)
        {
            var parser = new RuleExpressionParser(settings);
            var compiler = new RuleCompiler(new RuleExpressionBuilderFactory(settings, parser), settings);

            return expression => {
                var ruleParams = new[] { RuleParameter.Create("input1", 30) };
                var scopedParams = compiler.GetRuleExpressionParameters(
                    RuleExpressionType.LambdaExpression,
                    new[] { new ScopedParam { Name = "value", Expression = expression } },
                    ruleParams);
                return compiler.CompileScopedParams(RuleExpressionType.LambdaExpression, ruleParams, scopedParams);
            };
        }

        private static void AssertAllSucceed(IEnumerable<RuleResultTree> results)
        {
            Assert.All(results, result => {
                Assert.True(string.IsNullOrEmpty(result.ExceptionMessage), result.ExceptionMessage);
                Assert.True(result.IsSuccess, $"Rule `{result.Rule.RuleName}` got the wrong value.");
            });
        }
    }

    public static class CacheKeyExtA
    {
        public static int Limit(int age) => 10;

        public static string Kind(int value) => "int";

        public static string Kind(long value) => "long";

        public static int Count(string first) => 1;

        public static int Count(string first, string second) => 2;
    }

    public static class CacheKeyExtB
    {
        public static int Limit(int age) => 20;
    }

    public enum CacheKeyLevelA
    {
        High = 1
    }

    public enum CacheKeyLevelB
    {
        High = 2
    }

    public static class CacheKeyScopeA
    {
        public static class CacheKeyLimits
        {
            public static int Max(int age) => 1;
        }
    }

    public static class CacheKeyScopeB
    {
        // Not static, so that it can be the type of an input.
        public class CacheKeyLimits
        {
            public static int Max(int age) => 2;
        }
    }
}
