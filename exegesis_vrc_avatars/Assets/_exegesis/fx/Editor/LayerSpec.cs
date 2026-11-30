using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Exegesis.Fx
{
    /// <summary>
    /// One FX layer, written as code: its states, its transitions in evaluation order, and its
    /// default state. AvatarLayers turns these into real layers with Animator As Code.
    ///
    /// Written fluently so a layer reads top to bottom like the Animator window would show it:
    /// <code>
    /// new LayerSpec("HUD")
    ///     .State("HUD_off", Clips.Hud("HUD_off"))
    ///     .State("HUD_on", Clips.Hud("HUD_on"))
    ///     .Go("HUD_off", "HUD_on", 0f, Cond.If("IsLocal"), Cond.If("hud"))
    ///     .Go("HUD_on", "HUD_off", 0f, Cond.IfNot("IsLocal"))
    ///     .Go("HUD_on", "HUD_off", 0f, Cond.IfNot("hud"))
    ///     .Default("HUD_off");
    /// </code>
    ///
    /// Order matters twice over. States are created in the order given, and each state's
    /// transitions are evaluated in the order given - the first whose conditions pass wins.
    /// The snapshot baselines record both, so a port has to reproduce them exactly.
    ///
    /// Every transition starts as: no exit time (exitTime 0), fixed duration, no offset. That
    /// is what every hand-built layer used; anything else is opted into explicitly with the
    /// modifiers below, which apply to the transition added last.
    ///
    /// There is deliberately no Write Defaults option. Every state is Write Defaults OFF
    /// (ExegesisDefaultsProvider), which is what lets layers stack; a state that needed it on
    /// would have to be designed around instead. WriteDefaultsTests holds that line.
    /// </summary>
    public sealed class LayerSpec
    {
        public string Name { get; }
        public float Weight { get; private set; } = 1f;
        public string DefaultState { get; private set; }
        public List<StateSpec> States { get; } = new List<StateSpec>();
        public List<TransitionSpec> Transitions { get; } = new List<TransitionSpec>();

        public LayerSpec(string name)
        {
            Name = name;
        }

        public LayerSpec WithWeight(float weight)
        {
            Weight = weight;
            return this;
        }

        /// <param name="speed">Playback speed multiplier.</param>
        /// <param name="mirror">Mirrors the motion.</param>
        /// <param name="motionTime">
        /// Float parameter that drives normalized time instead of the clock - the clip becomes
        /// a lookup table indexed by the parameter.
        /// </param>
        public LayerSpec State(string name, string clipPath, float speed = 1f,
                               bool mirror = false, string motionTime = null)
        {
            States.Add(new StateSpec(name, clipPath, speed, mirror, motionTime));
            return this;
        }

        /// <summary>
        /// A state playing a motion the builder generates (a constant material clip, or a 1D
        /// blend tree of them) instead of a hand-authored .anim. See GeneratedMotion.
        /// </summary>
        public LayerSpec State(string name, GeneratedMotion motion)
        {
            States.Add(new StateSpec(name, motion));
            return this;
        }

        /// <summary>Adds an already-built state as-is. The shapes use it.</summary>
        internal LayerSpec State(StateSpec state)
        {
            States.Add(state);
            return this;
        }

        public LayerSpec Go(string from, string to, float duration, params Cond[] when)
        {
            Transitions.Add(new TransitionSpec(from, to, duration, when));
            return this;
        }

        /// <summary>
        /// A transition to the state machine's Exit, which re-enters at the default state. Used
        /// for one-shot states: do something, then fall back to the start.
        /// </summary>
        public LayerSpec Exit(string from, float duration, params Cond[] when)
        {
            Transitions.Add(new TransitionSpec(from, null, duration, when));
            return this;
        }

        /// <summary>
        /// Gives the last state a VRChat parameter driver, which runs once when the state is
        /// entered.
        /// </summary>
        /// <param name="localOnly">Runs only for the wearer. The heat system uses this, and its
        /// result then syncs.</param>
        public LayerSpec Drives(bool localOnly, params Drive[] drives)
        {
            States[States.Count - 1].Driver = new DriverSpec(localOnly, drives);
            return this;
        }

        /// <summary>Makes the last transition's duration normalized rather than in seconds.</summary>
        public LayerSpec NotFixedDuration()
        {
            Transitions[Transitions.Count - 1].FixedDuration = false;
            return this;
        }

        /// <summary>Gives the last transition an exit time (normalized).</summary>
        public LayerSpec AfterExitTime(float exitTime)
        {
            var t = Transitions[Transitions.Count - 1];
            t.HasExitTime = true;
            t.ExitTime = exitTime;
            return this;
        }

        public LayerSpec Default(string state)
        {
            DefaultState = state;
            return this;
        }

        /// <summary>Every clip path the layer plays, for validation before anything is built.</summary>
        public IEnumerable<string> ClipPaths => States.Where(s => s.ClipPath != null).Select(s => s.ClipPath);

        /// <summary>
        /// What is wrong with this spec, if anything. Checked for every layer before the build
        /// touches the controller, so a typo fails loudly instead of leaving half a controller.
        /// A missing clip is the important one: a state with no motion writes nothing, which
        /// with Write Defaults off is indistinguishable from the layer doing nothing at all.
        /// </summary>
        public IEnumerable<string> Problems()
        {
            var names = new HashSet<string>();
            foreach (var s in States)
            {
                if (!names.Add(s.Name)) yield return $"{Name}: duplicate state '{s.Name}'.";
                if (s.Motion != null)
                {
                    foreach (var p in s.Motion.Problems()) yield return $"{Name}: state '{s.Name}': {p}";
                }
                else if (AssetDatabase.LoadAssetAtPath<AnimationClip>(s.ClipPath) == null)
                    yield return $"{Name}: state '{s.Name}' plays a missing clip, {s.ClipPath}.";
            }

            foreach (var t in Transitions)
            {
                if (!names.Contains(t.From)) yield return $"{Name}: transition from unknown state '{t.From}'.";
                if (t.To != null && !names.Contains(t.To))
                    yield return $"{Name}: transition to unknown state '{t.To}'.";
                // Selectors (text blob, callout content) pick content by number: blending into
                // one passes through every value in between and flickers through other content.
                var into = t.To == null ? null : States.FirstOrDefault(s => s.Name == t.To);
                if (into?.Motion is SelectorClip && t.Duration > 0f)
                    yield return $"{Name}: the transition into '{t.To}' must be instant (duration 0): " +
                                 "it sets selector properties, and blending a selector flickers through other content.";
            }

            if (States.Count > 0 && DefaultState == null)
                yield return $"{Name}: has states but no default state.";
            if (DefaultState != null && !names.Contains(DefaultState))
                yield return $"{Name}: default state '{DefaultState}' does not exist.";
        }
    }

    public sealed class StateSpec
    {
        public string Name { get; }
        public string ClipPath { get; }
        public float Speed { get; }
        public bool Mirror { get; }
        public string MotionTime { get; }

        /// <summary>A generated motion, played instead of ClipPath (which is then null).</summary>
        public GeneratedMotion Motion { get; }

        /// <summary>The state's parameter driver, if it has one.</summary>
        public DriverSpec Driver { get; set; }

        public StateSpec(string name, string clipPath, float speed = 1f,
                         bool mirror = false, string motionTime = null)
        {
            Name = name;
            ClipPath = clipPath;
            Speed = speed;
            Mirror = mirror;
            MotionTime = motionTime;
        }

        public StateSpec(string name, GeneratedMotion motion)
        {
            Name = name;
            Motion = motion;
            Speed = 1f;
        }
    }

    /// <summary>
    /// One material property on one renderer, set to a constant. The renderer is at
    /// `RendererPath` under the avatar root (e.g. "Body"): a SkinnedMeshRenderer unless
    /// `rendererType` says otherwise (the HUD is a MeshRenderer).
    /// </summary>
    public readonly struct MaterialValue
    {
        public string RendererPath { get; }
        public string Property { get; }
        public float Value { get; }
        private readonly System.Type _rendererType;
        public System.Type RendererType => _rendererType ?? typeof(SkinnedMeshRenderer);

        public MaterialValue(string rendererPath, string property, float value, System.Type rendererType = null)
        {
            RendererPath = rendererPath;
            Property = property;
            Value = value;
            _rendererType = rendererType;
        }
    }

    /// <summary>
    /// A motion the builder makes itself, as a sub-asset of the controller, rather than an
    /// .anim authored by hand. For the cases where an authored clip would only ever hold one
    /// constant: copying a parameter onto a material property, or a two-value toggle.
    ///
    /// `Name` becomes the clip or tree's asset name, so it must be unique in the controller
    /// and stable (the snapshots record it).
    /// </summary>
    public abstract class GeneratedMotion
    {
        public string Name { get; }
        protected GeneratedMotion(string name) { Name = name; }
        internal abstract IEnumerable<string> Problems();
    }

    /// <summary>A one-frame clip holding constant material values.</summary>
    public sealed class ConstantClip : GeneratedMotion
    {
        public MaterialValue[] Values { get; }

        public ConstantClip(string name, params MaterialValue[] values) : base(name)
        {
            Values = values;
        }

        internal override IEnumerable<string> Problems()
        {
            // An empty clip writes nothing, which with Write Defaults off looks exactly like a
            // layer that does nothing. See docs/working-on-the-animators.md, Gotchas.
            if (Values == null || Values.Length == 0) yield return $"generated clip '{Name}' animates nothing.";
        }
    }

    /// <summary>
    /// A 1D blend tree over a float parameter. With a constant clip at each end it copies the
    /// parameter onto a material property, linearly, clamped to the end thresholds.
    ///
    /// A plain 1D tree, never a Direct tree: a Direct tree depends on a weight parameter
    /// arriving with its default of 1, and the RCS publish layers were measured dead in game
    /// because it did not (RcsAnimatorSetup.BuildPublishLayers).
    /// </summary>
    public sealed class Blend1D : GeneratedMotion
    {
        public string Param { get; }

        public (float Threshold, ConstantClip Clip)[] Children { get; }

        public Blend1D(string name, string param, params (float Threshold, ConstantClip Clip)[] children) : base(name)
        {
            Param = param;
            Children = children;
        }

        internal override IEnumerable<string> Problems()
        {
            if (Children == null || Children.Length < 2) yield return $"blend tree '{Name}' needs at least two children.";
            else
            {
                for (int i = 1; i < Children.Length; i++)
                    if (Children[i].Threshold <= Children[i - 1].Threshold)
                        yield return $"blend tree '{Name}' thresholds must increase.";
                foreach (var c in Children)
                    foreach (var p in c.Clip.Problems()) yield return p;
            }
        }
    }

    public sealed class DriverSpec
    {
        public bool LocalOnly { get; }
        public Drive[] Drives { get; }

        public DriverSpec(bool localOnly, Drive[] drives)
        {
            LocalOnly = localOnly;
            Drives = drives;
        }
    }

    public enum DriveOp { Set, Add }

    /// <summary>One parameter a driver changes. Set assigns; Add adds (negative to subtract).</summary>
    public readonly struct Drive
    {
        public DriveOp Op { get; }
        public string Param { get; }
        public float Value { get; }

        private Drive(DriveOp op, string param, float value)
        {
            Op = op;
            Param = param;
            Value = value;
        }

        public static Drive Set(string param, float value) => new Drive(DriveOp.Set, param, value);
        public static Drive Set(string param, bool value) => new Drive(DriveOp.Set, param, value ? 1f : 0f);
        public static Drive Add(string param, float value) => new Drive(DriveOp.Add, param, value);
    }

    public sealed class TransitionSpec
    {
        public string From { get; }

        /// <summary>The destination state, or null for the state machine's Exit.</summary>
        public string To { get; }
        public float Duration { get; }
        public Cond[] Conditions { get; }
        public bool FixedDuration { get; set; } = true;
        public bool HasExitTime { get; set; }
        public float ExitTime { get; set; }

        public TransitionSpec(string from, string to, float duration, Cond[] conditions)
        {
            From = from;
            To = to;
            Duration = duration;
            Conditions = conditions;
        }
    }

    public enum ParamKind { Bool, Int, Float }

    /// <summary>
    /// A transition condition. The parameter's type is explicit because Greater and Less exist
    /// for both ints and floats, and Animator As Code needs to know which to declare.
    /// </summary>
    public readonly struct Cond
    {
        public string Param { get; }
        public ParamKind Kind { get; }
        public AnimatorConditionMode Mode { get; }
        public float Threshold { get; }

        private Cond(string param, ParamKind kind, AnimatorConditionMode mode, float threshold)
        {
            Param = param;
            Kind = kind;
            Mode = mode;
            Threshold = threshold;
        }

        public static Cond If(string p) => new Cond(p, ParamKind.Bool, AnimatorConditionMode.If, 0);
        public static Cond IfNot(string p) => new Cond(p, ParamKind.Bool, AnimatorConditionMode.IfNot, 0);
        public static Cond IntEq(string p, int v) => new Cond(p, ParamKind.Int, AnimatorConditionMode.Equals, v);
        public static Cond IntNe(string p, int v) => new Cond(p, ParamKind.Int, AnimatorConditionMode.NotEqual, v);
        public static Cond IntGt(string p, int v) => new Cond(p, ParamKind.Int, AnimatorConditionMode.Greater, v);
        public static Cond IntLt(string p, int v) => new Cond(p, ParamKind.Int, AnimatorConditionMode.Less, v);
        public static Cond Gt(string p, float v) => new Cond(p, ParamKind.Float, AnimatorConditionMode.Greater, v);
        public static Cond Lt(string p, float v) => new Cond(p, ParamKind.Float, AnimatorConditionMode.Less, v);
    }

    /// <summary>The two shapes most layers share. Anything else is written out with LayerSpec directly.</summary>
    public static class Shapes
    {
        /// <summary>One state, always on, no transitions: a baseline that other layers override.</summary>
        public static LayerSpec Neutral(string layer, string state, string clipPath,
                                        bool mirror = false, string motionTime = null)
        {
            return new LayerSpec(layer)
                .State(state, clipPath, mirror: mirror, motionTime: motionTime)
                .Default(state);
        }

        /// <summary>
        /// Two states on one bool: `whenTrue` while the parameter is true, `whenFalse` while it
        /// is false. Each state has exactly one way out, to the other.
        ///
        /// `trueFirst` and `startTrue` exist only because the hand-built layers were not
        /// consistent about which state came first or which was the default. Neither changes
        /// behaviour once the parameter has a value, but the snapshots record both.
        /// </summary>
        /// <param name="intoFalseNotFixed">
        /// The transition into the false state has a normalized duration. Only the touch layers
        /// do this, and with a duration of 0 it makes no difference; kept to match.
        /// </param>
        public static LayerSpec Toggle(string layer, string param, float fade,
                                       StateSpec whenTrue, StateSpec whenFalse,
                                       bool trueFirst, bool startTrue, bool intoFalseNotFixed = false)
        {
            var spec = new LayerSpec(layer);
            var order = trueFirst ? new[] { whenTrue, whenFalse } : new[] { whenFalse, whenTrue };
            foreach (var s in order)
                spec.State(s.Motion != null
                    ? new StateSpec(s.Name, s.Motion)
                    : new StateSpec(s.Name, s.ClipPath, s.Speed, s.Mirror, s.MotionTime));

            foreach (var s in order)
            {
                if (s == whenTrue)
                {
                    spec.Go(whenTrue.Name, whenFalse.Name, fade, Cond.IfNot(param));
                    if (intoFalseNotFixed) spec.NotFixedDuration();
                }
                else
                {
                    spec.Go(whenFalse.Name, whenTrue.Name, fade, Cond.If(param));
                }
            }

            return spec.Default(startTrue ? whenTrue.Name : whenFalse.Name);
        }

        public static StateSpec S(string name, string clipPath, float speed = 1f,
                                  bool mirror = false, string motionTime = null) =>
            new StateSpec(name, clipPath, speed, mirror, motionTime);

        /// <summary>A state playing a generated motion.</summary>
        public static StateSpec S(string name, GeneratedMotion motion) => new StateSpec(name, motion);

        /// <summary>
        /// Copies a float parameter onto a material property: one state, a 1D tree with the
        /// property at `min` and `max` at the matching thresholds. Clip and tree names derive
        /// from the layer name.
        /// </summary>
        public static LayerSpec FloatToMaterial(string layer, string param, string rendererPath, string property,
                                                float min, float max)
        {
            var tree = new Blend1D(layer, param,
                (min, new ConstantClip($"{layer}_min", new MaterialValue(rendererPath, property, min))),
                (max, new ConstantClip($"{layer}_max", new MaterialValue(rendererPath, property, max))));
            return new LayerSpec(layer).State(layer, tree).Default(layer);
        }

        /// <summary>
        /// Copies a bool parameter onto a material property as 0 / 1. Bools cannot drive a
        /// blend tree, so this is a toggle between two constant clips.
        /// </summary>
        public static LayerSpec BoolToMaterial(string layer, string param, string rendererPath, string property)
        {
            return Toggle(layer, param, 0f,
                whenTrue: S($"{layer}_on", new ConstantClip($"{layer}_on", new MaterialValue(rendererPath, property, 1f))),
                whenFalse: S($"{layer}_off", new ConstantClip($"{layer}_off", new MaterialValue(rendererPath, property, 0f))),
                trueFirst: false, startTrue: false);
        }
    }
}
