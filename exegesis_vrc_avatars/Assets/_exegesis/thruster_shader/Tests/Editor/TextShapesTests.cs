using System.Linq;
using Exegesis.Fx;
using Exegesis.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Exegesis.RcsThruster.Tests
{
    /// <summary>
    /// The FX text helpers (fx/Editor/TextShapes.cs; docs/tiny5-text.md): blobs resolve by name
    /// to the shader's index, reveal curves follow the blob's GIF timeline with stepped keys,
    /// callout slots map to the right vector component, and a blended transition into a
    /// selector state is refused.
    /// </summary>
    [TestFixture]
    public class TextShapesTests
    {
        private const string TextPath = "Assets/_exegesis/HUD_shader/Tests/Editor/GoldenImage/hud_text_test.tiny5";

        private static Tiny5TextInfo.BlobInfo Blob(string id)
        {
            AssetDatabase.ImportAsset(TextPath);
            var info = Tiny5TextInfo.Load(TextPath);
            Assert.IsNotNull(info, TextPath + " did not import");
            return info.Find(id);
        }

        /// <summary>A motion's problems, as the build sees them: through a one-state layer.</summary>
        private static string[] Problems(SelectorClip c) =>
            new LayerSpec("t").State("s", c).Default("s").Problems().ToArray();

        private static AnimationClip Write(SelectorClip c)
        {
            CollectionAssert.IsEmpty(Problems(c), "problems");
            var clip = new AnimationClip();
            c.WriteTo(clip);
            return clip;
        }

        private static float Constant(AnimationClip clip, string property, out System.Type type)
        {
            var b = AnimationUtility.GetCurveBindings(clip).Single(x => x.propertyName == "material." + property);
            type = b.type;
            var curve = AnimationUtility.GetEditorCurve(clip, b);
            Assert.AreEqual(curve.keys.First().value, curve.keys.Last().value, property + " is a constant");
            return curve.keys[0].value;
        }

        [Test]
        public void HudText_SelectsTheBlobByName_AndTypesItOnItsTimeline()
        {
            var post = Blob("post");
            var clip = Write(TextShapes.HudText("hud_post", TextPath, "post"));
            Assert.AreEqual(1f, Constant(clip, "_TextEnabled", out var type));
            Assert.AreEqual(typeof(MeshRenderer), type, "the HUD is a MeshRenderer");
            Assert.AreEqual(post.index, Constant(clip, "_TextBlob", out _));

            var reveal = AnimationUtility.GetEditorCurve(clip,
                AnimationUtility.GetCurveBindings(clip).Single(x => x.propertyName == "material._TextReveal"));
            Assert.AreEqual(post.Steps + 1, reveal.length, "one key per step plus the final hold");
            Assert.AreEqual(post.totalMs / 1000f, reveal.keys.Last().time, 1e-4f, "the clip lasts the whole timeline");
            for (int i = 0; i < reveal.length; i++)
            {
                Assert.AreEqual(AnimationUtility.TangentMode.Constant, AnimationUtility.GetKeyRightTangentMode(reveal, i), "stepped");
                Assert.Greater(reveal.keys[i].value, 0f);
                Assert.Less(reveal.keys[i].value, 1f);
                if (i > 0) Assert.GreaterOrEqual(reveal.keys[i].value, reveal.keys[i - 1].value);
            }
            // Mid-step values land in the right shader step: floor(reveal * steps) == step.
            for (int s = 0; s < post.Steps; s++)
                Assert.AreEqual(s, Mathf.FloorToInt(reveal.keys[s].value * post.Steps));
        }

        [Test]
        public void UnknownBlob_OrMissingAsset_IsAProblem()
        {
            StringAssert.Contains("no blob 'nope'", Problems(TextShapes.HudText("x", TextPath, "nope")).Single());
            StringAssert.Contains("no imported .tiny5", Problems(TextShapes.HudText("x", "Assets/missing.tiny5", "a")).Single());
            StringAssert.Contains("outside 0..63", Problems(TextShapes.CalloutSprite("x", 64, 0, 0)).Single());
        }

        [Test]
        public void CalloutText_DrivesItsSlotsShowAndOnComponents()
        {
            var boot = Blob("boot");
            var clip = Write(TextShapes.CalloutText("slot40_boot", TextPath, 40, "boot"));
            Assert.AreEqual(1000 + boot.index, Constant(clip, "_CalloutShowK.x", out var type));
            Assert.AreEqual(typeof(SkinnedMeshRenderer), type);
            var on = AnimationUtility.GetCurveBindings(clip).Single(x => x.propertyName == "material._CalloutOnK.x");
            Assert.AreEqual("ncho_callouts", on.path);
            Assert.AreEqual(boot.Steps + 1, AnimationUtility.GetEditorCurve(clip, on).length);
        }

        [Test]
        public void CalloutSprite_SelectsTheCell_AndTurnsTheSlotOn()
        {
            var clip = Write(TextShapes.CalloutSprite("slot5_cell", 5, row: 1, col: 2));
            Assert.AreEqual(1 * 4 + 2 + 1, Constant(clip, "_CalloutShowB.y", out _));
            Assert.AreEqual(1f, Constant(clip, "_CalloutOnB.y", out _));
        }

        [Test]
        public void BlendingIntoASelectorState_IsRefused()
        {
            LayerSpec Spec(float fade) => new LayerSpec("text_test")
                .State("idle", new ConstantClip("idle", new MaterialValue("ncho_callouts", "_CalloutOnA.x", 0f)))
                .State("show", TextShapes.CalloutSprite("show", 0, 0, 1))
                .Go("idle", "show", fade, Cond.If("p"))
                .Go("show", "idle", 0.25f, Cond.IfNot("p"))
                .Default("idle");

            Assert.IsTrue(Spec(0.25f).Problems().Any(p => p.Contains("must be instant")), "a 0.25 s blend into a selector state");
            Assert.IsFalse(Spec(0f).Problems().Any(), "instant is fine; blending OUT of it is too");
        }
    }
}
