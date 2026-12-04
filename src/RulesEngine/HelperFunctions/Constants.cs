// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

namespace RulesEngine.HelperFunctions
{
    /// <summary>
    /// Constants
    /// </summary>
    public static class Constants
    {
        /// <summary>Validation message: the workflow has no name.</summary>
        public const string WORKFLOW_NAME_NULL_ERRMSG = "Workflow name can not be null or empty";
        /// <summary>Validation message: a workflow or rule has neither rules nor workflows to inject.</summary>
        public const string INJECT_WORKFLOW_RULES_ERRMSG = "Atleast one of Rules or WorkflowsToInject must be not empty";
        /// <summary>Validation message for a rule category that is not configured (not used by the current validators).</summary>
        public const string RULE_CATEGORY_CONFIGURED_ERRMSG = "Rule Category should be configured";
        /// <summary>Message text for a null or empty list of rules (not used by the current validators).</summary>
        public const string RULE_NULL_ERRMSG = "Rules can not be null or zero";
        /// <summary>Message text for a nested rule without child rules (not used by the current validators).</summary>
        public const string NESTED_RULE_NULL_ERRMSG = "Nested rules can not be null";
        /// <summary>Message text for nested rules that are not allowed (not used by the current validators).</summary>
        public const string NESTED_RULE_CONFIGURED_ERRMSG = "Nested rules can not be configured";
        /// <summary>Validation message: the rule has no operator.</summary>
        public const string OPERATOR_NULL_ERRMSG = "Operator can not be null";
        /// <summary>Validation message: the operator is not And, AndAlso, Or or OrElse.</summary>
        public const string OPERATOR_INCORRECT_ERRMSG = "Operator {PropertyValue} is not allowed";
        /// <summary>Validation message: the rule has no name.</summary>
        public const string RULE_NAME_NULL_ERRMSG = "Rule Name can not be null";
        /// <summary>Validation message: a rule without an operator has child rules.</summary>
        public const string OPERATOR_RULES_ERRMSG = "Cannot use Rules field when Operator is null";
        /// <summary>Validation message: a lambda-expression rule has no expression.</summary>
        public const string LAMBDA_EXPRESSION_EXPRESSION_NULL_ERRMSG = "Expression cannot be null or empty when RuleExpressionType is LambdaExpression";
        /// <summary>Validation message: an operator is used on a lambda-expression rule (not used by the current validators).</summary>
        public const string LAMBDA_EXPRESSION_OPERATOR_ERRMSG = "Cannot use Operator field when RuleExpressionType is LambdaExpression";
        /// <summary>Validation message: child rules are used on a lambda-expression rule (not used by the current validators).</summary>
        public const string LAMBDA_EXPRESSION_RULES_ERRMSG = "Cannot use Rules field when RuleExpressionType is LambdaExpression";
        /// <summary>Validation message format: two global parameters of a workflow have the same name. Argument 0 is the name.</summary>
        public const string DUPLICATE_GLOBAL_PARAM_NAME_ERRMSG = "Duplicate GlobalParam name '{0}'. GlobalParam names must be unique within a workflow.";
        /// <summary>Validation message format: two local parameters of a rule have the same name. Argument 0 is the name.</summary>
        public const string DUPLICATE_LOCAL_PARAM_NAME_ERRMSG = "Duplicate LocalParam name '{0}'. LocalParam names must be unique within a rule.";
        /// <summary>Rule error format: a global parameter has the same name as an input. Argument 0 is the name.</summary>
        public const string GLOBAL_PARAM_INPUT_COLLISION_ERRMSG = "GlobalParam name '{0}' collides with an input RuleParameter of the same name. Rename either the global or the input to disambiguate.";

    }
}
