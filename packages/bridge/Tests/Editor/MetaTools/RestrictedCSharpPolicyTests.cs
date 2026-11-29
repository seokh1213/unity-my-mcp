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
        }

        [Test]
        public void RejectsParenthesizedCallee()
        {
            Assert.AreEqual("restricted_syntax_denied",
                Code("(Q.SceneObjects)()"));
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
