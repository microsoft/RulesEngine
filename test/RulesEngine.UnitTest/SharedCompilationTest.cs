// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.Exceptions;
using RulesEngine.HelperFunctions;
using RulesEngine.Models;
using System;
using System.Collections;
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
    public class SharedCompilationTest
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

        /// <summary>
        /// Rules that report when the engine starts compiling them and can hold the compilation until released.
        /// The engine enumerates the rules of a registered workflow only to compile them.
        /// </summary>
        private sealed class ObservedRules : IEnumerable<Rule>
        {
            private readonly Rule[] _rules;
            private int _compilations;
            private volatile bool _registered;

            public ObservedRules(params Rule[] rules) => _rules = rules;

            public int Compilations => _compilations;
            public ManualResetEventSlim Started { get; } = new ManualResetEventSlim();
            public ManualResetEventSlim Release { get; } = new ManualResetEventSlim();
            public void SetRegistered() => _registered = true;

            public IEnumerator<Rule> GetEnumerator()
            {
                if (_registered)
                {
                    Interlocked.Increment(ref _compilations);
                    Started.Set();
                    Release.Wait(Timeout);
                }
                return _rules.AsEnumerable().GetEnumerator();
            }

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }

        private static RulesEngine CreateEngine(ObservedRules rules, ReSettings settings = null)
        {
            var engine = new RulesEngine(new[] { new Workflow { WorkflowName = "wf", Rules = rules } }, settings);
            rules.SetRegistered();
            return engine;
        }

        // Dedicated threads: the calls block on purpose and must all be running at once.
        private static (Thread[] threads, Task<string>[] calls) StartCalls(RulesEngine engine, int count)
        {
            var started = Enumerable.Range(0, count).Select(_ => {
                var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                var thread = new Thread(() => {
                    try
                    {
                        completion.SetResult(ExecuteAsync(engine).GetAwaiter().GetResult());
                    }
                    catch (Exception ex)
                    {
                        completion.SetException(ex);
                    }
                }) { IsBackground = true };
                thread.Start();
                return (thread, completion.Task);
            }).ToArray();
            return (started.Select(c => c.thread).ToArray(), started.Select(c => c.Task).ToArray());
        }

        // One thread is held inside the compilation; the others are waiting for it once they all block.
        private static void ReleaseWhenAllWait(ObservedRules rules, Thread[] threads)
        {
            Assert.True(rules.Started.Wait(Timeout));
            Assert.True(SpinWait.SpinUntil(() => threads.All(t => (t.ThreadState & ThreadState.WaitSleepJoin) != 0), Timeout));
            rules.Release.Set();
        }

        private static Task RunOnThreads(int count, Action<int> action)
        {
            return Task.WhenAll(Enumerable.Range(0, count).Select(i =>
                Task.Factory.StartNew(() => action(i), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)));
        }

        private static async Task<string> ExecuteAsync(RulesEngine engine)
        {
            var results = await engine.ExecuteAllRulesAsync("wf", 1);
            return results.Single().Rule.RuleName;
        }

        [Fact]
        public async Task SimultaneousFirstCalls_CompileOnce()
        {
            var rules = new ObservedRules(new Rule { RuleName = "v1", Expression = "true" });
            var engine = CreateEngine(rules);

            var (threads, calls) = StartCalls(engine, 8);
            ReleaseWhenAllWait(rules, threads);

            Assert.All(await Task.WhenAll(calls), name => Assert.Equal("v1", name));
            Assert.Equal(1, rules.Compilations);
        }

        [Fact]
        public async Task SimultaneousFirstCalls_GetTheirOwnCompilationError_AndLaterCallsTryAgain()
        {
            var rules = new ObservedRules(new Rule { RuleName = "broken", Expression = "input1.Nope" });
            var engine = CreateEngine(rules, new ReSettings { EnableExceptionAsErrorMessage = false });

            var (threads, calls) = StartCalls(engine, 4);
            ReleaseWhenAllWait(rules, threads);

            foreach (var call in calls)
            {
                var exception = await Assert.ThrowsAsync<RuleException>(() => call);
                // Throws when another caller already did this to the same object.
                exception.Data.Add("requestId", 1);
            }
            // The shared compilation, and one more for each of the three calls that waited for it.
            Assert.Equal(4, rules.Compilations);

            await Assert.ThrowsAsync<RuleException>(() => ExecuteAsync(engine));
            Assert.Equal(5, rules.Compilations);

            engine.AddOrUpdateWorkflow(new Workflow { WorkflowName = "wf", Rules = new[] { new Rule { RuleName = "fixed", Expression = "true" } } });
            Assert.Equal("fixed", await ExecuteAsync(engine));
        }

        [Fact]
        public async Task WorkflowUpdatedWhileCompiling_IsUsedByLaterCalls()
        {
            var rules = new ObservedRules(new Rule { RuleName = "v1", Expression = "true" });
            var engine = CreateEngine(rules);

            var callBeforeUpdate = StartCalls(engine, 1).calls.Single();
            Assert.True(rules.Started.Wait(Timeout));
            var updatedRules = new ObservedRules(new Rule { RuleName = "v2", Expression = "true" });
            updatedRules.Release.Set();
            engine.AddOrUpdateWorkflow(new Workflow { WorkflowName = "wf", Rules = updatedRules });
            updatedRules.SetRegistered();

            // Does not wait for, or get the result of, the compilation of v1 that is still held.
            Assert.Equal("v2", await StartCalls(engine, 1).calls.Single().WaitAsync(Timeout));

            rules.Release.Set();
            Assert.Equal("v1", await callBeforeUpdate);
            Assert.Equal("v2", await ExecuteAsync(engine));
            // The compiled rules of v1, which were finished last, did not replace those of v2.
            Assert.Equal(1, updatedRules.Compilations);
        }

        [Fact]
        public async Task WorkflowUpdatedDuringCalls_EveryCallRunsOneVersionThatIsNotOlderThanTheCall()
        {
            static Workflow CreateVersion(int version) => new Workflow {
                WorkflowName = "wf",
                GlobalParams = new[] { new ScopedParam { Name = "global1", Expression = $"{version}" } },
                Rules = new[] { new Rule { RuleName = $"{version}", Expression = "true" } }
            };
            const int lastVersion = 5000;
            var engine = new RulesEngine(new[] { CreateVersion(0) });
            var registered = 0;

            await RunOnThreads(5, thread => {
                if (thread == 0)
                {
                    for (var version = 1; version <= lastVersion; version++)
                    {
                        engine.AddOrUpdateWorkflow(CreateVersion(version));
                        Volatile.Write(ref registered, version);
                    }
                    return;
                }

                int oldest;
                do
                {
                    oldest = Volatile.Read(ref registered);
                    var result = engine.ExecuteAllRulesAsync("wf", 1).AsTask().GetAwaiter().GetResult().Single();
                    Assert.InRange(int.Parse(result.Rule.RuleName), oldest, lastVersion);
                    Assert.Equal(result.Rule.RuleName, $"{result.Inputs["global1"]}");
                } while (oldest < lastVersion);
            });
        }

        [Fact]
        public async Task WorkflowUpdatedWhileGlobalParamsAreEvaluated_ResultsAreOfTheFirstVersion()
        {
            var engine = new RulesEngine(new[] {
                new Workflow {
                    WorkflowName = "wf",
                    GlobalParams = new[] { new ScopedParam { Name = "global1", Expression = "FailingGlobalParam.Evaluate()" } },
                    Rules = new[] { new Rule { RuleName = "v1", Expression = "global1 == 1" } }
                }
            }, new ReSettings { CustomTypes = new[] { typeof(FailingGlobalParam) } });
            FailingGlobalParam.BeforeFailing = () => engine.AddOrUpdateWorkflow(
                new Workflow { WorkflowName = "wf", Rules = new[] { new Rule { RuleName = "v2", Expression = "true" } } });

            var result = (await engine.ExecuteAllRulesAsync("wf", 1)).Single();

            Assert.Equal("v1", result.Rule.RuleName);
            Assert.Equal("Error while executing scoped params for rule `v1` - no value", result.ExceptionMessage);
            Assert.Equal("v2", await ExecuteAsync(engine));
        }

        public static class FailingGlobalParam
        {
            internal static Action BeforeFailing { get; set; }

            public static int Evaluate()
            {
                BeforeFailing();
                throw new InvalidOperationException("no value");
            }
        }

        [Fact]
        public async Task FinishedCompilation_IsOnlyKeptInTheCache()
        {
            var rules = new ObservedRules(new Rule { RuleName = "v1", Expression = "true" });
            rules.Release.Set();
            var engine = CreateEngine(rules, new ReSettings { CacheConfig = new MemCacheConfig { SizeLimit = 0 } });
            engine.AddWorkflow(new Workflow { WorkflowName = "other", Rules = new[] { new Rule { RuleName = "r1", Expression = "true" } } });

            await ExecuteAsync(engine);
            await engine.ExecuteAllRulesAsync("other", 1);
            await ExecuteAsync(engine);

            // The second workflow evicted the first one.
            Assert.Equal(2, rules.Compilations);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task SimultaneousCallsWithAFullCache_Succeed(bool executeAction)
        {
            var workflows = Enumerable.Range(0, 6).Select(i => new Workflow {
                WorkflowName = $"wf{i}",
                Rules = new[] { new Rule { RuleName = "r1", Expression = $"input1 > {i}" } }
            }).ToArray();

            for (var round = 0; round < 50; round++)
            {
                // The cache holds one workflow, so the threads evict what the others are about to use.
                var engine = new RulesEngine(workflows, new ReSettings { CacheConfig = new MemCacheConfig { SizeLimit = 0 } });
                using var start = new Barrier(12);
                await RunOnThreads(start.ParticipantCount, thread => {
                    var workflowName = $"wf{thread % workflows.Length}";
                    start.SignalAndWait();
                    for (var i = 0; i < 5; i++)
                    {
                        var results = executeAction
                            ? engine.ExecuteActionWorkflowAsync(workflowName, "r1", new[] { new RuleParameter("input1", 100) }).AsTask().GetAwaiter().GetResult().Results
                            : engine.ExecuteAllRulesAsync(workflowName, 100).AsTask().GetAwaiter().GetResult();
                        Assert.True(results.Single().IsSuccess);
                    }
                });
            }
        }
    }
}
