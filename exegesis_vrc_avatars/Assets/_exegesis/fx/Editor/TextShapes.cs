using System;
using System.Collections.Generic;
using System.Linq;
using Exegesis.Text;
using UnityEditor;
using UnityEngine;

namespace Exegesis.Fx
{
    /// <summary>
    /// A generated clip that sets SELECTOR properties (which text blob, which callout content)
    /// as constants, and optionally plays a stepped REVEAL curve: a baked text blob's
    /// typewriter timeline, as the GIF generator times it (docs/tiny5-text.md).
    ///
    /// Selectors pick content by number, so a blend between two values passes through every
    /// value in between and flickers through other blobs or sprites. LayerSpec.Problems
    /// therefore rejects any transition INTO a state playing one of these with a duration > 0.
    /// The reveal curve uses constant (stepped) keys for the same reason: each step's value
    /// sits in the middle of its band, so the shader never lands between two steps.
    /// </summary>
    public sealed class SelectorClip : GeneratedMotion
    {
        public MaterialValue[] Selectors { get; }
        public MaterialValue? RevealTarget { get; }
        public (float Time, float Value)[] RevealKeys { get; }
        private readonly string _error;

        public SelectorClip(string name, MaterialValue[] selectors,
                            MaterialValue? revealTarget = null, (float, float)[] revealKeys = null,
                            string error = null) : base(name)
        {
            Selectors = selectors ?? new MaterialValue[0];
            RevealTarget = revealTarget;
            RevealKeys = revealKeys ?? new (float, float)[0];
            _error = error;
        }

        internal override IEnumerable<string> Problems()
        {
            if (_error != null) yield return $"generated clip '{Name}': {_error}";
            else if (Selectors.Length == 0) yield return $"generated clip '{Name}' selects nothing.";
            if (RevealTarget != null && RevealKeys.Length == 0) yield return $"generated clip '{Name}' has an empty reveal curve.";
        }

        /// <summary>Writes the curves into `clip`. Constants use the same two-key one-frame shape as ConstantClip.</summary>
        public void WriteTo(AnimationClip clip)
        {
            foreach (var v in Selectors)
                AnimationUtility.SetEditorCurve(clip, Binding(v), AnimationCurve.Constant(0f, 1f / 60f, v.Value));
            if (RevealTarget is MaterialValue r && RevealKeys.Length > 0)
            {
                var curve = new AnimationCurve(RevealKeys.Select(k => new Keyframe(k.Time, k.Value)).ToArray());
                for (int i = 0; i < curve.length; i++)
                {
                    AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Constant);
                    AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Constant);
                }
                AnimationUtility.SetEditorCurve(clip, Binding(r), curve);
            }
        }

        private static EditorCurveBinding Binding(MaterialValue v) =>
            EditorCurveBinding.FloatCurve(v.RendererPath, v.RendererType, "material." + v.Property);
    }

    /// <summary>
    /// Clips that show baked tiny5 text (a .tiny5 asset; docs/tiny5-text.md) on the HUD or on a
    /// callout slot, and that swap which sprite a callout slot shows. Blobs are named by their
    /// id in the .tiny5 file and resolved to the shader's index when the definition is built,
    /// so reordering the file never breaks a clip. Every transition into one of these states
    /// must be instant (SelectorClip).
    /// </summary>
    public static class TextShapes
    {
        public const string HudRendererPath = "Armature/Hips/Spine/Chest/Neck/Head/ncho_HUD";
        public const string CalloutRendererPath = "ncho_callouts";
        public const int CalloutSlots = 64;
        public const int TextContentBase = 1000;

        /// <summary>
        /// The HUD's text log shows blob `blobId`, typed out over the blob's own timeline
        /// (the clip's length). The state then holds the last frame.
        /// </summary>
        public static SelectorClip HudText(string name, string tiny5Path, string blobId,
                                           string rendererPath = HudRendererPath)
        {
            var blob = FindBlob(tiny5Path, blobId, out var error);
            if (blob == null) return new SelectorClip(name, null, error: error);
            return new SelectorClip(name,
                new[]
                {
                    Hud(rendererPath, "_TextEnabled", 1f),
                    Hud(rendererPath, "_TextBlob", blob.index),
                },
                Hud(rendererPath, "_TextReveal", 0f), RevealKeys(blob));
        }

        /// <summary>Hides the HUD's text log.</summary>
        public static SelectorClip HudTextOff(string name, string rendererPath = HudRendererPath) =>
            new SelectorClip(name, new[] { Hud(rendererPath, "_TextEnabled", 0f) });

        /// <summary>
        /// Callout `slot` (0-63) shows blob `blobId`, typed out over the blob's timeline. The
        /// reveal is the slot's on value, so the slot appears with the first step.
        /// </summary>
        public static SelectorClip CalloutText(string name, string tiny5Path, int slot, string blobId,
                                               string rendererPath = CalloutRendererPath)
        {
            if (!ValidSlot(slot, out var slotError)) return new SelectorClip(name, null, error: slotError);
            var blob = FindBlob(tiny5Path, blobId, out var error);
            if (blob == null) return new SelectorClip(name, null, error: error);
            return new SelectorClip(name,
                new[] { new MaterialValue(rendererPath, SlotProperty("_CalloutShow", slot), TextContentBase + blob.index) },
                new MaterialValue(rendererPath, SlotProperty("_CalloutOn", slot), 0f), RevealKeys(blob));
        }

        /// <summary>
        /// Callout `slot` (0-63) shows the atlas cell at (row, col), counted from the top left,
        /// fully on. The callout material's _AtlasGrid must have `atlasColumns` columns.
        /// </summary>
        public static SelectorClip CalloutSprite(string name, int slot, int row, int col, int atlasColumns = 4,
                                                 string rendererPath = CalloutRendererPath)
        {
            if (!ValidSlot(slot, out var slotError)) return new SelectorClip(name, null, error: slotError);
            if (col < 0 || col >= atlasColumns || row < 0)
                return new SelectorClip(name, null, error: $"atlas cell ({row}, {col}) is outside a {atlasColumns}-column atlas.");
            return new SelectorClip(name, new[]
            {
                new MaterialValue(rendererPath, SlotProperty("_CalloutShow", slot), row * atlasColumns + col + 1),
                new MaterialValue(rendererPath, SlotProperty("_CalloutOn", slot), 1f),
            });
        }

        /// <summary>"_CalloutOnK.x" for slot 40: 16 vectors A..P, 4 slots each.</summary>
        public static string SlotProperty(string prefix, int slot) =>
            prefix + "ABCDEFGHIJKLMNOP"[slot / 4] + "." + "xyzw"[slot % 4];

        /// <summary>Stepped reveal keys: each step's middle value from its start time; a final key holds the last.</summary>
        public static (float, float)[] RevealKeys(Tiny5TextInfo.BlobInfo blob)
        {
            var keys = new List<(float, float)>();
            for (int s = 0; s < blob.Steps; s++)
                keys.Add((blob.stepStartMs[s] / 1000f, blob.RevealFor(s)));
            keys.Add((blob.totalMs / 1000f, blob.RevealFor(blob.Steps - 1)));
            return keys.ToArray();
        }

        private static MaterialValue Hud(string path, string property, float value) =>
            new MaterialValue(path, property, value, typeof(MeshRenderer));

        private static bool ValidSlot(int slot, out string error)
        {
            error = slot >= 0 && slot < CalloutSlots ? null : $"callout slot {slot} is outside 0..{CalloutSlots - 1}.";
            return error == null;
        }

        private static Tiny5TextInfo.BlobInfo FindBlob(string tiny5Path, string blobId, out string error)
        {
            error = null;
            var info = Tiny5TextInfo.Load(tiny5Path);
            if (info == null)
            {
                error = $"no imported .tiny5 text at {tiny5Path}.";
                return null;
            }
            var blob = info.Find(blobId);
            if (blob == null)
            {
                error = $"{tiny5Path} has no blob '{blobId}' (it has: {string.Join(", ", info.blobs.Select(b => b.id))}).";
                return null;
            }
            if (blob.Steps == 0) error = $"blob '{blobId}' in {tiny5Path} has no steps.";
            return error == null ? blob : null;
        }
    }
}
