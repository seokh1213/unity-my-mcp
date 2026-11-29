using NUnit.Framework;
using UnityOpenMcpBridge.ObjectRefs;

namespace UnityOpenMcpBridge.Tests
{
    public class AssetWritePathTests
    {
        [TestCase("Assets/VFX/Foo.vfx", ".vfx")]
        [TestCase("Assets/Foo.vfx", ".vfx")]
        [TestCase("Assets/A/B/C.mat", ".mat")]
        public void TryNormalize_AcceptsCanonicalAssetsPath(string input, string extension)
        {
            Assert.That(
                AssetWritePath.TryNormalize(input, extension, out var normalized, out var error),
                Is.True, error);
            Assert.AreEqual(input, normalized);
        }

        [TestCase("../Foo.vfx")]
        [TestCase("Assets/../Foo.vfx")]
        [TestCase("/tmp/Foo.vfx")]
        [TestCase("Foo.vfx")]
        [TestCase("Packages/Foo.vfx")]
        [TestCase("C:/Temp/Foo.vfx")]
        public void TryNormalize_RejectsPathOutsideAssets(string input)
        {
            Assert.That(
                AssetWritePath.TryNormalize(input, ".vfx", out var normalized, out var error),
                Is.False, "expected refusal for " + input);
            Assert.IsNull(normalized);
            Assert.IsNotEmpty(error);
        }

        [Test]
        public void TryNormalize_RejectsNonCanonicalForm()
        {
            // The caller keeps using its own string after validation, so an
            // accepted input must already be canonical.
            Assert.That(
                AssetWritePath.TryNormalize(
                    "Assets//VFX/./Foo.vfx", ".vfx", out _, out var error),
                Is.False);
            StringAssert.Contains("normalized", error);
        }

        [TestCase("Assets\\VFX\\Foo.vfx")]
        [TestCase(" Assets/VFX/Foo.vfx")]
        [TestCase("Assets/VFX/Foo.vfx ")]
        public void TryNormalize_RejectsInputTheCallerWouldReuseVerbatim(string input)
        {
            // Trimming or slash-flipping here would validate one path and let
            // the caller write another.
            Assert.That(
                AssetWritePath.TryNormalize(input, ".vfx", out var normalized, out _),
                Is.False, "expected refusal for '" + input + "'");
            Assert.IsNull(normalized);
        }

        [Test]
        public void TryNormalize_RejectsWrongExtension()
        {
            Assert.That(
                AssetWritePath.TryNormalize("Assets/Foo.mat", ".vfx", out _, out var error),
                Is.False);
            StringAssert.Contains(".vfx", error);
        }

        [Test]
        public void ScopeCovers_AcceptsAssetAndParentFolder()
        {
            Assert.IsTrue(AssetWritePath.ScopeCovers(
                new[] { "Assets/VFX/Foo.vfx" }, "Assets/VFX/Foo.vfx"));
            Assert.IsTrue(AssetWritePath.ScopeCovers(
                new[] { "Assets/VFX" }, "Assets/VFX/Foo.vfx"));
            Assert.IsTrue(AssetWritePath.ScopeCovers(
                new[] { "Assets" }, "Assets/VFX/Foo.vfx"));
        }

        [Test]
        public void ScopeCovers_RejectsUnrelatedScope()
        {
            Assert.IsFalse(AssetWritePath.ScopeCovers(
                new[] { "Assets/Other" }, "Assets/VFX/Foo.vfx"));
            Assert.IsFalse(AssetWritePath.ScopeCovers(
                new[] { "Assets/VFX/Foo" }, "Assets/VFX/Foo.vfx"));
            Assert.IsFalse(AssetWritePath.ScopeCovers(new string[0], "Assets/VFX/Foo.vfx"));
        }
    }
}
