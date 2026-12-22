// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.Exceptions;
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
        public async Task SimultaneousFirstCalls_ShareACompilationError_AndLaterCallsTryAgain()
        {
            var rules = new ObservedRules(new Rule { RuleName = "broken", Expression = "input1.Nope" });
            var engine = CreateEngine(rules, new ReSettings { EnableExceptionAsErrorMessage = false });

            var (threads, calls) = StartCalls(engine, 4);
            ReleaseWhenAllWait(rules, threads);

            foreach (var call in calls)
            {
                await Assert.ThrowsAsync<RuleException>(() => call);
            }
            Assert.Equal(1, rules.Compilations);

            await Assert.ThrowsAsync<RuleException>(() => ExecuteAsync(engine));
            Assert.Equal(2, rules.Compilations);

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
            engine.AddOrUpdateWorkflow(new Workflow { WorkflowName = "wf", Rules = new[] { new Rule { RuleName = "v2", Expression = "true" } } });

            // Does not wait for, or get the result of, the compilation of v1 that is still held.
            Assert.Equal("v2", await StartCalls(engine, 1).calls.Single().WaitAsync(Timeout));

            rules.Release.Set();
            await callBeforeUpdate;
            Assert.Equal("v2", await ExecuteAsync(engine));
        }

        [Fact]
        public async Task WorkflowUpdatedRepeatedly_AlwaysUsesTheLastVersion()
        {
            var engine = new RulesEngine();
            for (var i = 0; i < 500; i++)
            {
                engine.AddOrUpdateWorkflow(new Workflow { WorkflowName = "wf", Rules = new[] { new Rule { RuleName = $"v{i}", Expression = "true" } } });
                Assert.Equal($"v{i}", await ExecuteAsync(engine));
            }
        }
    }
}
