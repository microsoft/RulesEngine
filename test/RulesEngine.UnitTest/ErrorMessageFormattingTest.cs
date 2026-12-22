// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.Models;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace RulesEngine.UnitTest
{
    [Trait("Category", "Unit")]
    [ExcludeFromCodeCoverage]
    public class ErrorMessageFormattingTest
    {
        private class Order
        {
            private int _serializations;

            public int Id { get; set; }
            public Customer Customer { get; set; } = new Customer();
            public int Serializations() => _serializations;

            // Only read when the order is serialized.
            public int Marker => ++_serializations;

            // Every order is equal, so a cache that compares by value would mix them up.
            public override bool Equals(object obj) => obj is Order;
            public override int GetHashCode() => 1;
        }

        private class Customer
        {
            public string Name { get; set; } = "Ann";
            public string Missing { get; set; }
        }

        private static RulesEngine CreateEngine(string errorMessage, int ruleCount = 1)
        {
            return new RulesEngine(new[] {
                new Workflow {
                    WorkflowName = "wf",
                    Rules = Enumerable.Range(0, ruleCount)
                        .Select(i => new Rule { RuleName = $"r{i}", Expression = "false", ErrorMessage = errorMessage }).ToArray()
                }
            });
        }

        [Fact]
        public async Task ManyFailedRules_SerializeEachInputOncePerCall()
        {
            var engine = CreateEngine("$(input1.Id) $(input1.Customer.Name)", ruleCount: 25);
            var order = new Order { Id = 7 };

            var first = await engine.ExecuteAllRulesAsync("wf", order);
            Assert.Equal(1, order.Serializations());
            Assert.All(first, result => Assert.Equal("7 Ann", result.ExceptionMessage));

            order.Id = 8;
            var second = await engine.ExecuteAllRulesAsync("wf", order);
            Assert.Equal(2, order.Serializations());
            Assert.All(second, result => Assert.Equal("8 Ann", result.ExceptionMessage));
        }

        [Fact]
        public async Task EqualInputs_KeepTheirOwnValues()
        {
            var results = await CreateEngine("$(input1.Id) $(input2.Id)").ExecuteAllRulesAsync("wf", new Order { Id = 1 }, new Order { Id = 2 });

            Assert.Equal("1 2", results.Single().ExceptionMessage);
        }

        [Theory]
        [InlineData("no placeholder", "no placeholder")]
        [InlineData("$(input2) and $(input2)", "5 and 5")]
        [InlineData("$(input3)", "\"text\"")]
        [InlineData("$(input1.Customer.Name)!", "Ann!")]
        [InlineData("$(input1.Customer.Missing)", "$(input1.Customer.Missing)")]
        [InlineData("$(input1.Nope.Name)", "$(input1.Nope.Name)")]
        [InlineData("$(nope) $(nope.Id) $() $(input2", "$(nope) $(nope.Id) $() $(input2")]
        [InlineData("$(input4) $(input4.Id)", "$(input4) $(input4.Id)")]
        [InlineData("$(input2.Id)", "$(input2.Id)")]
        [InlineData("$(input2\n$(input2)", "$(input2\n5")]
        [InlineData("$($(input2) $(input1.Customer.)", "$($(input2) $(input1.Customer.)")]
        public async Task Placeholders_AreReplacedOrKept(string errorMessage, string expected)
        {
            var results = await CreateEngine(errorMessage).ExecuteAllRulesAsync("wf", new Order(), 5, "text", null);

            Assert.Equal(expected, results.Single().ExceptionMessage);
        }
    }
}
