// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Linq;

namespace RulesEngine.HelperFunctions
{
    /// <summary>
    /// Helper methods that rule expressions can call. The class is always registered, so expressions can use
    /// <c>ExpressionUtils.CheckContains(...)</c>.
    /// </summary>
    public static class ExpressionUtils
    {
        /// <summary>
        /// Checks whether a value is one of the items of a comma-separated list.
        /// </summary>
        /// <param name="check">The value to look for.</param>
        /// <param name="valList">The comma-separated list of items. Items are not trimmed.</param>
        /// <returns><c>true</c> when <paramref name="check"/> equals an item; <c>false</c> when it does not or when either argument is null or empty.</returns>
        public static bool CheckContains(string check, string valList)
        {
            if (string.IsNullOrEmpty(check) || string.IsNullOrEmpty(valList))
                return false;

            var list = valList.Split(',').ToList();
            return list.Contains(check);
        }
    }
}
