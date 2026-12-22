// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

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
    public class AutoRegisterInputTypeConcurrencyTest
    {
        public class Input<T>
        {
            public bool IsValid() => true;
        }

        [Fact]
        public async Task ExecuteAllRulesAsync_ConcurrentFirstCallsWithDifferentInputTypes_RegisterAllTypes()
        {
            var inputs = new object[] { new Input<int>(), new Input<long>(), new Input<string>(), new Input<bool>() };

            // Only the first calls of an engine register types, so every attempt needs a new engine.
            for (var attempt = 0; attempt < 50; attempt++)
            {
                var workflows = inputs.Select((_, i) => new Workflow {
                    WorkflowName = $"Workflow{i}",
                    Rules = new List<Rule> { new Rule { RuleName = "CallsInputMethod", Expression = "input1.IsValid()" } }
                }).ToArray();
                var engine = new RulesEngine(workflows, new ReSettings { EnableAssemblyScanning = false });

                using var barrier = new Barrier(inputs.Length);
                // Dedicated threads: the thread pool may be too small to run all participants of the barrier at once.
                var calls = inputs.Select((input, i) => Task.Factory.StartNew(() => {
                    barrier.SignalAndWait();
                    return engine.ExecuteAllRulesAsync($"Workflow{i}", input).AsTask().GetAwaiter().GetResult();
                }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default));

                var results = await Task.WhenAll(calls);

                Assert.All(results, result => {
                    Assert.True(string.IsNullOrEmpty(result[0].ExceptionMessage), $"Attempt {attempt}: {result[0].ExceptionMessage}");
                    Assert.True(result[0].IsSuccess);
                });
            }
        }
    }
}
