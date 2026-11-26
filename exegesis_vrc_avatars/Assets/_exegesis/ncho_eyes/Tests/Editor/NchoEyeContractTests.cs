using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;

namespace Exegesis.NchoEyes.Tests
{
    /// <summary>
    /// The LED eyes' material-property contract (AGENTS.md: material properties are a VRChat
    /// contract). ncho's FX controller animates _NchoEye* on Body; a property the shader does
    /// not declare is silently ignored in game, so the eyes would just sit at their defaults.
    /// </summary>
    public class NchoEyeContractTests
    {
        const string Controller = "Assets/_exegesis/ncho/ncho_anim/ncho_fx.controller";
        const string Module = "Assets/_exegesis/ncho_eyes/PoiModule/VRLTC_ExegesisNchoEyes.poiTemplateCollection";
        const string Proto = "Assets/_exegesis/ncho_eyes/ncho_eyes_proto.shader";

        static string[] AnimatedEyeProperties()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Controller);
            Assert.IsNotNull(controller, Controller);
            return controller.animationClips
                .SelectMany(AnimationUtility.GetCurveBindings)
                .Where(b => b.propertyName.StartsWith("material._NchoEye"))
                .Select(b => b.propertyName.Substring("material.".Length))
                .Distinct().OrderBy(p => p).ToArray();
        }

        static bool Declares(string shaderText, string property) =>
            Regex.IsMatch(shaderText, $@"(^|\s|\]){Regex.Escape(property)}\s*\(", RegexOptions.Multiline);

        [Test]
        public void Fx_DrivesAllEyeInputs()
        {
            CollectionAssert.AreEquivalent(new[]
            {
                "_NchoEyeLidL", "_NchoEyeLidR", "_NchoEyeSquintL", "_NchoEyeSquintR",
                "_NchoEyeX", "_NchoEyeY", "_NchoEyeTrackingActive", "_NchoEyeShadow", "_NchoEyeGazeXEnable",
            }, AnimatedEyeProperties());
        }

        [Test]
        public void EveryAnimatedEyeProperty_IsDeclaredByTheModuleAndTheProto()
        {
            string module = File.ReadAllText(Module), proto = File.ReadAllText(Proto);
            foreach (var p in AnimatedEyeProperties())
            {
                Assert.IsTrue(Declares(module, p), $"{p} is animated but the Poi module does not declare it");
                Assert.IsTrue(Declares(proto, p), $"{p} is animated but the proto shader does not declare it");
            }
        }

        /// <summary>
        /// Emission 0 only shows the LED eyes while its global mask points at the module's
        /// channel. The eyeshadow layer animates that index; its shared off clip used to write 0
        /// (off), which disconnected the LED eyes in game while the Editor looked fine. Every
        /// value ncho's FX writes must be the LED mask (5 = 2R); eyeshadow is drawn by the module.
        /// </summary>
        [Test]
        public void Fx_NeverDisconnectsEmission0FromTheLedMask()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Controller);
            var written = controller.animationClips
                .SelectMany(c => AnimationUtility.GetCurveBindings(c)
                    .Where(b => b.propertyName == "material._EmissionMask0GlobalMask")
                    .SelectMany(b => AnimationUtility.GetEditorCurve(c, b).keys.Select(k => (clip: c.name, value: k.value))))
                .ToArray();
            Assert.IsNotEmpty(written, "nothing writes _EmissionMask0GlobalMask; the eyeshadow layer should");
            foreach (var (clip, value) in written)
                Assert.AreEqual(5f, value, $"clip '{clip}' sets _EmissionMask0GlobalMask to {value}, not the LED mask (2R = 5)");
        }

        /// <summary>The module must cost nothing until enabled (AGENTS.md: new features default to a no-op).</summary>
        [Test]
        public void Module_DefaultsOff()
        {
            StringAssert.IsMatch(@"_NchoEyesEnable\s*\(""Enable"",\s*Float\)\s*=\s*0", File.ReadAllText(Module));
        }
    }
}
