using NUnit.Framework;
using UnityOpenMcpBridge.MetaTools;

namespace UnityOpenMcpBridge.Tests
{
    public class RestrictedCSharpPolicyTests
    {
        private static bool Valid(string expression)
        {
            return RestrictedCSharpPolicy.Validate(expression, out _, out _);
        }

        private static string Code(string expression)
        {
            RestrictedCSharpPolicy.Validate(expression, out var code, out _);
            return code;
        }

        [Test]
        public void AllowsSnapshotQuery()
        {
            Assert.IsTrue(Valid("Q.SceneObjects().Where(x => x.Name.StartsWith(\"A\")).Count()"));
            Assert.IsTrue(Valid("Q.Assets().Select(x => x.Path).ToArray()"));
        }

        [Test]
        public void RejectsDelegateCastInvocation()
        {
            // ((Func<string,string>)IO.File.ReadAllText)("Packages/manifest.json")
            Assert.AreEqual("restricted_syntax_denied",
                Code("((Func<string,string>)IO.File.ReadAllText)\n(\"Packages/manifest.json\")"));
            // Without generic arguments the text shape is not distinctive; the
            // tree walk still refuses the parenthesized callee.
            Assert.AreEqual("restricted_syntax_denied",
                Code("((Del)Q.SceneObjects)(\"Assets\")"));
        }

        [Test]
        public void AllowsPlainCasts()
        {
            // Casting a read-only value is not a delegate invocation; the tree
            // walk only restricts the callee of a call.
            Assert.IsTrue(Valid("(int)(Q.SceneObjects().Count())"));
            Assert.IsTrue(Valid("(float)Q.Assets().Count()"));
        }

        [Test]
        public void RejectsParenthesizedCallee()
        {
            // A parenthesized expression invoked as a delegate parses cleanly,
            // so only the tree walk can refuse it.
            Assert.AreEqual("restricted_syntax_denied",
                Code("(true ? Q.SceneObjects() : Q.SceneObjects())()"));
        }

        [Test]
        public void RejectsNullConditionalAccess()
        {
            Assert.AreEqual("restricted_syntax_denied",
                Code("Q.SceneObjects()?.Count()"));
        }

        [Test]
        public void RejectsUnknownCall()
        {
            Assert.AreEqual("restricted_call_denied",
                Code("Q.SceneObjects().Frobnicate()"));
            Assert.AreEqual("restricted_api_denied",
                Code("System.IO.File.ReadAllText(\"Packages/manifest.json\")"));
        }

        [Test]
        public void RejectsMutation()
        {
            Assert.AreEqual("restricted_mutation_denied",
                Code("Q.SceneObjects().Select(x => x.Name = \"a\")"));
        }
    }
}
