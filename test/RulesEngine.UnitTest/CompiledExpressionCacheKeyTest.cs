// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.ExpressionBuilders;
using RulesEngine.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Dynamic.Core.Exceptions;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;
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
        public async Task LocalParams_SameExpressionWithOtherName_KeepTheirName()
        {
            var workflow = new Workflow {
                WorkflowName = "Names",
                Rules = new List<Rule> {
                    new Rule { RuleName = "First", Expression = "first == 31", LocalParams = new[] { new ScopedParam { Name = "first", Expression = "input1 + 1" } } },
                    new Rule { RuleName = "Second", Expression = "second == 31", LocalParams = new[] { new ScopedParam { Name = "second", Expression = "input1 + 1" } } }
                }
            };
            var engine = new RulesEngine(new[] { workflow });

            var results = await engine.ExecuteAllRulesAsync("Names", 30);

            AssertAllSucceed(results);
            Assert.Equal(31, results[0].Inputs["first"]);
            Assert.Equal(31, results[1].Inputs["second"]);
        }

        [Fact]
        public async Task LocalParams_OnlyFirstOneDiffers_DoNotShareDelegate()
        {
            Rule CreateRuleWithTwoParams(string name, string first, int expected) => new Rule {
                RuleName = name,
                LocalParams = new[] {
                    new ScopedParam { Name = "first", Expression = first },
                    new ScopedParam { Name = "second", Expression = "first + 1" }
                },
                Expression = $"first == {expected} && second == {expected + 1}"
            };
            var workflow = new Workflow {
                WorkflowName = "TwoParams",
                Rules = new List<Rule> {
                    CreateRuleWithTwoParams("First", "CacheKeyExtA.Limit(input1)", 10),
                    CreateRuleWithTwoParams("Second", "CacheKeyExtB.Limit(input1)", 20)
                }
            };

            var engine = new RulesEngine(new[] { workflow }, new ReSettings { CustomTypes = CustomTypes });

            AssertAllSucceed(await engine.ExecuteAllRulesAsync("TwoParams", 30));
        }

        [Fact]
        public async Task LocalParams_SameExpressionWithOtherType_DoNotShareDelegate()
        {
            Workflow CreateWorkflow(string name, string expectedValue) => new Workflow {
                WorkflowName = name,
                Rules = new List<Rule> { CreateRule(name, expectedValue, "CacheKeyLimits.Unit(input1)") }
            };
            var engine = new RulesEngine(
                new[] { CreateWorkflow("Before", "1"), CreateWorkflow("After", "years") },
                new ReSettings { CustomTypes = new[] { typeof(CacheKeyScopeA.CacheKeyLimits) } });

            AssertAllSucceed(await engine.ExecuteAllRulesAsync("Before", 30));
            // The engine registers the type of this input. It has the same name as the custom type, and expressions that are
            // parsed from now on use it. Its method returns a string instead of a number.
            await engine.ExecuteAllRulesAsync("Before", new CacheKeyScopeB.CacheKeyLimits());
            AssertAllSucceed(await engine.ExecuteAllRulesAsync("After", 30));
        }

        [Fact]
        public async Task OutputExpression_SameTextAsRuleExpression_ReturnsResult()
        {
            var workflow = new Workflow {
                WorkflowName = "SameText",
                Rules = new List<Rule> { CreateRuleWithOutput("Rule", "input1 > 20", "input1 > 20") }
            };
            var engine = new RulesEngine(new[] { workflow });

            var results = await engine.ExecuteAllRulesAsync("SameText", 30);

            Assert.Null(results[0].ActionResult.Exception);
            Assert.Equal(true, results[0].ActionResult.Output);
        }

        [Fact]
        public void Compile_InputNamesAndTypesReadTheSame_DoNotShareDelegate()
        {
            var parser = new RuleExpressionParser();

            // `my` + `Big_CacheKeyItem` and `my_Big` + `CacheKeyItem`
            var first = parser.Evaluate<int>("input1 + 1", new[] { RuleParameter.Create("input1", 1), RuleParameter.Create("my", new Big_CacheKeyItem()) });
            var second = parser.Evaluate<int>("input1 + 1", new[] { RuleParameter.Create("input1", 2), RuleParameter.Create("my_Big", new CacheKeyItem()) });

            Assert.Equal(2, first);
            Assert.Equal(3, second);
        }

        [Fact]
        public async Task ExpressionsThatCannotBeParsed_TypeRegisteredLater_ReturnResult()
        {
            Workflow CreateWorkflow(string name) => new Workflow {
                WorkflowName = name,
                GlobalParams = new[] { new ScopedParam { Name = "global", Expression = "CacheKeyLate.Text(input1)" } },
                Rules = new List<Rule> {
                    new Rule {
                        RuleName = "LocalParam",
                        Expression = "true",
                        LocalParams = new[] { new ScopedParam { Name = "local", Expression = "CacheKeyLate.Text(input1)" } }
                    },
                    new Rule { RuleName = "Expression", Expression = "CacheKeyLate.IsAdult(input1)" },
                    CreateRuleWithOutput("OutputExpression", "true", "CacheKeyLate.Text(input1)")
                }
            };
            var engine = new RulesEngine(
                new[] { CreateWorkflow("Before"), CreateWorkflow("After") },
                new ReSettings { EnableExceptionAsErrorMessageForRuleExpressionParsing = false });

            var before = await engine.ExecuteAllRulesAsync("Before", 30);
            // The engine registers the type of this input, which is the one that the expressions refer to.
            await engine.ExecuteAllRulesAsync("Before", new CacheKeyLate());
            var after = await engine.ExecuteAllRulesAsync("After", 30);

            Assert.Null(before[0].Inputs["global"]);
            Assert.Null(before[0].Inputs["local"]);
            Assert.False(before[1].IsSuccess);
            Assert.Null(before[2].ActionResult.Output);

            Assert.Equal("30 years", after[0].Inputs["global"]);
            Assert.Equal("30 years", after[0].Inputs["local"]);
            Assert.True(after[1].IsSuccess);
            Assert.Equal("30 years", after[2].ActionResult.Output);
        }

        [Fact]
        public void ExpressionsThatCannotBeParsed_ShareDelegate()
        {
            var settings = new ReSettings { EnableExceptionAsErrorMessageForRuleExpressionParsing = false };
            var parser = new RuleExpressionParser(settings);
            var compileScopedParam = CreateScopedParamsCompiler(settings);
            Func<object[], object> Compile() => parser.Compile<object>("CacheKeyUnknown.Text(input1)", new[] { RuleParameter.Create("input1", 30) });

            Assert.Same(compileScopedParam("CacheKeyUnknown.Text(input1)"), compileScopedParam("CacheKeyUnknown.Text(input1)"));
            Assert.Same(Compile(), Compile());

            // The expression is tried again with the new types, but only once. If it still cannot be parsed, the cache entry stays.
            var beforeTypesChanged = Compile();
            settings.CustomTypes = CustomTypes;
            Assert.Equal(1, CountParseExceptions(() => {
                Assert.Same(beforeTypesChanged, Compile());
                Assert.Same(beforeTypesChanged, Compile());
            }));
        }

        [Fact]
        public void ScopedParams_IdenticalDefinitions_ShareDelegate()
        {
            var settings = new ReSettings { CustomTypes = CustomTypes };
            var compile = CreateScopedParamsCompiler(settings);

            var first = compile("CacheKeyExtA.Limit(input1)");
            var second = compile("CacheKeyExtA.Limit(input1)");
            // The same types in the same order change nothing about how the expression is parsed, even in a new array.
            settings.CustomTypes = CustomTypes.ToArray();
            var third = compile("CacheKeyExtA.Limit(input1)");

            Assert.Same(first, second);
            Assert.Same(first, third);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ScopedParams_CustomTypeAdded_ShareDelegate(bool reportParsingErrors)
        {
            var settings = new ReSettings { CustomTypes = CustomTypes, EnableExceptionAsErrorMessageForRuleExpressionParsing = reportParsingErrors };
            var compile = CreateScopedParamsCompiler(settings);

            var first = compile("CacheKeyExtA.Limit(input1)");
            settings.CustomTypes = CustomTypes.Append(typeof(CacheKeyScopeA.CacheKeyLimits)).ToArray();
            var second = compile("CacheKeyExtA.Limit(input1)");

            Assert.Same(first, second);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task OutputExpression_InputTypeNamedLikeCustomType_KeepsResult(bool reportParsingErrors)
        {
            var workflow = new Workflow {
                WorkflowName = "Output",
                Rules = new List<Rule> { CreateRuleWithOutput("Rule", "true", "CacheKeyLimits.Max(30)") }
            };
            var engine = new RulesEngine(new[] { workflow }, new ReSettings {
                CustomTypes = new[] { typeof(CacheKeyScopeA.CacheKeyLimits) },
                EnableExceptionAsErrorMessageForRuleExpressionParsing = reportParsingErrors
            });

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
            // From then on, the new delegate is shared again.
            Assert.Same(parser.Compile<int>("CacheKeyLimits.Max(input1)", ruleParams), parser.Compile<int>("CacheKeyLimits.Max(input1)", ruleParams));
        }

        [Fact]
        public void Compile_CustomTypesSwappedMeanwhile_DoesNotCacheDelegateForOtherTypes()
        {
            var original = new[] { typeof(CacheKeyScopeA.CacheKeyLimits) };
            var settings = new ReSettings { CustomTypes = original };
            var parser = new RuleExpressionParser(settings);
            var ruleParams = new[] { RuleParameter.Create("input1", 30) };
            // The cache key reads the full name of the input type, and that swaps the types before the expression is parsed.
            var swapped = false;
            typeof(RuleParameter).GetProperty(nameof(RuleParameter.Type)).SetValue(ruleParams[0], new CacheKeyCallbackType(typeof(int), () => {
                if (!swapped)
                {
                    swapped = true;
                    settings.CustomTypes = new[] { typeof(CacheKeyScopeB.CacheKeyLimits) };
                }
            }));

            parser.Evaluate<int>("CacheKeyLimits.Max(input1)", ruleParams);
            Assert.True(swapped);
            settings.CustomTypes = original;

            Assert.Equal(1, parser.Evaluate<int>("CacheKeyLimits.Max(input1)", ruleParams));
        }

        [Fact]
        public void Compile_CustomTypesArrayChangedAndCopied_DoesNotReuseDelegate()
        {
            var settings = new ReSettings { CustomTypes = new[] { typeof(CacheKeyScopeA.CacheKeyLimits) } };
            var parser = new RuleExpressionParser(settings);
            var ruleParams = new[] { RuleParameter.Create("input1", 30) };

            Assert.Equal(1, parser.Evaluate<int>("CacheKeyLimits.Max(input1)", ruleParams));

            settings.CustomTypes[0] = typeof(CacheKeyScopeB.CacheKeyLimits);
            settings.CustomTypes = settings.CustomTypes.ToArray();

            Assert.Equal(2, parser.Evaluate<int>("CacheKeyLimits.Max(input1)", ruleParams));
        }

        // Counts the parse errors of this thread, because other tests run at the same time.
        private static int CountParseExceptions(Action action)
        {
            var count = 0;
            var thread = Environment.CurrentManagedThreadId;
            void OnException(object sender, FirstChanceExceptionEventArgs e)
            {
                if (e.Exception is ParseException && Environment.CurrentManagedThreadId == thread)
                {
                    count++;
                }
            }

            AppDomain.CurrentDomain.FirstChanceException += OnException;
            try
            {
                action();
            }
            finally
            {
                AppDomain.CurrentDomain.FirstChanceException -= OnException;
            }
            return count;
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

        private static Rule CreateRuleWithOutput(string name, string expression, string outputExpression)
        {
            return new Rule {
                RuleName = name,
                Expression = expression,
                Actions = new RuleActions {
                    OnSuccess = new ActionInfo {
                        Name = "OutputExpression",
                        Context = new Dictionary<string, object> { { "expression", outputExpression } }
                    }
                }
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

    // Runs a callback whenever its full name is read.
    public class CacheKeyCallbackType : TypeDelegator
    {
        private readonly Action _callback;

        public CacheKeyCallbackType(Type type, Action callback) : base(type)
        {
            _callback = callback;
        }

        public override string FullName
        {
            get
            {
                _callback();
                return base.FullName;
            }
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

            public static int Unit(int age) => 1;
        }
    }

    public static class CacheKeyScopeB
    {
        // Not static, so that it can be the type of an input.
        public class CacheKeyLimits
        {
            public static int Max(int age) => 2;

            public static string Unit(int age) => "years";
        }
    }

    // Not static, so that it can be the type of an input.
    public class CacheKeyLate
    {
        // The return type is the same as that of an expression that cannot be parsed.
        public static object Text(int age) => $"{age} years";

        public static bool IsAdult(int age) => age >= 18;
    }
}

// These two have no namespace, so that their full names only differ in the prefix.
public class CacheKeyItem
{
}

public class Big_CacheKeyItem
{
}
