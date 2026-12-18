// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using FsCheck;
using FsCheck.Xunit;
using RulesEngine.Exceptions;
using RulesEngine.Models;
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Xunit;

namespace RulesEngine.UnitTest
{
    /// <summary>
    /// Property-based (fuzz) tests. FsCheck generates many random rules, workflows and inputs and checks that the
    /// engine keeps its contract: a problem in a rule becomes a failed result instead of an unexpected exception,
    /// invalid workflows are rejected with <see cref="RuleValidationException"/> only, and rules give the same answer
    /// as the equivalent C# code. A failing run prints the seed; replay it with <c>[Property(Replay = "seed,gamma")]</c>.
    /// </summary>
    [Trait("Category", "Unit")]
    [ExcludeFromCodeCoverage]
    public class PropertyBasedTests
    {
        private const int Runs = 150;

        private static readonly string[] ExpressionTokens =
        {
            "input1", "input1.Age", "input1.Name", "input1.Name.Length", "input1.Missing", "input2", ".", "(", ")",
            "[", "]", "&&", "||", "!", "==", "!=", "<", ">", "<=", ">=", "+", "-", "*", "/", "%", "?", ":", "??",
            "0", "1", "-1", "1.5", "\"text\"", "'c'", "null", "true", "false", "int.MaxValue", "int.MinValue",
            "Math.Abs(", "string.IsNullOrEmpty(", "new ", "typeof(", " as ", " is ", " ", ",", "\"", "'", "$(", "@",
            "\u00e9", "\u0000", "input1.Age.ToString()", "input1.Name.Contains(", "double.NaN", "1/0",
        };

        private static readonly string[] MessageTokens =
        {
            "failed", " ", "$(input1.Age)", "$(input1.Name)", "$(input1)", "$(input1.Missing)", "$(missing)", "$(",
            ")", "$", "(", "$()", "$(input1.", "{0}", "\n", "\u00e9", "100%",
        };

        private static readonly string[] Operators = { null, "", "And", "Or", "AndAlso", "OrElse", "and", "xor" };

        public class Person
        {
            public int Age { get; set; }
            public string Name { get; set; }
        }

        private static string Join(string[] tokens, int[] picks) =>
            string.Concat((picks ?? Array.Empty<int>()).Take(24).Select(p => tokens[(int)((uint)p % (uint)tokens.Length)]));

        private static Workflow SingleRuleWorkflow(string expression, string errorMessage = null) => new Workflow
        {
            WorkflowName = "fuzz",
            Rules = new[]
            {
                new Rule { RuleName = "rule", Expression = expression, ErrorMessage = errorMessage },
            },
        };

        private static RulesEngine NewEngine(Workflow workflow)
        {
            var engine = new RulesEngine(new ReSettings());
            engine.AddWorkflow(workflow);
            return engine;
        }

        private static RuleResultTree RunSingleRule(Workflow workflow, Person input)
        {
            var results = NewEngine(workflow).ExecuteAllRulesAsync("fuzz", input).AsTask().GetAwaiter().GetResult();
            return Assert.Single(results);
        }

        [Property(MaxTest = Runs)]
        public bool AnyText_AsExpression_NeverEscapesAsAnException(NonEmptyString text)
        {
            if (string.IsNullOrWhiteSpace(text.Get))
            {
                return true;
            }

            var result = RunSingleRule(SingleRuleWorkflow(text.Get), new Person { Age = 30, Name = "Ann" });
            return result.Rule.RuleName == "rule"
                && (result.IsSuccess || result.ExceptionMessage != null);
        }

        [Property(MaxTest = Runs)]
        public bool ExpressionLikeTokens_NeverEscapeAsAnException(int[] picks)
        {
            var expression = Join(ExpressionTokens, picks);
            if (string.IsNullOrWhiteSpace(expression))
            {
                return true;
            }

            var result = RunSingleRule(SingleRuleWorkflow(expression), new Person { Age = 30, Name = "Ann" });
            return result.Rule.RuleName == "rule";
        }

        [Property(MaxTest = Runs)]
        public bool IgnoreException_NeverLeavesAnErrorMessage(int[] picks)
        {
            var expression = Join(ExpressionTokens, picks);
            if (string.IsNullOrWhiteSpace(expression))
            {
                return true;
            }

            var engine = new RulesEngine(new ReSettings { IgnoreException = true });
            engine.AddWorkflow(SingleRuleWorkflow(expression));
            var result = engine.ExecuteAllRulesAsync("fuzz", new Person { Age = 30, Name = "Ann" }).AsTask().GetAwaiter().GetResult().Single();

            return string.IsNullOrEmpty(result.ExceptionMessage);
        }

        [Property(MaxTest = Runs)]
        public bool WhenExceptionsAreThrown_TheyNameTheRule(int[] picks)
        {
            var expression = Join(ExpressionTokens, picks);
            if (string.IsNullOrWhiteSpace(expression))
            {
                return true;
            }

            var engine = new RulesEngine(new ReSettings { EnableExceptionAsErrorMessage = false });
            engine.AddWorkflow(SingleRuleWorkflow(expression));
            try
            {
                engine.ExecuteAllRulesAsync("fuzz", new Person { Age = 30, Name = "Ann" }).AsTask().GetAwaiter().GetResult();
                return true;
            }
            catch (Exception ex)
            {
                return ex.Data["RuleName"] as string == "rule";
            }
        }

        [Property(MaxTest = Runs)]
        public bool Rule_GivesTheSameAnswerAsTheEquivalentCSharp(int age, string name)
        {
            var workflow = SingleRuleWorkflow("input1.Age >= 18 && input1.Name == \"India\"");

            var result = RunSingleRule(workflow, new Person { Age = age, Name = name });

            return result.IsSuccess == (age >= 18 && name == "India")
                && string.IsNullOrEmpty(result.ExceptionMessage);
        }

        [Property(MaxTest = Runs)]
        public bool NestedRules_GiveTheSameAnswerAsTheEquivalentCSharp(int age, bool useAnd, bool[] childValues)
        {
            var children = (childValues ?? Array.Empty<bool>()).Take(6).ToArray();
            if (children.Length == 0)
            {
                return true;
            }

            var workflow = new Workflow
            {
                WorkflowName = "fuzz",
                Rules = new[]
                {
                    new Rule
                    {
                        RuleName = "parent",
                        Operator = useAnd ? "And" : "Or",
                        Rules = children.Select((value, i) => new Rule
                        {
                            RuleName = "child" + i,
                            Expression = value ? "input1.Age == input1.Age" : "input1.Age != input1.Age",
                        }).ToList(),
                    },
                },
            };

            var result = RunSingleRule(workflow, new Person { Age = age, Name = "Ann" });

            var expected = useAnd ? children.All(c => c) : children.Any(c => c);
            return result.IsSuccess == expected && result.ChildResults.Count() == children.Length;
        }

        [Property(MaxTest = Runs)]
        public bool InvalidOrOddWorkflows_AreAcceptedOrRejectedWithRuleValidationExceptionOnly(
            string workflowName, string ruleName, string expression, int operatorPick, bool nested)
        {
            var rule = new Rule { RuleName = ruleName, Expression = expression };
            if (nested)
            {
                rule = new Rule
                {
                    RuleName = ruleName,
                    Operator = Operators[(int)((uint)operatorPick % (uint)Operators.Length)],
                    Rules = new[] { new Rule { RuleName = ruleName, Expression = expression } },
                };
            }

            var engine = new RulesEngine(new ReSettings());
            try
            {
                engine.AddWorkflow(new Workflow { WorkflowName = workflowName, Rules = new[] { rule } });
                return engine.ContainsWorkflow(workflowName);
            }
            catch (RuleValidationException)
            {
                return true;
            }
        }

        [Property(MaxTest = Runs)]
        public bool BlankExpressionsAndNames_AreAlwaysRejected(NonEmptyString spaces)
        {
            var blank = new string(spaces.Get.Select(c => char.IsWhiteSpace(c) ? c : ' ').ToArray());
            var engine = new RulesEngine(new ReSettings());

            return Throws(() => engine.AddWorkflow(SingleRuleWorkflow(blank)))
                && Throws(() => engine.AddWorkflow(new Workflow
                {
                    WorkflowName = blank,
                    Rules = new[] { new Rule { RuleName = "rule", Expression = "true" } },
                }));
        }

        [Property(MaxTest = Runs)]
        public bool ErrorMessages_AreFormattedWithoutThrowing_AndPlainTextIsKept(int[] picks)
        {
            var message = Join(MessageTokens, picks);
            var result = RunSingleRule(SingleRuleWorkflow("input1.Age < 0", message), new Person { Age = 5, Name = "Ann" });

            var plain = !message.Contains("$(", StringComparison.Ordinal);
            return !result.IsSuccess
                && result.ExceptionMessage != null
                && (!plain || result.ExceptionMessage == message);
        }

        [Property(MaxTest = Runs)]
        public bool ErrorMessagePlaceholders_AreReplacedByTheInputValue(int age)
        {
            var result = RunSingleRule(
                SingleRuleWorkflow("input1.Age < int.MinValue", "age=$(input1.Age)"),
                new Person { Age = age, Name = "Ann" });

            return !result.IsSuccess && result.ExceptionMessage == "age=" + age.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private static bool Throws(Action action)
        {
            try
            {
                action();
                return false;
            }
            catch (RuleValidationException)
            {
                return true;
            }
        }
    }
}
