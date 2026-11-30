using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Exegesis.Text.Tests
{
    /// <summary>
    /// The .tiny5 importer against the real GIF generator. The fixtures in Fixtures/ were made
    /// by Tools/fonts/make_parity_fixture.py, which runs exegesis-site's HUDgifGenerator.py
    /// unmodified and saves every frame. Each frame must equal the baked window at the step
    /// playing at that moment, decoded the way the shader decodes it: cursor on for a solid
    /// step, cursor on or off for a blinking one (the shader blinks on its own clock).
    /// Regenerate the fixtures after changing either the generator or a fixture .tiny5.
    /// </summary>
    public class Tiny5TextTests
    {
        private const string Fixtures = "Assets/_exegesis/text/Tests/Editor/Fixtures";

        [System.Serializable] private class FrameInfo { public int t, d; }
        [System.Serializable] private class BlobFrames { public string id, strip; public int width, height; public FrameInfo[] frames; }
        [System.Serializable] private class FramesFile { public string source; public BlobFrames[] blobs; }

        private static Tiny5Baker Bake(string tiny5Path) =>
            new Tiny5Baker(Tiny5Font.Load(), Tiny5Script.Parse(File.ReadAllText(tiny5Path)));

        public static IEnumerable<string> FixtureNames => new[] { "parity", "parity_bottom" };

        [TestCaseSource(nameof(FixtureNames))]
        public void Parity_EveryGifFrameMatchesTheBakedWindow(string name)
        {
            var baker = Bake($"{Fixtures}/{name}.tiny5");
            var frames = JsonUtility.FromJson<FramesFile>(File.ReadAllText($"{Fixtures}/{name}.frames.json"));
            var bg = (Color32)(Tiny5Script.ReadColor(Newtonsoft.Json.Linq.JObject.Parse(
                File.ReadAllText($"{Fixtures}/{name}.tiny5"))["CONFIG"]["BG_COLOR"]) ?? new Color32(0, 0, 0, 255));

            Assert.AreEqual(frames.blobs.Length, baker.Blobs.Count, "blob count");
            for (int bi = 0; bi < baker.Blobs.Count; bi++)
            {
                var blob = baker.Blobs[bi];
                var expected = frames.blobs[bi];
                Assert.AreEqual(expected.id, blob.Id, "blob order follows the events");
                Assert.AreEqual(expected.frames.Sum(f => f.d), blob.Layout.TotalMs, $"{blob.Id}: total duration");

                var strip = new Texture2D(2, 2);
                strip.LoadImage(File.ReadAllBytes($"{Fixtures}/{expected.strip}"));
                var stripPx = strip.GetPixels32();   // bottom-up
                int w = expected.width, h = expected.height;
                Assert.AreEqual(blob.Layout.Config.Width, w);
                Assert.AreEqual(blob.Layout.Config.Height, h);

                for (int f = 0; f < expected.frames.Length; f++)
                {
                    int t = expected.frames[f].t;
                    int step = blob.Layout.Steps.FindLastIndex(s => s.StartMs <= t);
                    Assert.GreaterOrEqual(step, 0);
                    var gif = new Color32[w * h];
                    for (int y = 0; y < h; y++)
                        for (int x = 0; x < w; x++)
                            gif[y * w + x] = stripPx[(strip.height - 1 - (f * h + y)) * w + x];

                    bool on = Same(gif, Over(baker.RenderWindow(bi, step, true), bg), out var diffOn);
                    bool off = Same(gif, Over(baker.RenderWindow(bi, step, false), bg), out _);
                    bool blinks = blob.Layout.Steps[step].Blink;
                    Assert.IsTrue(on || (blinks && off),
                        $"{name}/{blob.Id} frame {f} (t={t} ms, step {step}): differs from the GIF at {diffOn}");
                }
                Object.DestroyImmediate(strip);
            }
        }

        private static Color32[] Over(Color32[] px, Color32 bg) =>
            px.Select(p => p.a > 0 ? new Color32(p.r, p.g, p.b, 255) : new Color32(bg.r, bg.g, bg.b, 255)).ToArray();

        private static bool Same(Color32[] a, Color32[] b, out string where)
        {
            where = "";
            for (int i = 0; i < a.Length; i++)
                if (a[i].r != b[i].r || a[i].g != b[i].g || a[i].b != b[i].b)
                {
                    where = $"pixel {i} gif={a[i]} baked={b[i]}";
                    return false;
                }
            return true;
        }

        [Test]
        public void MissingGlyph_IsReported_AndDrawnAsTheErrorGlyph()
        {
            var baker = Bake($"{Fixtures}/parity.tiny5");
            CollectionAssert.AreEqual(new[] { "€" }, baker.Missing.ToArray());
        }

        [Test]
        public void Preroll_DrawsEarlierEventsAsAlwaysShown()
        {
            var baker = Bake($"{Fixtures}/parity.tiny5");
            var post = baker.Blobs.First(b => b.Id == "post").Layout;
            Assert.IsTrue(post.Canvas.Values.Any(p => p.Order == 0), "pre-rolled pixels have order 0");
            var boot = baker.Blobs.First(b => b.Id == "boot").Layout;
            Assert.IsFalse(boot.Canvas.Values.Any(p => p.Order == 0), "the first event has nothing to pre-roll");
        }

        [Test]
        public void Steps_StartHidden_AndEndFullyShown()
        {
            foreach (var name in FixtureNames)
                foreach (var b in Bake($"{Fixtures}/{name}.tiny5").Blobs)
                {
                    var steps = b.Layout.Steps;
                    Assert.AreEqual(0, steps[0].Shown, $"{b.Id}: the first step shows no typed characters");
                    Assert.AreEqual(b.Layout.CharCount, steps[steps.Count - 1].Shown, $"{b.Id}: the last step shows them all");
                    for (int i = 1; i < steps.Count; i++)
                        Assert.GreaterOrEqual(steps[i].Shown, steps[i - 1].Shown, $"{b.Id}: reveal never goes backwards");
                }
        }

        [Test]
        public void Importer_ProducesTexturesAndMetadata()
        {
            var path = $"{Fixtures}/parity.tiny5";
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var all = AssetDatabase.LoadAllAssetsAtPath(path);
            var main = AssetDatabase.LoadMainAssetAtPath(path) as Texture2D;
            Assert.IsNotNull(main, "the main object is the pixels texture (Unity names it after the file)");
            Assert.IsTrue(main.isDataSRGB, "pixels hold colours: sRGB");
            var textures = all.OfType<Texture2D>().Where(t => t != main).ToDictionary(t => t.name);
            CollectionAssert.AreEquivalent(new[] { "order", "table" }, textures.Keys);
            Assert.AreEqual(FilterMode.Point, main.filterMode);
            Assert.IsFalse(textures["order"].isDataSRGB, "order holds numbers: linear");
            Assert.AreEqual(TextureFormat.RGBAFloat, textures["table"].format);

            var info = Tiny5TextInfo.Load(path);
            Assert.IsNotNull(info);
            CollectionAssert.AreEqual(new[] { "boot", "post", "chat" }, info.blobs.Select(b => b.id).ToArray());
            var chat = info.Find("chat");
            Assert.AreEqual(2, chat.index);
            Assert.AreEqual(0, chat.stepStartMs[0]);
            Assert.Less(chat.RevealFor(chat.Steps - 1), 1f);
        }
    }
}
