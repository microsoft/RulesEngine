// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using RulesEngine.Interfaces;
using RulesEngine.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Xunit;

namespace RulesEngine.UnitTest
{
    /// <summary>
    /// Keeps the documentation in docs/ and the README files accurate: what they state about the settings, the
    /// workflow JSON, the public API and the error messages must match what the code does. A failure here means
    /// either the code changed and the documentation did not, or the documentation is wrong.
    /// </summary>
    [Trait("Category", "Unit")]
    [ExcludeFromCodeCoverage]
    public class DocumentationAccuracyTest
    {
        private static readonly string RepoRoot = FindRepoRoot();

        private static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "RulesEngine.sln")))
            {
                dir = dir.Parent;
            }

            return dir?.FullName
                ?? throw new InvalidOperationException("RulesEngine.sln was not found above " + AppContext.BaseDirectory + "; the documentation tests need the repository checkout.");
        }

        private static string ReadDoc(string relativePath)
        {
            return File.ReadAllText(Path.Combine(RepoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        }

        private static IEnumerable<string> MarkdownFiles()
        {
            var docs = Path.Combine(RepoRoot, "docs");
            var skipped = new[] { "_site", "api", "node_modules" }.Select(s => Path.DirectorySeparatorChar + s + Path.DirectorySeparatorChar).ToArray();
            foreach (var file in Directory.EnumerateFiles(docs, "*.md", SearchOption.AllDirectories))
            {
                if (!skipped.Any(s => file.Contains(s)))
                {
                    yield return file;
                }
            }

            yield return Path.Combine(RepoRoot, "README.md");
            yield return Path.Combine(RepoRoot, "src", "RulesEngine", "PACKAGE_README.md");
        }

        // The rows of the first table after a heading: cells with the surrounding pipes and spaces removed.
        private static List<string[]> TableRows(string markdown, string heading)
        {
            var lines = markdown.Replace("\r\n", "\n").Split('\n');
            var start = Array.FindIndex(lines, l => l.TrimEnd() == heading);
            Assert.True(start >= 0, "Heading '" + heading + "' was not found.");

            var rows = new List<string[]>();
            for (var i = start + 1; i < lines.Length; i++)
            {
                var line = lines[i].Trim();
                if (line.StartsWith("#"))
                {
                    break;
                }

                if (!line.StartsWith("|") || Regex.IsMatch(line, @"^\|\s*-"))
                {
                    continue;
                }

                var cells = line.Trim('|').Split('|').Select(c => c.Trim()).ToArray();
                if (cells[0] != "Property" && cells[0] != "Value")
                {
                    rows.Add(cells);
                }
            }

            return rows;
        }

        private static string FirstCodeSpan(string cell)
        {
            var match = Regex.Match(cell, "`([^`]+)`");
            Assert.True(match.Success, "No code span in '" + cell + "'.");
            return match.Groups[1].Value;
        }

        private static string FriendlyTypeName(Type type)
        {
            if (type == typeof(bool))
            {
                return "bool";
            }

            return type.IsGenericType ? type.Name.Split('`')[0] : type.Name;
        }

        [Fact]
        public void ReSettingsReference_ListsEveryPublicSettingWithTheRealDefault()
        {
            var settings = new ReSettings();
            var properties = typeof(ReSettings).GetProperties().Where(p => p.CanWrite).OrderBy(p => p.Name).ToList();
            var rows = TableRows(ReadDoc("docs/reference/resettings.md"), "## Settings");

            var documented = rows.Select(r => FirstCodeSpan(r[0])).OrderBy(n => n).ToList();
            var missing = properties.Select(p => p.Name).Except(documented).ToList();
            var unknown = documented.Except(properties.Select(p => p.Name)).ToList();
            Assert.True(missing.Count == 0 && unknown.Count == 0,
                "docs/reference/resettings.md is out of date. Not documented: [" + string.Join(", ", missing) + "]. Documented but not in ReSettings: [" + string.Join(", ", unknown) + "].");

            foreach (var row in rows)
            {
                var property = properties.Single(p => p.Name == FirstCodeSpan(row[0]));

                var documentedType = FirstCodeSpan(row[1]);
                Assert.True(documentedType.StartsWith(FriendlyTypeName(property.PropertyType)),
                    property.Name + " is documented as '" + documentedType + "' but its type is " + property.PropertyType.Name + ".");

                var value = property.GetValue(settings);
                var expectedDefault = value == null ? "null" : value is bool b ? (b ? "true" : "false") : value.ToString();
                Assert.True(FirstCodeSpan(row[2]) == expectedDefault,
                    property.Name + " is documented with default '" + FirstCodeSpan(row[2]) + "' but the default is '" + expectedDefault + "'.");
            }
        }

        [Fact]
        public void ReSettingsReference_ListsEveryNestedRuleExecutionMode()
        {
            var rows = TableRows(ReadDoc("docs/reference/resettings.md"), "## NestedRuleExecutionMode");

            var documented = rows.Select(r => FirstCodeSpan(r[0])).ToList();
            var missing = Enum.GetNames(typeof(NestedRuleExecutionMode)).Except(documented).ToList();
            var unknown = documented.Except(Enum.GetNames(typeof(NestedRuleExecutionMode))).ToList();
            Assert.True(missing.Count == 0 && unknown.Count == 0,
                "The NestedRuleExecutionMode table is out of date. Not documented: [" + string.Join(", ", missing) + "]. Documented but not in the enum: [" + string.Join(", ", unknown) + "].");
        }

        [Fact]
        public void ApiOverview_MentionsEveryMethodOfIRulesEngine()
        {
            var overview = ReadDoc("docs/reference/api-overview.md");

            var missing = typeof(IRulesEngine).GetMethods().Select(m => m.Name).Distinct().Where(n => !overview.Contains(n)).ToList();

            Assert.True(missing.Count == 0, "docs/reference/api-overview.md does not mention: " + string.Join(", ", missing));
        }

        [Fact]
        public void JsonExamplesInTheDocumentation_AreValidWorkflowsAndRules()
        {
            var block = new Regex("^```json[ \\t]*\\r?\\n(.*?)^```[ \\t]*\\r?$", RegexOptions.Singleline | RegexOptions.Multiline);
            var problems = new List<string>();
            var validated = 0;

            foreach (var file in MarkdownFiles())
            {
                var relative = Path.GetRelativePath(RepoRoot, file).Replace('\\', '/');
                var index = 0;
                foreach (Match match in block.Matches(File.ReadAllText(file)))
                {
                    index++;
                    var json = match.Groups[1].Value;
                    JsonDocument document;
                    try
                    {
                        document = JsonDocument.Parse(json);
                    }
                    catch (JsonException ex)
                    {
                        // An example may leave parts out with "...", but otherwise it must be valid JSON.
                        if (!json.Contains("..."))
                        {
                            problems.Add(relative + " json block " + index + " is not valid JSON: " + ex.Message);
                        }

                        continue;
                    }

                    using (document)
                    {
                        var elements = document.RootElement.ValueKind == JsonValueKind.Array
                            ? document.RootElement.EnumerateArray().ToList()
                            : new List<JsonElement> { document.RootElement };

                        foreach (var element in elements)
                        {
                            if (element.ValueKind != JsonValueKind.Object)
                            {
                                continue;
                            }

                            var isWorkflow = element.TryGetProperty("WorkflowName", out _);
                            var isRule = element.TryGetProperty("RuleName", out _);
                            if (!isWorkflow && !isRule)
                            {
                                continue;
                            }

                            try
                            {
                                var workflow = isWorkflow
                                    ? JsonSerializer.Deserialize<Workflow>(element.GetRawText())
                                    : new Workflow { WorkflowName = "example", Rules = new[] { JsonSerializer.Deserialize<Rule>(element.GetRawText()) } };

                                new RulesEngine().AddWorkflow(workflow);
                                validated++;
                            }
                            catch (Exception ex)
                            {
                                problems.Add(relative + " json block " + index + " is not accepted by the engine: " + ex.Message.Split('\n')[0]);
                            }
                        }
                    }
                }
            }

            Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
            Assert.True(validated >= 5, "Only " + validated + " workflow or rule examples were found; the example detection may be broken.");
        }

        [Theory]
        [InlineData("parse", "Exception while parsing expression")]
        [InlineData("runtime", "Error while executing rule :")]
        [InlineData("scopedCompile", "Error while compiling rule")]
        [InlineData("scopedRuntime", "Error while executing scoped params for rule")]
        [InlineData("collision", "collides with an input RuleParameter of the same name")]
        public async Task DocumentedErrorMessages_AreWhatTheEngineProduces(string scenario, string documentedPrefix)
        {
            Assert.Contains(documentedPrefix, ReadDoc("docs/reference/error-handling.md"));

            var rule = new Rule { RuleName = "r", Expression = "input1.Value == 1" };
            Workflow workflow;
            object input = new { Value = 1 };
            switch (scenario)
            {
                case "parse":
                    rule.Expression = "input1.NoSuchMember == 1";
                    workflow = new Workflow { WorkflowName = "w", Rules = new[] { rule } };
                    break;
                case "runtime":
                    rule.Expression = "input1.Text.ToLower() == \"x\"";
                    workflow = new Workflow { WorkflowName = "w", Rules = new[] { rule } };
                    input = new { Text = (string)null };
                    break;
                case "scopedCompile":
                    workflow = new Workflow { WorkflowName = "w", Rules = new[] { rule }, GlobalParams = new[] { new ScopedParam { Name = "g", Expression = "input1.Missing" } } };
                    break;
                case "scopedRuntime":
                    rule.Expression = "g == \"x\"";
                    workflow = new Workflow { WorkflowName = "w", Rules = new[] { rule }, GlobalParams = new[] { new ScopedParam { Name = "g", Expression = "input1.Text.ToLower()" } } };
                    input = new { Text = (string)null };
                    break;
                default:
                    rule.Expression = "g == 1";
                    workflow = new Workflow { WorkflowName = "w", Rules = new[] { rule }, GlobalParams = new[] { new ScopedParam { Name = "g", Expression = "1" } } };
                    break;
            }

            var engine = new RulesEngine(new[] { workflow });
            var results = scenario == "collision"
                ? await engine.ExecuteAllRulesAsync("w", new RuleParameter("input1", input), new RuleParameter("g", 1))
                : await engine.ExecuteAllRulesAsync("w", new RuleParameter("input1", input));

            Assert.False(results[0].IsSuccess);
            Assert.Contains(documentedPrefix, results[0].ExceptionMessage);
        }
    }
}
