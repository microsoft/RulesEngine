// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.Interfaces;
using RulesEngine.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace RulesEngine.UnitTest
{
    [Trait("Category", "Unit")]
    [ExcludeFromCodeCoverage]
    public class ExecuteRuleTest
    {
        public class Order
        {
            public int Amount { get; set; }
            public List<int> Items { get; set; } = new List<int>();
        }

        private static Workflow GetWorkflow() => new Workflow {
            WorkflowName = "orders",
            GlobalParams = new[] { new ScopedParam { Name = "limit", Expression = "100" } },
            Rules = new[] {
                new Rule {
                    RuleName = "UnderLimit",
                    Expression = "input1.Amount < limit",
                    ErrorMessage = "Amount $(input1.Amount) is over the limit",
                    Actions = new RuleActions {
                        OnSuccess = new ActionInfo {
                            Name = "OutputExpression",
                            Context = new Dictionary<string, object> { { "expression", "input1.Amount * 2" } }
                        }
                    }
                },
                new Rule {
                    // Throws when evaluated: the list is empty.
                    RuleName = "FirstItemIsPositive",
                    Expression = "input1.Items[0] > 0"
                },
                new Rule { RuleName = "Disabled", Expression = "true", Enabled = false },
                new Rule {
                    RuleName = "Nested",
                    Operator = "And",
                    Rules = new[] {
                        new Rule { RuleName = "NestedA", Expression = "input1.Amount > 0" },
                        new Rule { RuleName = "NestedB", Expression = "input1.Amount < 1000" }
                    }
                }
            }
        };

        private static RulesEngine GetEngine(ReSettings settings = null)
        {
            var engine = new RulesEngine(settings ?? new ReSettings());
            engine.AddWorkflow(GetWorkflow());
            return engine;
        }

        [Fact]
        public async Task ExecuteRuleAsync_EvaluatesOnlyTheNamedRule()
        {
            // With exceptions thrown, evaluating FirstItemIsPositive would fail the whole call.
            var engine = GetEngine(new ReSettings { EnableExceptionAsErrorMessage = false });

            var result = await engine.ExecuteRuleAsync("orders", "UnderLimit", new Order { Amount = 50 });

            Assert.Equal("UnderLimit", result.Rule.RuleName);
            Assert.True(result.IsSuccess);
            await Assert.ThrowsAnyAsync<Exception>(async () => await engine.ExecuteAllRulesAsync("orders", new Order { Amount = 50 }));
        }

        [Fact]
        public async Task ExecuteRuleAsync_ReturnsTheSameResultAsTheMatchingEntryOfExecuteAllRulesAsync()
        {
            var engine = GetEngine();
            var order = new Order { Amount = 500 };

            var single = await engine.ExecuteRuleAsync("orders", "UnderLimit", order);
            var all = await engine.ExecuteAllRulesAsync("orders", order);
            var fromAll = all.Single(r => r.Rule.RuleName == "UnderLimit");

            Assert.Equal(fromAll.IsSuccess, single.IsSuccess);
            Assert.Equal(fromAll.ExceptionMessage, single.ExceptionMessage);
            Assert.Equal("Amount 500 is over the limit", single.ExceptionMessage);
            Assert.False(single.IsSuccess);
        }

        [Fact]
        public async Task ExecuteRuleAsync_WithNamedRuleParameters_Works()
        {
            var engine = GetEngine();

            var result = await engine.ExecuteRuleAsync("orders", "UnderLimit", new RuleParameter("input1", new Order { Amount = 5 }));

            Assert.True(result.IsSuccess);
        }

        [Fact]
        public async Task ExecuteRuleAsync_ReturnsTheResultsOfNestedRules()
        {
            var engine = GetEngine();

            var result = await engine.ExecuteRuleAsync("orders", "Nested", new Order { Amount = 5000 });

            Assert.False(result.IsSuccess);
            Assert.Equal(2, result.ChildResults.Count());
            Assert.True(result.ChildResults.Single(c => c.Rule.RuleName == "NestedA").IsSuccess);
            Assert.False(result.ChildResults.Single(c => c.Rule.RuleName == "NestedB").IsSuccess);
        }

        [Theory]
        [InlineData(true, true)]
        [InlineData(false, false)]
        public async Task ExecuteRuleAsync_RunsTheActionOnlyWhenAutoExecuteActionsIsTrue(bool autoExecuteActions, bool expectActionResult)
        {
            var engine = GetEngine(new ReSettings { AutoExecuteActions = autoExecuteActions });

            var result = await engine.ExecuteRuleAsync("orders", "UnderLimit", new Order { Amount = 21 });

            Assert.Equal(expectActionResult, result.ActionResult != null);
            if (expectActionResult)
            {
                Assert.Equal(42, result.ActionResult.Output);
            }
        }

        [Theory]
        [InlineData("DoesNotExist")]
        [InlineData("Disabled")]
        [InlineData("NestedA")]
        public async Task ExecuteRuleAsync_WithAnUnknownDisabledOrNestedRuleName_ThrowsArgumentException(string ruleName)
        {
            var engine = GetEngine();

            var ex = await Assert.ThrowsAsync<ArgumentException>(async () => await engine.ExecuteRuleAsync("orders", ruleName, new Order()));

            Assert.Contains($"does not contain any rule named `{ruleName}`", ex.Message);
        }

        [Fact]
        public async Task ExecuteRuleAsync_WithAnUnknownWorkflow_ThrowsArgumentException()
        {
            var engine = GetEngine();

            await Assert.ThrowsAsync<ArgumentException>(async () => await engine.ExecuteRuleAsync("missing", "UnderLimit", new Order()));
        }

        [Fact]
        public async Task ExecuteRuleAsync_FindsRulesInjectedFromAnotherWorkflow()
        {
            var engine = new RulesEngine(new ReSettings());
            engine.AddWorkflow(
                new Workflow { WorkflowName = "shared", Rules = new[] { new Rule { RuleName = "Positive", Expression = "input1.Amount > 0" } } },
                new Workflow { WorkflowName = "main", WorkflowsToInject = new[] { "shared" }, Rules = new[] { new Rule { RuleName = "Own", Expression = "true" } } });

            var result = await engine.ExecuteRuleAsync("main", "Positive", new Order { Amount = 1 });

            Assert.True(result.IsSuccess);
        }

        [Fact]
        public async Task ExecuteRuleAsync_ObservesCancellation()
        {
            var engine = GetEngine();
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
                await engine.ExecuteRuleAsync("orders", "UnderLimit", new[] { new RuleParameter("input1", new Order()) }, cts.Token));
        }

        [Fact]
        public async Task ExecuteRuleAsync_IsAvailableThroughIRulesEngine()
        {
            IRulesEngine engine = GetEngine();

            var result = await engine.ExecuteRuleAsync("orders", "UnderLimit", new Order { Amount = 1 });

            Assert.True(result.IsSuccess);
        }
    }
}
