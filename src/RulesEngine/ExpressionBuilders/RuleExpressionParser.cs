// Copyright (c) Microsoft Corporation.
//  Licensed under the MIT License.

using FastExpressionCompiler;
using RulesEngine.HelperFunctions;
using RulesEngine.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Linq.Dynamic.Core.Exceptions;
using System.Linq.Dynamic.Core.Parser;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.RegularExpressions;

namespace RulesEngine.ExpressionBuilders
{
    /// <summary>
    /// Evaluates rule expressions with System.Linq.Dynamic.Core: parses an expression against typed parameters,
    /// compiles it to a delegate and caches the delegate. The engine uses it for every rule, and it can also be used
    /// on its own as an expression evaluator.
    /// </summary>
    public class RuleExpressionParser
    {
        private readonly ReSettings _reSettings;
        private readonly IDictionary<string, MethodInfo> _methodInfo;
        private readonly MemCache<CompiledExpressionKey> _compiledDelegateCache;
        private readonly object _parserTypesLock = new object();
        private volatile ParserTypes _parserTypes;

        /// <summary>
        /// Initializes a new instance of the <see cref="RuleExpressionParser"/> class.
        /// </summary>
        /// <param name="reSettings">The settings to use, or <c>null</c> for the defaults.</param>
        public RuleExpressionParser(ReSettings reSettings = null)
        {
            _reSettings = reSettings ?? new ReSettings();
            _methodInfo = new Dictionary<string, MethodInfo>();
            PopulateMethodInfo();

            var cacheConfig = _reSettings.CacheConfig ?? new MemCacheConfig();
            if (cacheConfig.SizeLimit > 0)
            {
                _compiledDelegateCache = new MemCache<CompiledExpressionKey>(cacheConfig);
            }
        }

        private void PopulateMethodInfo()
        {
            var dict_add = typeof(Dictionary<string, object>).GetMethod("Add", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(string), typeof(object) }, null);
            _methodInfo.Add("dict_add", dict_add);
        }

        /// <summary>
        /// One state of <see cref="ReSettings.CustomTypes"/> and what the parser derives from it. A compilation uses the same
        /// instance for the cache key and for parsing, so that a delegate is never cached for other types than its own.
        /// </summary>
        private sealed class ParserTypes
        {
            public ParserTypes(Type[] customTypes, HashSet<Type> types, int version, ParsingConfig config)
            {
                CustomTypes = customTypes;
                Types = types;
                Version = version;
                Config = config;
            }

            /// <summary>The array of the settings. Only for checking whether it is still the same one.</summary>
            public Type[] CustomTypes { get; }

            /// <summary>The types that were in the array. A copy, because the owner of the array can change it.</summary>
            public HashSet<Type> Types { get; }

            /// <summary>
            /// Identifies the types in cache keys. It goes up when a type is removed or replaced, because the same expression
            /// text can then mean something else. It stays the same when types are only added (AutoRegisterInputType does this
            /// on workflow registration), so that expressions keep their delegate and their meaning. The other settings are not
            /// part of the keys: the cache belongs to one parser.
            /// </summary>
            public int Version { get; }

            public ParsingConfig Config { get; }
        }

        private ParserTypes GetParserTypes()
        {
            // Building a CustomTypeProvider is expensive: System.Linq.Dynamic.Core's
            // DefaultDynamicLinqCustomTypeProvider scans all AppDomain assemblies for
            // [DynamicLinqType] and only caches per provider instance. Reuse one config
            // until ReSettings.CustomTypes is swapped (AutoRegisterInputType does this
            // on workflow registration).
            var current = _parserTypes;
            if (current != null && ReferenceEquals(current.CustomTypes, _reSettings.CustomTypes))
            {
                return current;
            }

            lock (_parserTypesLock)
            {
                // Read again, so that a thread that had to wait does not bring back older types.
                var customTypes = _reSettings.CustomTypes;
                current = _parserTypes;
                if (current != null && ReferenceEquals(current.CustomTypes, customTypes))
                {
                    return current;
                }

                var types = new HashSet<Type>(customTypes ?? Type.EmptyTypes);
                var version = current?.Version ?? 0;
                if (current != null && !types.IsSupersetOf(current.Types))
                {
                    version++;
                }

                var config = new ParsingConfig {
                    CustomTypeProvider = new CustomTypeProvider(types.ToArray(), _reSettings.EnableAssemblyScanning),
                    IsCaseSensitive = _reSettings.IsExpressionCaseSensitive
                };
                return _parserTypes = new ParserTypes(customTypes, types, version, config);
            }
        }

        /// <summary>
        /// Parses an expression into an expression tree.
        /// </summary>
        /// <param name="expression">The expression text.</param>
        /// <param name="parameters">The parameters the expression can refer to.</param>
        /// <param name="returnType">The type the expression must return, or <c>null</c> for any type.</param>
        /// <returns>The parsed expression. When <see cref="ReSettings.EnableExceptionAsErrorMessageForRuleExpressionParsing"/>
        /// is <c>false</c> and the expression cannot be parsed, a constant default value is returned instead of an error.</returns>
        public Expression Parse(string expression, ParameterExpression[] parameters, Type returnType)
        {
            return Parse(expression, parameters, returnType, GetParserTypes().Config, out _);
        }

        // failedConfig is the config that the expression could not be parsed with, or null when it could be parsed. It ends up
        // in the cache, so the reference is weak: a config that is no longer used takes much more memory than a delegate.
        private Expression Parse(string expression, ParameterExpression[] parameters, Type returnType, ParsingConfig config, out WeakReference<ParsingConfig> failedConfig)
        {
            failedConfig = null;

            // Instead of immediately returning default values, allow for expression parsing to handle dynamic evaluation.
            try
            {
                var parsed = new ExpressionParser(parameters, expression, Array.Empty<object>(), config).Parse(returnType);
                return ObjectMethodValidator.Instance.Visit(parsed);
            }
            catch (ParseException)
            {
                if (_reSettings.EnableExceptionAsErrorMessageForRuleExpressionParsing)
                {
                    throw;
                }
                failedConfig = new WeakReference<ParsingConfig>(config);
                return Expression.Constant(GetDefaultValueForType(returnType));
            }
            catch (Exception)
            {
                throw;
            }
        }

        private sealed class ObjectMethodValidator : ExpressionVisitor
        {
            internal static readonly ObjectMethodValidator Instance = new ObjectMethodValidator();

            protected override Expression VisitMethodCall(MethodCallExpression node)
            {
                if (node.Method.DeclaringType == typeof(object) && node.Method.Name == nameof(object.GetType))
                {
                    throw new ParseException("Method 'GetType' on type 'Object' is not accessible.", 0);
                }

                return base.VisitMethodCall(node);
            }
        }

        private object GetDefaultValueForType(Type type)
        {
            if (type == typeof(bool))
                return false;
            if (type == typeof(int) || type == typeof(float) || type == typeof(double))
                return int.MinValue;
            return null;
        }

        /// <summary>
        /// Compiles an expression to a delegate. The delegate is cached for the same expression, parameter names and
        /// types, return type and settings unless <see cref="MemCacheConfig.SizeLimit"/> is zero or less.
        /// </summary>
        /// <typeparam name="T">The type the expression returns.</typeparam>
        /// <param name="expression">The expression text.</param>
        /// <param name="ruleParams">The parameters the expression can refer to.</param>
        /// <returns>A delegate that takes the parameter values, in the order of <paramref name="ruleParams"/>, and returns the result.</returns>
        public Func<object[], T> Compile<T>(string expression, RuleParameter[] ruleParams)
        {
            if (_compiledDelegateCache == null)
            {
                return CompileInternal<T>(expression, ruleParams, GetParserTypes().Config).Compiled;
            }

            var types = GetParserTypes();
            var cacheKey = CompiledExpressionKey.ForExpression(types.Version, expression, ruleParams, typeof(T));
            var cached = _compiledDelegateCache.GetOrCreate(cacheKey, () => CompileInternal<T>(expression, ruleParams, types.Config));
            // The delegate of an expression that could not be parsed returns a default value. A type that was registered since
            // then may be the one that was missing, so try again when the config is another one.
            var failedConfig = cached.FailedConfig;
            if (failedConfig != null && !(failedConfig.TryGetTarget(out var config) && ReferenceEquals(config, types.Config)))
            {
                var retried = CompileInternal<T>(expression, ruleParams, types.Config);
                if (retried.FailedConfig == null)
                {
                    return _compiledDelegateCache.Set(cacheKey, retried).Compiled;
                }
                // Still the same default value. Keep the entry, because the cache remembers every Set for its eviction order.
                cached.FailedConfig = retried.FailedConfig;
            }
            return cached.Compiled;
        }

        private sealed class CompiledExpression<T>
        {
            public CompiledExpression(Func<object[], T> compiled, WeakReference<ParsingConfig> failedConfig)
            {
                Compiled = compiled;
                FailedConfig = failedConfig;
            }

            public Func<object[], T> Compiled { get; }

            /// <summary>The last config that the expression could not be parsed with, or null when it could be parsed.</summary>
            public WeakReference<ParsingConfig> FailedConfig { get; set; }
        }

        private CompiledExpression<T> CompileInternal<T>(string expression, RuleParameter[] ruleParams, ParsingConfig config)
        {
            var rtype = typeof(T);
            if (rtype == typeof(object))
            {
                rtype = null;
            }
            var parameterExpressions = GetParameterExpression(ruleParams).ToArray();

            var e = Parse(expression, parameterExpressions, rtype, config, out var failedConfig);
            if (rtype == null)
            {
                e = Expression.Convert(e, typeof(T));
            }
            var expressionBody = new List<Expression>() { e };
            var wrappedExpression = WrapExpression<T>(expressionBody, parameterExpressions, new ParameterExpression[] { });
            return new CompiledExpression<T>(CompileExpression(wrappedExpression), failedConfig);
        }

        private Func<object[], T> CompileExpression<T>(Expression<Func<object[], T>> expression)
        {
            if (_reSettings.UseFastExpressionCompiler)
            {
                return expression.CompileFast();
            }
            return expression.Compile();
        }

        private Expression<Func<object[], T>> WrapExpression<T>(List<Expression> expressionList, ParameterExpression[] parameters, ParameterExpression[] variables)
        {
            var argExp = Expression.Parameter(typeof(object[]), "args");
            var paramExps = parameters.Select((c, i) => {
                var arg = Expression.ArrayAccess(argExp, Expression.Constant(i));
                return (Expression)Expression.Assign(c, Expression.Convert(arg, c.Type));
            });
            var blockExpSteps = paramExps.Concat(expressionList);
            var blockExp = Expression.Block(parameters.Concat(variables), blockExpSteps);
            return Expression.Lambda<Func<object[], T>>(blockExp, argExp);
        }

        internal Func<object[], Dictionary<string, object>> CompileRuleExpressionParameters(RuleParameter[] ruleParams, RuleExpressionParameter[] ruleExpParams = null)
        {
            ruleExpParams = ruleExpParams ?? new RuleExpressionParameter[] { };

            // Without its source text a param cannot be told apart from others, so do not cache it.
            if (_compiledDelegateCache == null || ruleExpParams.Any(c => c.SourceExpression == null))
            {
                return CompileExpression(CreateDictionaryExpression(ruleParams, ruleExpParams));
            }

            var cacheKey = CompiledExpressionKey.ForScopedParams(GetParserTypes().Version, ruleParams, ruleExpParams);
            return _compiledDelegateCache.GetOrCreate(
                cacheKey,
                () => CompileExpression(CreateDictionaryExpression(ruleParams, ruleExpParams)));
        }

        /// <summary>
        /// Evaluates an expression with the values of the given parameters.
        /// </summary>
        /// <typeparam name="T">The type the expression returns.</typeparam>
        /// <param name="expression">The expression text.</param>
        /// <param name="ruleParams">The named input values.</param>
        /// <returns>The result of the expression.</returns>
        public T Evaluate<T>(string expression, RuleParameter[] ruleParams)
        {
            var func = Compile<T>(expression, ruleParams);
            return func(ruleParams.Select(c => c.Value).ToArray());
        }

        private IEnumerable<Expression> CreateAssignedParameterExpression(RuleExpressionParameter[] ruleExpParams)
        {
            return ruleExpParams.Select((c, i) => {
                return Expression.Assign(c.ParameterExpression, c.ValueExpression);
            });
        }

        /// <summary>
        /// Gets the parameter expression.
        /// </summary>
        /// <param name="ruleParams">The inputs.</param>
        /// <returns>The parameter expression of each input.</returns>
        /// <exception cref="ArgumentException">An input is <c>null</c>.</exception>
        private IEnumerable<ParameterExpression> GetParameterExpression(RuleParameter[] ruleParams)
        {
            foreach (var ruleParam in ruleParams)
            {
                if (ruleParam == null)
                {
                    throw new ArgumentException($"{nameof(ruleParam)} can't be null.");
                }

                yield return ruleParam.ParameterExpression;
            }
        }

        private Expression<Func<object[], Dictionary<string, object>>> CreateDictionaryExpression(RuleParameter[] ruleParams, RuleExpressionParameter[] ruleExpParams)
        {
            var body = new List<Expression>();
            var paramExp = new List<ParameterExpression>();
            var variableExp = new List<ParameterExpression>();


            var variableExpressions = CreateAssignedParameterExpression(ruleExpParams);

            body.AddRange(variableExpressions);

            var dict = Expression.Variable(typeof(Dictionary<string, object>));
            var add = _methodInfo["dict_add"];

            body.Add(Expression.Assign(dict, Expression.New(typeof(Dictionary<string, object>))));
            variableExp.Add(dict);

            for (var i = 0; i < ruleParams.Length; i++)
            {
                paramExp.Add(ruleParams[i].ParameterExpression);
            }
            for (var i = 0; i < ruleExpParams.Length; i++)
            {
                var key = Expression.Constant(ruleExpParams[i].ParameterExpression.Name);
                var value = Expression.Convert(ruleExpParams[i].ParameterExpression, typeof(object));
                variableExp.Add(ruleExpParams[i].ParameterExpression);
                body.Add(Expression.Call(dict, add, key, value));

            }
            // Return value
            body.Add(dict);

            return WrapExpression<Dictionary<string, object>>(body, paramExp.ToArray(), variableExp.ToArray());
        }
    }
}