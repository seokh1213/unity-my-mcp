using System;
using System.Collections;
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
            if (masked.Contains("?."))
                return Refuse("restricted_syntax_denied",
                    "Null-conditional member access is not allowed.",
                    out errorCode, out message);
            // A generic delegate cast followed by "(" is an indirect
            // invocation, e.g. ((Func<string,string>)IO.File.ReadAllText)(...).
            // The tree walk below rejects every callee that is not a plain
            // name; this text shape is the fallback when Roslyn is unavailable.
            // A plain cast with a parenthesized operand — (int)(Q.Count()) —
            // is a legitimate read-only expression and must not match.
            if (Regex.IsMatch(masked, @">\s*\)\s*\("))
                return Refuse("restricted_syntax_denied",
                    "Indirect invocation of a delegate is not allowed.",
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

            // Text matching alone cannot see call shapes: a cast plus a line
            // break turns any method into a call the pattern misses. Once
            // Roslyn is available, walk the tree and require the callee of
            // every invocation to be a plain name or member access.
            if (!ValidateSyntax(expression, out errorCode, out message))
                return false;

            errorCode = null;
            message = null;
            return true;
        }

        private static bool ValidateSyntax(
            string expression, out string errorCode, out string message)
        {
            errorCode = null;
            message = null;
            var tree = RoslynHost.ParseForPolicy("var __probe = (" + expression + ");");
            if (tree == null) return true; // Roslyn unavailable: text rules only.

            object root;
            try
            {
                // CSharpSyntaxTree.GetRoot has one optional CancellationToken
                // parameter, so GetRoot(Type.EmptyTypes) returns null and the
                // walk silently never ran. Try both shapes.
                var type = tree.GetType();
                var getRoot = type.GetMethod("GetRoot", Type.EmptyTypes)
                    ?? type.GetMethod(
                        "GetRoot", new[] { typeof(System.Threading.CancellationToken) });
                if (getRoot == null) return true;
                root = getRoot.GetParameters().Length == 0
                    ? getRoot.Invoke(tree, null)
                    : getRoot.Invoke(
                        tree, new object[] { System.Threading.CancellationToken.None });
            }
            catch
            {
                return true;
            }
            if (root == null) return true;

            var pending = new Stack<object>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                var node = pending.Pop();
                var kind = node.GetType().Name;
                if (kind == "InvocationExpressionSyntax")
                {
                    var callee = node.GetType().GetProperty("Expression")?.GetValue(node);
                    var calleeKind = callee?.GetType().Name;
                    string name = null;
                    if (calleeKind == "IdentifierNameSyntax" || calleeKind == "GenericNameSyntax")
                        name = ReadIdentifier(callee, "Identifier");
                    else if (calleeKind == "MemberAccessExpressionSyntax")
                        name = ReadIdentifier(
                            callee.GetType().GetProperty("Name")?.GetValue(callee), "Identifier");
                    else
                        return Refuse("restricted_syntax_denied",
                            "Only direct method calls are allowed in a restricted query.",
                            out errorCode, out message);

                    if (string.IsNullOrEmpty(name) || !AllowedCalls.Contains(name))
                        return Refuse("restricted_call_denied",
                            $"Method '{name ?? "?"}' is not in the restricted query allow-list.",
                            out errorCode, out message);
                }

                foreach (var child in ChildNodes(node))
                    if (child != null) pending.Push(child);
            }
            return true;
        }

        private static string ReadIdentifier(object node, string property)
        {
            try
            {
                var token = node?.GetType().GetProperty(property)?.GetValue(node);
                return token?.GetType().GetProperty("ValueText")?.GetValue(token) as string;
            }
            catch
            {
                return null;
            }
        }

        private static IEnumerable<object> ChildNodes(object node)
        {
            object list;
            try
            {
                list = node.GetType()
                    .GetMethod("ChildNodesAndTokens", Type.EmptyTypes)
                    ?.Invoke(node, null);
            }
            catch
            {
                yield break;
            }
            if (!(list is IEnumerable items)) yield break;
            foreach (var item in items)
            {
                if (item == null) continue;
                var isNode = item.GetType().GetProperty("IsNode")?.GetValue(item) as bool?;
                if (isNode != true) continue;
                object child = null;
                try
                {
                    child = item.GetType().GetMethod("AsNode", Type.EmptyTypes)
                        ?.Invoke(item, null);
                }
                catch
                {
                    // Ignore a shape the reflection surface does not expose.
                }
                if (child != null) yield return child;
            }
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
