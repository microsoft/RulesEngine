// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.ExpressionBuilders;
using RulesEngine.Models;
using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace RulesEngine.UnitTest
{
    // Runs on its own after the other tests, because the two threads collide far less often when all cores are busy.
    [CollectionDefinition(nameof(RuleExpressionParserConcurrencyTest), DisableParallelization = true)]
    [Collection(nameof(RuleExpressionParserConcurrencyTest))]
    [Trait("Category", "Unit")]
    [ExcludeFromCodeCoverage]
    public class RuleExpressionParserConcurrencyTest
    {
        public class Input<T>
        {
            public bool IsValid() => true;
        }

        /// <summary>
        /// A custom type at which two threads wait for each other. The parser asks every custom type for its interfaces
        /// shortly before it caches a new config, so both threads cache their config at almost the same time.
        /// </summary>
        private class MeetingPoint : TypeDelegator
        {
            private int _arrived;

            public MeetingPoint() : base(typeof(object)) { }

            public override Type[] GetInterfaces()
            {
                Interlocked.Increment(ref _arrived);
                // The limit ends the wait if the other thread does not come, for example because it waits for a lock.
                SpinUntil(() => Volatile.Read(ref _arrived) >= 2, maxSpins: 1000000);
                return base.GetInterfaces();
            }
        }

        private class Attempt
        {
            private readonly MeetingPoint _meetingPoint = new MeetingPoint();
            private readonly ReSettings _settings = new ReSettings { EnableAssemblyScanning = false };
            private readonly RuleExpressionParser _parser;

            public Attempt()
            {
                _parser = new RuleExpressionParser(_settings);
            }

            public volatile bool OtherThreadIsDone;

            public void ReplaceCustomTypes(Type inputType)
            {
                _settings.CustomTypes = new[] { inputType, _meetingPoint };
                _parser.Parse("true", Array.Empty<ParameterExpression>(), typeof(bool));
            }

            public void CallMethodOfCurrentType()
            {
                var input = Expression.Parameter(_settings.CustomTypes[0], "input");
                _parser.Parse("input.IsValid()", new[] { input }, typeof(bool));
            }
        }

        // Null when the test is over.
        private volatile Attempt _attempt = new Attempt();

        [Fact]
        public async Task Parse_CustomTypesReplacedByTwoThreads_UsesConfigOfCurrentTypes()
        {
            var otherThread = Task.Factory.StartNew(() => {
                for (var attempt = _attempt; attempt != null; attempt = _attempt)
                {
                    attempt.ReplaceCustomTypes(typeof(Input<string>));
                    attempt.OtherThreadIsDone = true;
                    SpinUntil(() => _attempt != attempt);
                }
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

            try
            {
                // The threads rarely collide, so they try again with a new parser until the time is up.
                var watch = Stopwatch.StartNew();
                while (watch.ElapsedMilliseconds < 1000 && !otherThread.IsCompleted)
                {
                    var attempt = _attempt;
                    attempt.ReplaceCustomTypes(typeof(Input<int>));
                    SpinUntil(() => attempt.OtherThreadIsDone || otherThread.IsCompleted);

                    // Throws "Method ... is not accessible" when the parser cached the config of the other types.
                    attempt.CallMethodOfCurrentType();
                    _attempt = new Attempt();
                }
            }
            finally
            {
                _attempt = null;
            }
            await otherThread;
        }

        /// <summary>
        /// Waits without blocking, because a blocked thread wakes up too late to collide with the other one. The rare
        /// yield lets the other thread run when there is no free core for it.
        /// </summary>
        private static void SpinUntil(Func<bool> condition, int maxSpins = int.MaxValue)
        {
            for (var i = 1; !condition() && i < maxSpins; i++)
            {
                if (i % 20000 == 0)
                {
                    Thread.Yield();
                }
            }
        }
    }
}
