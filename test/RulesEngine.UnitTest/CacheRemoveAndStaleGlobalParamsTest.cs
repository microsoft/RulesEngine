// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.Models;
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
    public class CacheRemoveAndStaleGlobalParamsTest
    {
        [Fact]
        public async Task AddOrUpdateWorkflow_RemovingGlobalParams_ClearsStaleGlobalParamsDelegate()
        {
            var workflowV1 = new Workflow
            {
                WorkflowName = "DynamicGlobalsWorkflow",
                GlobalParams = new List<ScopedParam>
                {
                    new ScopedParam { Name = "bonus", Expression = "input1.Value * 2" }
                },
                Rules = new List<Rule>
                {
                    new Rule { RuleName = "Rule1", Expression = "bonus > 10" }
                }
            };

            var engine = new RulesEngine(new[] { workflowV1 });

            var resV1 = await engine.ExecuteAllRulesAsync("DynamicGlobalsWorkflow",
                new RuleParameter("input1", new { Value = 10 }));
            Assert.True(resV1[0].IsSuccess);
            Assert.True(resV1[0].Inputs.ContainsKey("bonus"));

            // Update workflow to remove GlobalParams completely.
            var workflowV2 = new Workflow
            {
                WorkflowName = "DynamicGlobalsWorkflow",
                GlobalParams = null,
                Rules = new List<Rule>
                {
                    new Rule { RuleName = "Rule1", Expression = "input1.Value > 5" }
                }
            };

            engine.AddOrUpdateWorkflow(workflowV2);

            var resV2 = await engine.ExecuteAllRulesAsync("DynamicGlobalsWorkflow",
                new RuleParameter("input1", new { Value = 10 }));
            Assert.True(resV2[0].IsSuccess);
            Assert.False(resV2[0].Inputs.ContainsKey("bonus"));
        }

        private static void AddCompiledWorkflow(RulesCache cache, string key, string workflowName)
        {
            cache.AddOrUpdateCompiledWorkflow(key, CompileWorkflow(cache, workflowName));
        }

        private static CompiledWorkflow CompileWorkflow(RulesCache cache, string workflowName)
        {
            cache.GetWorkflow(workflowName, out var version);
            return new CompiledWorkflow(workflowName, version,
                new Dictionary<string, (Rule, RuleFunc<RuleResultTree>)>(), _ => new Dictionary<string, object>());
        }

        private static bool IsUpToDate(RulesCache cache, string key, string workflowName)
        {
            return cache.TryGetCompiledWorkflow(key, workflowName, out var compiledWorkflow)
                && ReferenceEquals(compiledWorkflow, cache.GetCompiledWorkflow(key));
        }

        [Fact]
        public void RulesCache_RemoveWorkflow_DoesNotEvictOtherWorkflowWithSameNamePrefix()
        {
            var cache = new RulesCache(new ReSettings());
            var wfOrder = new Workflow { WorkflowName = "Order" };
            var wfOrderApproval = new Workflow { WorkflowName = "OrderApproval" };

            cache.AddOrUpdateWorkflows("Order", wfOrder);
            cache.AddOrUpdateWorkflows("OrderApproval", wfOrderApproval);

            AddCompiledWorkflow(cache, "Order-input1_Object", "Order");
            AddCompiledWorkflow(cache, "OrderApproval-input1_Object", "OrderApproval");

            Assert.True(IsUpToDate(cache, "Order-input1_Object", "Order"));
            Assert.True(IsUpToDate(cache, "OrderApproval-input1_Object", "OrderApproval"));

            cache.Remove("Order");

            Assert.False(IsUpToDate(cache, "Order-input1_Object", "Order"));
            // "OrderApproval" must still have its compiled rules cached and up-to-date.
            Assert.True(IsUpToDate(cache, "OrderApproval-input1_Object", "OrderApproval"));
        }

        [Fact]
        public void RulesCache_RemoveWorkflow_DoesNotEvictWorkflowNamedWithRemovedNameAndHyphen()
        {
            // Compiled keys are "{workflow}-{params}", so "A-B-input1_Object" also starts with "A-".
            var cache = new RulesCache(new ReSettings());
            cache.AddOrUpdateWorkflows("A", new Workflow { WorkflowName = "A" });
            cache.AddOrUpdateWorkflows("A-B", new Workflow { WorkflowName = "A-B" });

            AddCompiledWorkflow(cache, "A-input1_Object", "A");
            AddCompiledWorkflow(cache, "A-input1_Object-input2_Object", "A");
            AddCompiledWorkflow(cache, "A-B-input1_Object", "A-B");

            cache.Remove("A");

            Assert.Null(cache.GetCompiledWorkflow("A-input1_Object"));
            Assert.Null(cache.GetCompiledWorkflow("A-input1_Object-input2_Object"));
            Assert.NotNull(cache.GetCompiledWorkflow("A-B-input1_Object").EvaluateGlobalParams);
            Assert.True(IsUpToDate(cache, "A-B-input1_Object", "A-B"));

            cache.Remove("A-B");

            Assert.Null(cache.GetCompiledWorkflow("A-B-input1_Object"));
        }

        [Theory]
        [InlineData("update")]
        [InlineData("remove")]
        [InlineData("clear")]
        [InlineData("remove and add again")]
        public void RulesCache_WorkflowChangedWhileCompiling_DoesNotKeepTheOutdatedRules(string change)
        {
            var cache = new RulesCache(new ReSettings());
            var workflow = new Workflow { WorkflowName = "wf" };
            cache.AddOrUpdateWorkflows("wf", workflow);
            var outdated = CompileWorkflow(cache, "wf");

            switch (change)
            {
                case "clear":
                    cache.Clear();
                    break;
                case "remove":
                    cache.Remove("wf");
                    break;
                case "remove and add again":
                    cache.Remove("wf");
                    cache.AddOrUpdateWorkflows("wf", workflow);
                    break;
                default:
                    cache.AddOrUpdateWorkflows("wf", workflow);
                    break;
            }
            cache.AddOrUpdateCompiledWorkflow("key", outdated);

            Assert.Null(cache.GetCompiledWorkflow("key"));
        }

        [Fact]
        public async Task RulesCache_WorkflowRemovedWhileStoringItsCompiledRules_KeepsNothing()
        {
            const int rounds = 20000;
            var cache = new RulesCache(new ReSettings());
            var workflow = new Workflow { WorkflowName = "wf" };
            CompiledWorkflow compiledWorkflow = null;
            var kept = 0;
            using var barrier = new Barrier(2);

            // Both threads act on the same workflow at the same moment, then one of them checks what is left.
            var remove = Task.Factory.StartNew(() => {
                for (var i = 0; i < rounds; i++)
                {
                    cache.AddOrUpdateWorkflows("wf", workflow);
                    compiledWorkflow = CompileWorkflow(cache, "wf");
                    barrier.SignalAndWait();
                    cache.Remove("wf");
                    barrier.SignalAndWait();
                    kept += cache.GetCompiledWorkflow("key") == null ? 0 : 1;
                }
            }, TaskCreationOptions.LongRunning);
            var store = Task.Factory.StartNew(() => {
                for (var i = 0; i < rounds; i++)
                {
                    barrier.SignalAndWait();
                    cache.AddOrUpdateCompiledWorkflow("key", compiledWorkflow);
                    barrier.SignalAndWait();
                }
            }, TaskCreationOptions.LongRunning);
            await Task.WhenAll(remove, store);

            Assert.Equal(0, kept);
        }

        [Fact]
        public void RulesCache_EveryRegistration_HasItsOwnVersion()
        {
            var cache = new RulesCache(new ReSettings());
            var workflow = new Workflow { WorkflowName = "wf" };
            var versions = new long[4][];

            Parallel.For(0, versions.Length, i => {
                var workflowName = $"wf{i}";
                versions[i] = new long[50000];
                for (var j = 0; j < versions[i].Length; j++)
                {
                    cache.AddOrUpdateWorkflows(workflowName, workflow);
                    cache.GetWorkflow(workflowName, out versions[i][j]);
                    cache.Remove(workflowName);
                }
            });

            Assert.Equal(versions.Sum(v => v.Length), versions.SelectMany(v => v).Distinct().Count());
        }

        [Fact]
        public async Task AddOrUpdateWorkflow_GlobalParamsFailingToCompile_ClearsStaleGlobalParamsDelegate()
        {
            var workflowV1 = new Workflow
            {
                WorkflowName = "BrokenGlobalsWorkflow",
                GlobalParams = new List<ScopedParam>
                {
                    new ScopedParam { Name = "bonus", Expression = "input1.Value * 2" }
                },
                Rules = new List<Rule>
                {
                    new Rule { RuleName = "Rule1", Expression = "bonus > 10" }
                }
            };

            var engine = new RulesEngine(new[] { workflowV1 });
            var resV1 = await engine.ExecuteAllRulesAsync("BrokenGlobalsWorkflow",
                new RuleParameter("input1", new { Value = 10 }));
            Assert.True(resV1[0].Inputs.ContainsKey("bonus"));

            // V2's global param no longer compiles; V1's compiled delegate must not keep running.
            var workflowV2 = new Workflow
            {
                WorkflowName = "BrokenGlobalsWorkflow",
                GlobalParams = new List<ScopedParam>
                {
                    new ScopedParam { Name = "other", Expression = "input1.DoesNotExist * 2" }
                },
                Rules = new List<Rule>
                {
                    new Rule { RuleName = "Rule1", Expression = "other > 10" }
                }
            };
            engine.AddOrUpdateWorkflow(workflowV2);

            var resV2 = await engine.ExecuteAllRulesAsync("BrokenGlobalsWorkflow",
                new RuleParameter("input1", new { Value = 10 }));
            Assert.False(resV2[0].IsSuccess);
            Assert.False(resV2[0].Inputs.ContainsKey("bonus"));
        }
    }
}
