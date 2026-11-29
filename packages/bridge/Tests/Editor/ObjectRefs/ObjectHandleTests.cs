#pragma warning disable CS0618
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityOpenMcpBridge.ObjectRefs;
using UnityEngine;

namespace UnityOpenMcpBridge.Tests
{
    public class ObjectHandleTests
    {
        [Test]
        public static void Serialize_GameObject_IncludesObjectIdTypeNameAndPath()
        {
            var go = new GameObject("TestHandle_GO_Root");
            go.name = "TestHandle_GO_Root";

            try
            {
                var json = ObjectHandle.Serialize(go);

                Assert.That(json, Does.Contain("\"objectId\""), "Must include objectId");
                Assert.That(json, Does.Contain("\"type\":\"UnityEngine.GameObject\""), "Must include type");
                Assert.That(json, Does.Contain("\"name\":\"TestHandle_GO_Root\""), "Must include name");
                Assert.That(json, Does.Contain("\"path\""), "GameObject must include hierarchy path");
                // A scene object in an untitled scene has the Null global id
                // (identifier type 0); emitting it would be an unresolvable
                // locator, so the handle must carry it only when it is real.
                var identifier = GlobalObjectId.GetGlobalObjectIdSlow(go).ToString();
                var hasStableId = !identifier.StartsWith(
                    "GlobalObjectId_V1-0-", System.StringComparison.Ordinal);
                Assert.That(
                    json.Contains("\"globalId\""),
                    Is.EqualTo(hasStableId),
                    "globalId must be present exactly when the object has one");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public static void IsNullGlobalId_TreatsTheDefaultIdentifierAsNull()
        {
            // Every handle used to carry "GlobalObjectId_V1-0-..." because the
            // null check compared an int identifierType with the string "Null".
            var method = typeof(ObjectHandle).GetMethod(
                "IsNullGlobalId", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(method);
            Assert.IsTrue((bool)method.Invoke(null, new object[] { default(GlobalObjectId) }));
        }

        [Test]
        public static void Serialize_Component_IncludesGameObjectLocators()
        {
            var go = new GameObject("TestHandle_Comp_GO");
            var cam = go.AddComponent<Camera>();

            try
            {
                var json = ObjectHandle.Serialize(cam);

                Assert.That(json, Does.Contain("\"objectId\""), "Must include objectId");
                Assert.That(json, Does.Contain("\"type\":\"UnityEngine.Camera\""), "Must include component type");
                Assert.That(json, Does.Contain("\"gameObjectPath\""), "Component must include parent GameObject path");
                Assert.That(json, Does.Contain("\"gameObjectId\""), "Component must include parent GameObject instance ID");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public static void Serialize_Null_ReturnsNullLiteral()
        {
            Assert.AreEqual("null", ObjectHandle.Serialize(null));
        }

        [Test]
        public static void Resolve_ByInstanceId_ReturnsLiveObject()
        {
            var go = new GameObject("TestHandle_Resolve_GO");
            try
            {
                var instanceId =InstanceId.Of(go);
                var resolved = ObjectHandle.Resolve(
                    instanceId, "UnityEngine.GameObject", go.name, null, null, null,
                    out var error);

                Assert.IsNotNull(resolved, "Should resolve by instance ID");
                Assert.IsNull(error, "No error expected on successful resolution");
                Assert.AreSame(go, resolved, "Should return the same live object");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public static void Resolve_StaleInstanceId_ReturnsErrorGuidance()
        {
            // Use an instance ID that does not exist.
            var resolved = ObjectHandle.Resolve(
                999999999, "UnityEngine.GameObject", null, null, null, null,
                out var error);

            Assert.IsNull(resolved, "Should not resolve a non-existent instance ID");
            Assert.IsNotNull(error, "Must provide error guidance for stale handles");
            StringAssert.Contains("stale", error.ToLower(), "Error should mention staleness");
            StringAssert.Contains("domain reload", error, "Error should explain domain reload");
            StringAssert.Contains("re-acquire", error.ToLower(), "Error should guide re-acquisition");
        }

        [Test]
        public static void Resolve_FallsBackToName_WhenInstanceIdStale()
        {
            var go = new GameObject("TestHandle_Fallback_GO");
            try
            {
                // Use a stale instance ID but provide the name as fallback.
                var resolved = ObjectHandle.Resolve(
                    999999999, "UnityEngine.GameObject", "TestHandle_Fallback_GO", null, null, null,
                    out var error);

                Assert.IsNotNull(resolved, "Should fall back to name lookup");
                Assert.IsNull(error, "No error when a fallback succeeds");
                Assert.AreSame(go, resolved);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public static void ResolveJson_BareInteger_TreatsAsInstanceId()
        {
            var go = new GameObject("TestHandle_BareInt_GO");
            try
            {
                var id =InstanceId.Of(go).ToString();
                var resolved = ObjectHandle.ResolveJson(id, out var error);

                Assert.IsNotNull(resolved, "Bare integer should be treated as instance ID");
                Assert.IsNull(error);
                Assert.AreSame(go, resolved);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public static void ResolveJson_FullHandle_RoundTrips()
        {
            var go = new GameObject("TestHandle_RoundTrip_GO");
            try
            {
                var json = ObjectHandle.Serialize(go);
                var resolved = ObjectHandle.ResolveJson(json, out var error);

                Assert.IsNotNull(resolved, "Full handle should round-trip back to live object");
                Assert.IsNull(error);
                Assert.AreSame(go, resolved);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public static void ResolveJson_NullString_ReturnsError()
        {
            var resolved = ObjectHandle.ResolveJson("null", out var error);
            Assert.IsNull(resolved);
            Assert.IsNotNull(error);
        }

        [Test]
        public static void LooksLikeHandle_DetectsHandleJson()
        {
            Assert.IsTrue(ObjectHandle.LooksLikeHandle("{\"objectId\":12345,\"type\":\"UnityEngine.GameObject\"}"));
            Assert.IsFalse(ObjectHandle.LooksLikeHandle("12345"));
            Assert.IsFalse(ObjectHandle.LooksLikeHandle("hello"));
            Assert.IsFalse(ObjectHandle.LooksLikeHandle(null));
        }

        [Test]
        public static void Resolve_FallsBackToPath_WhenInstanceIdStale()
        {
            var parent = new GameObject("TestHandle_Path_Root");
            var child = new GameObject("TestHandle_Path_Child");
            child.transform.SetParent(parent.transform);

            try
            {
                var resolved = ObjectHandle.Resolve(
                    999999999, "UnityEngine.GameObject", null,
                    "TestHandle_Path_Root/TestHandle_Path_Child",
                    null, null, out var error);

                Assert.IsNotNull(resolved, "Should fall back to path lookup");
                Assert.IsNull(error);
                Assert.AreSame(child, resolved);
            }
            finally
            {
                Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public static void Resolve_ComponentFallback_FindsComponentOnParent()
        {
            var go = new GameObject("TestHandle_CompFallback_GO");
            var cam = go.AddComponent<Camera>();

            try
            {
                // Stale component instance ID, but provide the parent GameObject path.
                var resolved = ObjectHandle.Resolve(
                    999999999, "UnityEngine.Camera", null, null, null, null,
                    out var error, "TestHandle_CompFallback_GO", 0);

                Assert.IsNotNull(resolved, "Should find component via parent path fallback");
                Assert.IsNull(error);
                Assert.AreSame(cam, resolved);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // The shared typed-tool asset-path vocabulary: Assets/-relative,
        // forward slashes, no traversal, an enforced extension.
        [Test]
        public static void NormalizeAssetPath_PrefixesAssetsAndKeepsExtension()
        {
            var ok = ObjectReferenceResolver.TryNormalizeAssetPath(
                "Materials/Floor.mat", ".mat", out var normalized, out var error);

            Assert.IsTrue(ok);
            Assert.AreEqual("Assets/Materials/Floor.mat", normalized);
            Assert.IsNull(error);
        }

        [Test]
        public static void NormalizeAssetPath_RejectsTraversalSegment()
        {
            var ok = ObjectReferenceResolver.TryNormalizeAssetPath(
                "Assets/../Outside.asset", ".asset", out _, out var error);

            Assert.IsFalse(ok);
            StringAssert.Contains("must not contain '..'", error);
        }

        [Test]
        public static void NormalizeAssetPath_RejectsAbsolutePath()
        {
            var ok = ObjectReferenceResolver.TryNormalizeAssetPath(
                "/tmp/Floor.mat", ".mat", out _, out var error);

            Assert.IsFalse(ok);
            StringAssert.Contains("project-relative", error);
        }

        // A handle whose every locator missed reports what was tried, so an
        // agent can tell a stale handle from a wrong one.
        [Test]
        public static void Resolve_ErrorListsAttemptedLocators()
        {
            var resolved = ObjectReferenceResolver.Resolve(new ObjectReference
            {
                InstanceId = 999999999,
                TypeName = typeof(GameObject).FullName,
                HierarchyPath = "Missing/Path",
                Name = "MissingName",
            }, out var error);

            Assert.IsNull(resolved);
            StringAssert.Contains("instanceId=999999999", error);
            StringAssert.Contains("hierarchyPath='Missing/Path'", error);
            StringAssert.Contains("name='MissingName'", error);
        }

        // ===================== M30-polish Plan 4 — T4.4 long-backed IDs =====================

        // T4.4 — InstanceId.Parse must round-trip a value > int.MaxValue
        // (the Unity 6000.5+ 8-byte EntityId regime) without truncation. The
        // object_modify / component_modify / execute_csharp object_reference
        // call sites previously used int.TryParse, which silently returned
        // null for IDs above int.MaxValue. They now go through InstanceId.Parse
        // (long-backed); this unit test pins the round-trip so a future
        // regression to int.TryParse would be caught even on a < 6000.5 build.
        [Test]
        public static void InstanceIdParse_LargeValue_RoundTripsAsLong()
        {
            // A value that exceeds int.MaxValue (2147483647) but fits in long.
            const long large = 568105589213726936L;

            // Bare numeric string form (the call sites StripQuotes before
            // calling Parse, so Parse itself sees the clean numeric string).
            Assert.AreEqual(large, InstanceId.Parse(large.ToString()));
            // long input passes through.
            Assert.AreEqual(large, InstanceId.Parse(large));
            // int input widens cleanly.
            Assert.AreEqual(42L, InstanceId.Parse(42));

            // Null / empty / unparseable → 0 (no throw).
            Assert.AreEqual(0, InstanceId.Parse(null));
            Assert.AreEqual(0, InstanceId.Parse(""));
            Assert.AreEqual(0, InstanceId.Parse("not-a-number"));
        }
    }
}
