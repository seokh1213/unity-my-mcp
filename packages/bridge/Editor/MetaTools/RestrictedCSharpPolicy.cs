using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace UnityOpenMcpBridge.MetaTools
{
    internal static class RestrictedCSharpPolicy
    {
        internal const int MaximumExpressionLength = 4000;
        internal const int MaximumSourceCalls = 4;

        private static readonly HashSet<string> AllowedCalls = new(
            StringComparer.Ordinal)
        {
            // Snapshot sources.
            "SceneObjects", "Components", "Assets", "Selection", "EditorState",
            // Bounded LINQ over snapshot DTOs.
            "Where", "Select", "SelectMany", "OrderBy", "OrderByDescending",
            "ThenBy", "ThenByDescending", "Take", "Skip", "First",
            "FirstOrDefault", "Last", "LastOrDefault", "Single",
            "SingleOrDefault", "Count", "LongCount", "Any", "All",
            "Contains", "Distinct", "GroupBy", "ToArray", "ToList",
            "Sum", "Average", "Min", "Max",
            // Pure string/value operations.
            "StartsWith", "EndsWith", "Equals", "IndexOf", "LastIndexOf",
            "ToLower", "ToLowerInvariant", "ToUpper", "ToUpperInvariant",
            "Trim", "TrimStart", "TrimEnd", "Replace", "Substring",
            "CompareTo", "ToString", "Join",
            // Pure numeric operations.
            "Abs", "Ceiling", "Floor", "Round", "Clamp", "Lerp",
        };

        private static readonly string[] ForbiddenKeywords =
        {
            "new", "typeof", "nameof", "default", "await", "async", "unsafe",
            "stackalloc", "delegate", "lock", "fixed", "checked", "unchecked",
            "throw", "try", "catch", "finally", "while", "for", "foreach",
            "do", "switch", "goto", "yield", "using", "namespace", "class",
            "struct", "record", "interface", "enum", "event", "extern",
        };

        private static readonly string[] ForbiddenRoots =
        {
            "System", "UnityEngine", "UnityEditor", "Microsoft", "Mono",
            "Environment", "AppDomain", "Activator", "GC", "Console",
            "Thread", "Task", "Process", "File", "Directory", "Assembly",
            "Type", "Marshal", "DllImport", "Reflection", "Resources",
            "AssetDatabase", "EditorApplication", "Application", "Debug",
        };

        private static readonly Regex InvocationPattern = new(
            @"\b([A-Za-z_]\w*)\s*(?:<[^()<>]{1,100}>)?\s*\(",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        internal static bool Validate(
            string expression, out string errorCode, out string message)
        {
            if (string.IsNullOrWhiteSpace(expression))
                return Refuse("missing_expression", "expression is required.",
                    out errorCode, out message);
            if (expression.Length > MaximumExpressionLength)
                return Refuse("restricted_query_too_large",
                    $"expression must be <= {MaximumExpressionLength} characters.",
                    out errorCode, out message);
            if (expression.Contains("$\"") || expression.Contains("$@\"")
                || expression.Contains("@$\""))
                return Refuse("restricted_syntax_denied",
                    "Interpolated strings are not allowed.", out errorCode, out message);

            var masked = MaskLiterals(expression);
            if (masked.Contains("//") || masked.Contains("/*") || masked.Contains("*/")
                || masked.IndexOfAny(new[] { ';', '{', '}', '#' }) >= 0)
                return Refuse("restricted_syntax_denied",
                    "Comments, statement separators, blocks, and directives are not allowed.",
                    out errorCode, out message);
            if (Regex.IsMatch(masked, @"(?<![=!<>])=(?![=>])|\+\+|--"))
                return Refuse("restricted_mutation_denied",
                    "Assignment and increment/decrement operators are not allowed.",
                    out errorCode, out message);
            if (Regex.IsMatch(masked,
                @"\b[A-Za-z_]\w*\s*<[^;\r\n]{1,160}>\s*\("))
                return Refuse("restricted_syntax_denied",
                    "Explicit generic method arguments are not allowed; use type inference.",
                    out errorCode, out message);

            foreach (var keyword in ForbiddenKeywords)
                if (HasToken(masked, keyword))
                    return Refuse("restricted_syntax_denied",
                        $"Keyword '{keyword}' is not allowed.", out errorCode, out message);
            foreach (var root in ForbiddenRoots)
                if (HasRoot(masked, root))
                    return Refuse("restricted_api_denied",
                        $"API root '{root}' is outside the snapshot query surface.",
                        out errorCode, out message);

            var sourceCalls = 0;
            foreach (Match match in InvocationPattern.Matches(masked))
            {
                var call = match.Groups[1].Value;
                if (!AllowedCalls.Contains(call))
                    return Refuse("restricted_call_denied",
                        $"Method '{call}' is not in the restricted query allow-list.",
                        out errorCode, out message);
                if (IsSourceCall(call)) sourceCalls++;
            }
            if (sourceCalls > MaximumSourceCalls)
                return Refuse("restricted_query_too_complex",
                    $"At most {MaximumSourceCalls} snapshot source calls are allowed.",
                    out errorCode, out message);

            var lambda = masked.IndexOf("=>", StringComparison.Ordinal);
            if (lambda >= 0 && masked.IndexOf("Q.", lambda, StringComparison.Ordinal) >= 0)
                return Refuse("restricted_query_too_complex",
                    "Snapshot source calls are not allowed inside lambdas.",
                    out errorCode, out message);

            errorCode = null;
            message = null;
            return true;
        }

        private static bool Refuse(
            string code, string reason, out string errorCode, out string message)
        {
            errorCode = code;
            message = reason;
            return false;
        }

        private static bool HasToken(string value, string token)
        {
            return Regex.IsMatch(value, @"\b" + Regex.Escape(token) + @"\b",
                RegexOptions.CultureInvariant);
        }

        private static bool HasRoot(string value, string root)
        {
            return Regex.IsMatch(value,
                @"(?<![.\w])" + Regex.Escape(root) + @"\b",
                RegexOptions.CultureInvariant);
        }

        private static bool IsSourceCall(string call)
        {
            return call == "SceneObjects" || call == "Components"
                || call == "Assets" || call == "Selection" || call == "EditorState";
        }

        private static string MaskLiterals(string expression)
        {
            var result = new StringBuilder(expression);
            for (var index = 0; index < expression.Length; index++)
            {
                var quote = expression[index];
                if (quote != '"' && quote != '\'') continue;
                var verbatim = quote == '"' && index > 0 && expression[index - 1] == '@';
                result[index] = ' ';
                for (index++; index < expression.Length; index++)
                {
                    result[index] = ' ';
                    if (verbatim && expression[index] == '"'
                        && index + 1 < expression.Length && expression[index + 1] == '"')
                    {
                        result[++index] = ' ';
                        continue;
                    }
                    if (!verbatim && expression[index] == '\\')
                    {
                        if (index + 1 < expression.Length) result[++index] = ' ';
                        continue;
                    }
                    if (expression[index] == quote) break;
                }
            }
            return result.ToString();
        }
    }
}
