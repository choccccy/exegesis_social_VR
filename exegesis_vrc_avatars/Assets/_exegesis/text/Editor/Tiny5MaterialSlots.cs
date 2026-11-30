using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Exegesis.Text
{
    /// <summary>
    /// Inspector helper: when a material's text pixels slot holds a .tiny5 asset, keep its
    /// order and table slots on that same asset's sub-assets, and list the blobs (the values
    /// the blob selector takes). Used by the HUD and callout inspectors.
    /// </summary>
    public static class Tiny5MaterialSlots
    {
        public static void Sync(MaterialEditor me, MaterialProperty pixels, MaterialProperty order, MaterialProperty table)
        {
            var tex = pixels.textureValue;
            var path = tex == null ? null : AssetDatabase.GetAssetPath(tex);
            if (path == null || !path.EndsWith(".tiny5"))
            {
                EditorGUILayout.HelpBox("Assign a .tiny5 text asset (docs/tiny5-text.md).", MessageType.None);
                return;
            }
            var subs = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Texture2D>().ToArray();
            var o = subs.FirstOrDefault(t => t.name == "order");
            var t2 = subs.FirstOrDefault(t => t.name == "table");
            if (order.textureValue != o) { me.RegisterPropertyChangeUndo("tiny5 order"); order.textureValue = o; }
            if (table.textureValue != t2) { me.RegisterPropertyChangeUndo("tiny5 table"); table.textureValue = t2; }

            var info = Tiny5TextInfo.Load(path);
            if (info?.blobs == null) return;
            var lines = info.blobs.Select(b => $"{b.index}: {b.id}   ({b.width}x{b.height}, {b.totalMs / 1000f:0.#} s)");
            EditorGUILayout.HelpBox("Blobs:\n" + string.Join("\n", lines), MessageType.None);
        }
    }
}
