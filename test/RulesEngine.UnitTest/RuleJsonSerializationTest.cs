// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.Models;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Xunit;

namespace RulesEngine.UnitTest
{
    [Trait("Category", "Unit")]
    [ExcludeFromCodeCoverage]
    public class RuleJsonSerializationTest
    {
        [Fact]
        public void RuleExpressionType_ConverterAttribute_IsGenericStringEnumConverter()
        {
            // The non-generic JsonStringEnumConverter makes the System.Text.Json source generator report SYSLIB1034
            // in consumers that serialize Rule through a JsonSerializerContext, because native AOT does not support it.
            var attribute = typeof(Rule).GetProperty(nameof(Rule.RuleExpressionType)).GetCustomAttribute<JsonConverterAttribute>();

            Assert.Equal(typeof(JsonStringEnumConverter<RuleExpressionType>), attribute.ConverterType);
        }

        [Fact]
        public void RuleExpressionType_SerializeAndDeserialize_RoundTripsAsString()
        {
            var rule = new Rule { RuleName = "rule1", Expression = "true", RuleExpressionType = RuleExpressionType.LambdaExpression };

            var json = JsonSerializer.Serialize(rule);
            var deserialized = JsonSerializer.Deserialize<Rule>(json);

            Assert.Contains("\"RuleExpressionType\":\"LambdaExpression\"", json);
            Assert.Equal(RuleExpressionType.LambdaExpression, deserialized.RuleExpressionType);
        }
    }
}
