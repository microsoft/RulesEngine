// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Dynamic.Core.CustomTypeProviders;
using System.Reflection;
using System.Threading.Tasks;
using Xunit;

namespace RulesEngine.UnitTest
{
    [DynamicLinqType]
    [ExcludeFromCodeCoverage]
    public static class Issue749ScannedType
    {
        public static bool IsSpecial(int value) => value == 42;
    }

    [Trait("Category", "Unit")]
    [ExcludeFromCodeCoverage]
    public class Issue749Test
    {
        public class Input<T>
        {
            public bool IsValid() => true;
        }

        /// <summary>
        /// A custom type that counts how often a <see cref="CustomTypeProvider"/> is built, because every new provider
        /// asks its types for their interfaces.
        /// </summary>
        private class ProviderCounter : TypeDelegator
        {
            public ProviderCounter() : base(typeof(object)) { }

            public int Count { get; private set; }

            public override Type[] GetInterfaces()
            {
                Count++;
                return base.GetInterfaces();
            }
        }

        [Fact]
        public void CustomTypeProvider_ScanningEnabled_IncludesDynamicLinqTypeMarkedType()
        {
            var provider = new CustomTypeProvider(Array.Empty<Type>(), enableAssemblyScanning: true);

            var allTypes = provider.GetCustomTypes();

            Assert.Contains(typeof(Issue749ScannedType), allTypes);
        }

        [Fact]
        public void CustomTypeProvider_ScanningDisabled_ExcludesDynamicLinqTypeMarkedType()
        {
            var provider = new CustomTypeProvider(Array.Empty<Type>(), enableAssemblyScanning: false);

            var allTypes = provider.GetCustomTypes();

            Assert.DoesNotContain(typeof(Issue749ScannedType), allTypes);
        }

        [Fact]
        public void CustomTypeProvider_ScanningDisabled_StillIncludesExplicitAndInputTypes()
        {
            var provider = new CustomTypeProvider(new[] { typeof(List<string>) }, enableAssemblyScanning: false);

            var allTypes = provider.GetCustomTypes();

            Assert.Contains(typeof(List<string>), allTypes);
            Assert.Contains(typeof(System.Linq.Enumerable), allTypes);
            Assert.Contains(typeof(System.Collections.IEnumerable), allTypes);
        }

        [Fact]
        public async Task ScanningDisabled_BasicRuleAndInputMethods_StillWork()
        {
            var workflow = new Workflow
            {
                WorkflowName = "wf",
                Rules = new[] {
                    new Rule {
                        RuleName = "R",
                        Expression = "input1.Value.ToString() == \"42\""
                    }
                }
            };

            var reSettings = new ReSettings { EnableAssemblyScanning = false };
            var engine = new RulesEngine(new[] { workflow }, reSettings);

            var result = await engine.ExecuteAllRulesAsync("wf",
                new RuleParameter("input1", new { Value = 42 }));

            Assert.True(result[0].IsSuccess);
        }

        [Fact]
        public async Task ScanningEnabled_DynamicLinqTypeStaticMethod_Resolves()
        {
            var workflow = new Workflow
            {
                WorkflowName = "wf",
                Rules = new[] {
                    new Rule {
                        RuleName = "R",
                        Expression = "Issue749ScannedType.IsSpecial(input1.Value)"
                    }
                }
            };

            var reSettings = new ReSettings { EnableAssemblyScanning = true };
            var engine = new RulesEngine(new[] { workflow }, reSettings);

            var result = await engine.ExecuteAllRulesAsync("wf",
                new RuleParameter("input1", new { Value = 42 }));

            Assert.True(result[0].IsSuccess);
        }

        [Fact]
        public async Task ScanningDisabled_TypeRegisteredExplicitly_StaticMethodResolves()
        {
            var workflow = new Workflow
            {
                WorkflowName = "wf",
                Rules = new[] {
                    new Rule {
                        RuleName = "R",
                        Expression = "Issue749ScannedType.IsSpecial(input1.Value)"
                    }
                }
            };

            var reSettings = new ReSettings {
                EnableAssemblyScanning = false,
                CustomTypes = new[] { typeof(Issue749ScannedType) }
            };
            var engine = new RulesEngine(new[] { workflow }, reSettings);

            var result = await engine.ExecuteAllRulesAsync("wf",
                new RuleParameter("input1", new { Value = 42 }));

            Assert.True(result[0].IsSuccess);
        }

        [Fact]
        public async Task AutoRegisterInputType_NoNewInputType_KeepsCustomTypeProvider()
        {
            var providers = new ProviderCounter();
            var engine = new RulesEngine(new[] { CreateWorkflow("input1 > 1") }, new ReSettings {
                EnableAssemblyScanning = false,
                CustomTypes = new Type[] { providers }
            });
            await engine.ExecuteAllRulesAsync("wf", 5);
            var providersAfterFirstCall = providers.Count;

            // A different expression, because the parser caches compiled expressions.
            engine.AddOrUpdateWorkflow(CreateWorkflow("input1 > 2"));
            var result = await engine.ExecuteAllRulesAsync("wf", 5);

            Assert.True(result[0].IsSuccess);
            Assert.NotEqual(0, providersAfterFirstCall);
            Assert.Equal(providersAfterFirstCall, providers.Count);
        }

        [Fact]
        public async Task AutoRegisterInputType_RegisteredAndNewInputType_RegistersNewType()
        {
            var engine = new RulesEngine(new[] { CreateWorkflow("input1.IsValid()") }, new ReSettings { EnableAssemblyScanning = false });
            await engine.ExecuteAllRulesAsync("wf", new Input<int>());

            engine.AddOrUpdateWorkflow(CreateWorkflow("input1.IsValid() && input2.IsValid()"));
            var result = await engine.ExecuteAllRulesAsync("wf", new Input<int>(), new Input<string>());

            Assert.True(result[0].IsSuccess, result[0].ExceptionMessage);
        }

        private static Workflow CreateWorkflow(string expression) => new Workflow {
            WorkflowName = "wf",
            Rules = new[] { new Rule { RuleName = "R", Expression = expression } }
        };
    }
}
