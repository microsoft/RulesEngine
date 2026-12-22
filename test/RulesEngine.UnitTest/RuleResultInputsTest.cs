// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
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
            var results = new List<RuleResultTree>();
            for (var i = 0; i < 20000; i++)
            {
                results.Add((await engine.ExecuteAllRulesAsync("wf", 5)).Single());
            }

            // All threads read the same result at the same time.
            using var barrier = new Barrier(3);
            Task<T[]> ReadAll<T>(Func<RuleResultTree, T> read) => Task.Factory.StartNew(() => {
                try
                {
                    return results.Select(result => {
                        barrier.SignalAndWait();
                        return read(result);
                    }).ToArray();
                }
                finally
                {
                    // If one thread fails, the others must not wait for it.
                    barrier.RemoveParticipant();
                }
            }, TaskCreationOptions.LongRunning);

            var inputs = ReadAll(result => result.Inputs);
            var sameInputs = ReadAll(result => result.Inputs);
            var globals = ReadAll(result => result.TryGetInput("global1", out var value) ? value : null);

            Assert.All((await inputs).Zip(await sameInputs), pair => Assert.Same(pair.First, pair.Second));
            Assert.All(await inputs, Assert.NotNull);
            Assert.All(await globals, value => Assert.Equal(6, value));
        }

        [Fact]
        public async Task Inputs_Replaced_AreNotBuiltAgain()
        {
            var result = (await CreateEngine(new Rule { RuleName = "r1", Expression = "input1 == 5" }).ExecuteAllRulesAsync("wf", 5)).Single();

            result.Inputs = null;
            Assert.Null(result.Inputs);
            Assert.False(result.TryGetInput("input1", out _));

            var replacement = new Dictionary<string, object> { ["other"] = 1 };
            result.Inputs = replacement;
            Assert.Same(replacement, result.Inputs);
            Assert.False(result.TryGetInput("input1", out _));
            Assert.True(result.TryGetInput("other", out _));
        }

        [Fact]
        public void Inputs_RemovedInput_IsNotKeptInMemoryByTheResult()
        {
            var (result, input) = ExecuteAndRemoveInput();

            for (var i = 0; i < 20 && input.IsAlive; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
            Assert.False(input.IsAlive);
            Assert.DoesNotContain("input1", result.Inputs.Keys);
        }

        // Not inlined, so that no local variable of the test refers to the input.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static (RuleResultTree result, WeakReference input) ExecuteAndRemoveInput()
        {
            var engine = new RulesEngine(new[] {
                new Workflow { WorkflowName = "wf", Rules = new[] { new Rule { RuleName = "r1", Expression = "input1 != null" } } }
            });
            var input = new object();
            var result = engine.ExecuteAllRulesAsync("wf", input).AsTask().GetAwaiter().GetResult().Single();
            Assert.True(result.Inputs.Remove("input1"));
            return (result, new WeakReference(input));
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
        public async Task DuplicateInputNames_FailAParentRule()
        {
            var engine = new RulesEngine(new[] {
                new Workflow {
                    WorkflowName = "wf",
                    Rules = new[] {
                        new Rule { RuleName = "parent", Operator = "Or", Rules = new[] { new Rule { RuleName = "child", Expression = "true" } } }
                    }
                }
            });

            var result = (await engine.ExecuteAllRulesAsync("wf", new RuleParameter("input1", 1), new RuleParameter("input1", 2))).Single();

            Assert.False(result.IsSuccess);
            Assert.StartsWith("Error while executing rule : parent - An item with the same key has already been added", result.ExceptionMessage);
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
