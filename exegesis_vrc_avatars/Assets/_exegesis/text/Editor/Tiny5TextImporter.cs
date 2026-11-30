using System;
using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Exegesis.Text
{
    /// <summary>
    /// Imports a .tiny5 text file (the GIF generator's script as JSON; docs/tiny5-text.md) into
    /// the textures the HUD and callout shaders draw text from. Re-imports by itself whenever
    /// the file, or the font JSON, changes.
    ///
    /// The asset's main object is the `pixels` texture; `order` and `table` are sub-assets, and
    /// so is `blobs`, a TextAsset of metadata for the FX helpers. Point filtered, uncompressed.
    /// </summary>
    [ScriptedImporter(1, "tiny5")]
    public sealed class Tiny5TextImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext ctx)
        {
            ctx.DependsOnSourceAsset(Tiny5Font.DefaultPath);
            Tiny5Baker baker;
            try
            {
                var font = Tiny5Font.Load(Tiny5Font.DefaultPath);
                var script = Tiny5Script.Parse(File.ReadAllText(ctx.assetPath));
                baker = new Tiny5Baker(font, script);
            }
            catch (Exception e)
            {
                ctx.LogImportError($"{ctx.assetPath}: {e.Message}");
                return;
            }

            if (baker.Missing.Count > 0)
                ctx.LogImportWarning($"{ctx.assetPath}: no glyph for {string.Join(" ", baker.Missing)} " +
                                     "(drawn as the error glyph). Add them to source/fonts/tiny5mk2.py.");
            if (baker.Problems.Count > 0)
            {
                foreach (var p in baker.Problems) ctx.LogImportError($"{ctx.assetPath}: {p}");
                return;
            }

            var pixels = baker.MakePixelsTexture();
            ctx.AddObjectToAsset("pixels", pixels);
            ctx.AddObjectToAsset("order", baker.MakeOrderTexture());
            ctx.AddObjectToAsset("table", baker.MakeTableTexture());
            ctx.AddObjectToAsset("blobs", new TextAsset(baker.MetadataJson()) { name = "blobs" });
            ctx.SetMainObject(pixels);
        }
    }
}
