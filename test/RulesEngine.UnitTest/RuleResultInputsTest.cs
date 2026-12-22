// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.Models;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace RulesEngine.UnitTest
{
    [Trait("Category", "Unit")]
    [ExcludeFromCodeCoverage]
    public class RuleResultInputsTest
    {
        private static RulesEngine CreateEngine(params Rule[] rules)
        {
            return new RulesEngine(new[] {
                new Workflow {
                    WorkflowName = "wf",
                    GlobalParams = new[] { new ScopedParam { Name = "global1", Expression = "input1 + 1" } },
                    Rules = rules
                }
            });
        }

        [Fact]
        public async Task Inputs_HoldInputsGlobalAndLocalParams()
        {
            var engine = CreateEngine(
                new Rule {
                    RuleName = "withLocal",
                    LocalParams = new[] { new ScopedParam { Name = "local1", Expression = "global1 * 2" } },
                    Expression = "local1 == 12"
                },
                new Rule { RuleName = "withoutLocal", Expression = "global1 == 6" });

            var results = await engine.ExecuteAllRulesAsync("wf", 5);

            Assert.All(results, result => Assert.True(result.IsSuccess, result.ExceptionMessage));
            Assert.Equal(new Dictionary<string, object> { ["input1"] = 5, ["global1"] = 6, ["local1"] = 12 }, results[0].Inputs);
            Assert.Equal(new Dictionary<string, object> { ["input1"] = 5, ["global1"] = 6 }, results[1].Inputs);
        }

        [Fact]
        public async Task Inputs_ChangedOnOneResult_StayTheSameOnTheOthers()
        {
            var engine = CreateEngine(
                new Rule { RuleName = "r1", Expression = "input1 == 5" },
                new Rule {
                    RuleName = "parent",
                    Operator = "And",
                    Rules = new[] { new Rule { RuleName = "child", Expression = "input1 == 5" } }
                });

            var results = await engine.ExecuteAllRulesAsync("wf", 5);
            results[0].Inputs["input1"] = "changed";
            results[0].Inputs.Add("added", 1);

            Assert.Equal("changed", results[0].Inputs["input1"]);
            foreach (var other in new[] { results[1], results[1].ChildResults.Single() })
            {
                Assert.Equal(5, other.Inputs["input1"]);
                Assert.DoesNotContain("added", other.Inputs.Keys);
            }
        }

        [Fact]
        public async Task Inputs_ReadByManyThreads_AreBuiltOnce()
        {
            var engine = CreateEngine(new Rule { RuleName = "r1", Expression = "input1 == 5" });
            for (var i = 0; i < 50; i++)
            {
                var result = (await engine.ExecuteAllRulesAsync("wf", 5)).Single();
                var seen = new Dictionary<string, object>[8];
                Parallel.For(0, seen.Length, t => seen[t] = result.Inputs);
                Assert.All(seen, inputs => Assert.Same(seen[0], inputs));
            }
        }

        [Theory]
        [InlineData(2)]
        [InlineData(20)]
        public async Task DuplicateInputNames_FailEveryRule(int inputCount)
        {
            var engine = new RulesEngine(new[] {
                new Workflow { WorkflowName = "wf", Rules = new[] { new Rule { RuleName = "r1", Expression = "true" } } }
            });
            var inputs = Enumerable.Range(1, inputCount - 1).Select(i => new RuleParameter($"input{i}", i))
                                   .Append(new RuleParameter("input1", 0)).ToArray();

            var result = (await engine.ExecuteAllRulesAsync("wf", inputs)).Single();

            Assert.False(result.IsSuccess);
            Assert.StartsWith("Error while executing rule : r1 - An item with the same key has already been added", result.ExceptionMessage);
            Assert.Empty(result.Inputs);
        }

        [Fact]
        public async Task ManyInputs_AreAllAvailable()
        {
            var engine = new RulesEngine(new[] {
                new Workflow { WorkflowName = "wf", Rules = new[] { new Rule { RuleName = "r1", Expression = "input1 + input20 == 21" } } }
            });

            var result = (await engine.ExecuteAllRulesAsync("wf", Enumerable.Range(1, 20).Cast<object>().ToArray())).Single();

            Assert.True(result.IsSuccess, result.ExceptionMessage);
            Assert.Equal(20, result.Inputs.Count);
            Assert.Equal(20, result.Inputs["input20"]);
        }
    }
}
