using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Exegesis.Text
{
    /// <summary>
    /// The metadata of an imported .tiny5 file (its "blobs" sub-asset): each blob's index (the
    /// value the shaders select it by), size and timeline. Read by the FX helpers
    /// (Exegesis.Fx.TextShapes) to build reveal curves.
    /// </summary>
    [Serializable]
    public sealed class Tiny5TextInfo
    {
        [Serializable]
        public sealed class BlobInfo
        {
            public string id;
            public int index;
            public int width, height;
            public int characters;
            public int totalMs;
            /// <summary>When each step starts; the shader shows step s for reveal in [s, s+1) / steps.</summary>
            public int[] stepStartMs;

            public int Steps => stepStartMs.Length;

            /// <summary>The reveal value (0..1) that shows step s: the middle of its band.</summary>
            public float RevealFor(int step) => (step + 0.5f) / Steps;
        }

        public BlobInfo[] blobs;

        public BlobInfo Find(string id) => blobs?.FirstOrDefault(b => b.id == id);

        public static Tiny5TextInfo FromJson(string json) => JsonUtility.FromJson<Tiny5TextInfo>(json);

        /// <summary>Loads the metadata of an imported .tiny5 asset, or null if it has none.</summary>
        public static Tiny5TextInfo Load(string assetPath)
        {
            var meta = AssetDatabase.LoadAllAssetsAtPath(assetPath).OfType<TextAsset>().FirstOrDefault(t => t.name == "blobs");
            return meta == null ? null : FromJson(meta.text);
        }
    }
}
