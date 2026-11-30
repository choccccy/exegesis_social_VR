# ncho LED eyes

ncho's "eyes" are not eyes. They are LED strips: on each side of the face, two chevrons sit
side by side, front to back. Seen from ncho's left they read `<<`, and from the right `>>`. They
are pure **emission**: individual LED pixels switch on or off on the avatar's 512,
point-filtered, unmipmapped grid. Nothing deforms.

**Status:** the logic lives in `ncho_eyes_core.cginc`, used by two shaders:
- a standalone prototype shader, for fast iteration;
- a Poiyomi 11 third-party module ("Nchọ LED Eyes"), which is what ncho wears. It is built from the
  official [modular shader docs](https://www.poiyomi.com/modular-shader-system). See
  [The Poiyomi module](#the-poiyomi-module).

ncho's FX controller drives both through the same `_NchoEye*` properties. The module is **not**
templated on the third-party `Assets/Editor/Poi_PS1` module, which is suspected of causing lag on
some machines. PS1 runs code in every pass's vertex and fragment stages; this module runs only in
the base pass fragment.

## Behaviour

| Input | Effect |
|---|---|
| `v2/EyeX` (combined) | Each side has 4 **depth rows** (every chevron is 2 texels thick): rear chevron back/front half, front chevron back/front half. Within ±*Gaze X Deadzone* (0.55) all 4 are lit. Past it, looking to ncho's **own left** peels the left side from the **front** and the right side from the **rear**, one row per step, up to *Gaze X Max Peel* (2, i.e. one whole chevron) at *Gaze X Range* (0.8). Looking right mirrors this. The sign follows VRCFT (−X = looking left) and was confirmed in game.<br>Max Peel 2, looking toward a side: `####` → `###.` → `##..` (rear → front). |
| Config ▸ **Gaze X** (menu) | Off: gaze X is ignored and **both** chevrons on each side stay lit, as the old eyes were. Everything else still works. Saved and synced; defaults on. |
| `v2/EyeY` (combined) | Slides the lit window, eyeshadow included, along the strip **one texel column at a time**, up to *Gaze Y Max Shift* (8). Nothing moves within *Gaze Y Deadzone: Up / Down* (0.25 / 0.4); from there the shift ramps up to the full shift at *Gaze Y Range: Up* (0.375) looking up and *Down* (0.75) looking down, since trackers rarely report the two directions symmetrically. Columns slid in from past the end are dark, but the shift never pushes the lit window so far that fewer than *Gaze Y Keep Visible* (4) of its columns stay on the strip, so a squint stays visible. |
| `v2/EyeLidLeft/Right`, `v2/EyeSquintLeft/Right` | Per-eye blink through the authored frames; see below. Above 0.75 VRCFT reports **widen**: from *Lid Widen Start* (0.75) to *Full* (1.0) the eyeshadow winds back, a texel at a time, the top band by *Upper Widen Retract* (4: 8 → 4 texels) and the bottom by *Lower Widen Retract* (2: 2 → 0), each toward its own end. |
| `EyeTrackingActive` | An explicit false gives **neutral static**: relaxed open (lid 0.75, not widened), no shift, gaze centred. Defaults true; see [FX and parameters](#fx-and-parameters). |
| Eyeshadow (menu) | On/off. On dims the **top** *Eyeshadow Upper Height* (8) and **bottom** *Lower Height* (2) texels of every chevron to *Eyeshadow Level* (0.094 = 24/255, the old eyeshadow mask exactly). Both move with gaze Y (but not with *Keep Visible*'s clamp, so they don't jump while a squint opens), and the blink closes over them. They are shader settings, not a texture: `ncho_eyeshadow_glow_mask.png` is now only used by lemaitre and obi-me. |

**No smoothing.** The Beyond 2e + Baballonia + VRCFT data is jittery, and neither app offers
smoothing. A shader can't smooth over time, because it keeps nothing between frames. The
avatar-side option is an animator feedback layer (the `rcs_smooth` pattern), which was built and
then dropped on purpose: it would make the avatar one more complex part of the tracking stack.
Jitter is left to the tracking software.

### Blink

The blink is drawn, not computed: `ncho_eye_blink_steps.png` holds every frame (see
[Authoring the blink](#authoring-the-blink)). The current draft has **16 frames**, one texel column
per step, and contains the old 6-frame sheet's frames at 0, 4, 8, 10, 13 and 15. The shader only
decides which frame to show:

- **Lid:** fully open at and above *Lid Open At* (0.5), fully shut below *Lid Closed At* (0.1),
  with the frames in between spread evenly. With the old 6-frame sheet and these values this is
  exactly the old `[ncho]_blink` clip.
- **Squint:** nothing below *Squint On* (0.35). Just above it, the eye closes one frame. It goes
  up to *Squint Max* at *Squint Full* (0.6).
  - *Squint Max* is a fraction of the way to shut, rounded to the **nearest** frame.
  - The default 0.867 is frame 13 of 15, the old four-pixels-on frame that overlaps the middle
    of the head.
  - 0.3.0 rounded up instead: 0.867 × 15 = 13.005 became frame 14, one column below the midline.
- The eye shows whichever of the two is more closed. An LED is dark from its column's off frame
  onward.
- It is **stateless**, unlike the old FX squint state machine. That only *entered* squint while
  0.5 < lid < 0.9, and its lid exit needed lid < 0.5 **and** > 0.9 at once, so you couldn't
  blink while squinting. The one piece of state the eyes do need, holding the gaze through a
  blink, lives in the FX (see [Layers](#fx-and-parameters)).

> Neutral lights all four chevrons, like the old open frame; only a look past the deadzone starts
> peeling rows. (Before 0.6.0 neutral lit only the front two.) The neutral lid is **0.75**, VRCFT's
> relaxed open, everywhere: the not-tracking fallback, the input defaults and the FX parameter
> defaults. At 1.0 the eyes would read as widened, with the eyeshadow wound back. The module still defaults off
> (rcs-thrusters.md ▸ Footguns ▸ 1).

## Calibration

Every setting below sits under **Special FX ▸ Nchọ LED Eyes**, with a help box in the
inspector. All of them are baked in when the material is locked, so changing one means unlock,
change, re-lock; no FX rebuild is needed.

| Setting | Default | What it does | Turn it… |
|---|---|---|---|
| **Swap Sides** | off | Which texture half is ncho's left. Off = the texture-left half is ncho's **right** (correct for ncho). | Only if the prototype's *Chevron* debug view shows red on ncho's right. |
| **Flip Up Direction** (per texture half) | left half off, right half on | Which end of each chevron is the top of the face. | If gaze Y moves that side the wrong way, or its blink closes upward. |
| **Gaze X Deadzone** | 0.55 | Half-width of the neutral band (0–1 of VRCFT's full look). Inside it all 4 rows of each side are lit; just past it the first row peels. | **Up** if the eyes leave neutral too easily; **down** if they never do. |
| **Gaze X Range** | 0.8 | The gaze X at which the last row peels; the steps between are spread evenly from the deadzone. | **Down** for more sensitivity. |
| **Gaze X Max Peel** | 2 | Rows a side loses at the extreme: 1 = only the outermost row, 2 = one whole chevron (the pre-0.12 extreme), 3 = down to a single row. | To taste. |
| **Gaze Y Max Shift** | 8 | Texel columns the window and eyeshadow slide at a full look up or down. 0 disables gaze Y. | **Down** if gaze Y is too dramatic. |
| **Gaze Y Range: Up / Down** | 0.375 / 0.75 | How far you have to look up, or down, to reach the full shift. | **Down** for more sensitivity in that direction, **up** for less (e.g. raise *Down* if looking down moves the eyes too much). |
| **Gaze Y Deadzone: Up / Down** | 0.25 / 0.4 | Gaze Y within this much of centre, looking up or looking down, doesn't shift at all; the shift ramps from here to the *Range* values. Separate because trackers rarely report the two directions the same (one Beyond 2e setup reads about −0.7 to +0.4). | **Up** if the eyes twitch when looking roughly straight ahead in that direction. |
| **Gaze Y Keep Visible** | 4 | Gaze Y never leaves fewer than this many of the lit window's columns on the strip (or the whole window, if it's narrower). Keeps a squint visible; the open eye can still slide well off. | **Up** to keep more of the eye on the strip at the extremes. |
| **Lid Open At** | 0.5 | At and above this lid value the eye is fully open. | **Up** if blinks start too late. |
| **Lid Closed At** | 0.1 | Below this the eye is fully shut; frames between it and *Open At* are spread evenly. | **Up** if the eye never fully shuts. |
| **Lid Widen Start / Full** | 0.75 / 1.0 | The lid range VRCFT reports as widen. The eyeshadow winds back across it. | Lower *Full* if your tracker never reaches 1. |
| **Squint On** | 0.35 | Squint below this does nothing. | **Up** if the eye half-closes when you're not squinting. |
| **Squint Full** | 0.6 | The squint value that reaches *Squint Max*. | **Down** if your tracker's squint never gets this high (check it in VRChat's OSC debug). |
| **Squint Max** | 0.867 | How far a full squint closes the eye, as a fraction of the way to shut, rounded to the nearest frame. 0.867 is the old four-pixels-on frame. | To taste. |
| **Eyeshadow Level** | 0.094 | How bright the eyeshadow bands are (0.094 = 24/255, the old eyeshadow mask). 1 = no dimming. | To taste. |
| **Eyeshadow Upper / Lower Height** | 8 / 2 | With Eyeshadow on, how many texels (counted vertically on the face) at the top and bottom of each chevron dim to *Level*. The upper default matches the old mask. 0 turns a band off. | To taste. |
| **Eyeshadow Upper / Lower Widen Retract** | 4 / 2 | Texels each band winds back by at full widen, one at a time, each toward its own end. Lower 2 = the bottom band vanishes. | To taste. |
| **Write To Global Mask** | 2R, Replace | The global mask channel the module writes. Emission 0 must read the same one. | Only if 2R is ever needed for something else. |

The prototype shader has the same settings and defaults.

## Texture layout (the non-obvious part)

The UV island is **rotated about 90°**, so in the emission texture the chevrons *look* stacked
vertically:

- **Texture down = face forward.** In each texture half, the chevron lower in the texture is the
  **front** one. Rear chevrons span rows 82–88 and front ones rows 86–92 (top-down rows). Their
  row bands overlap, so a row split cannot separate them; that is why the LED map exists.
- **The texture-left half is ncho's _right_ side**, and the texture-right half is ncho's left
  (verified in the editor; "left" always means ncho's own left).
- **Texture horizontal = face vertical.** The direction is mirrored per side and can't be read
  from the PNGs. That's what the `Flip Up Direction` calibration toggles are for. They are set
  per **texture half**, not per ncho side, so toggling *Swap Sides* never flips gaze Y.
- Each LED is **2 texels wide × 1 tall**, even-aligned. There are 144 LED texels, 36 per chevron,
  in 18 texel columns per chevron. The eyes animate per **texel** column, not per LED.
- **Every chevron is 2 texels thick:** each texel column holds exactly 2 vertically adjacent
  texels. The lower one in the texture is the face-forward **half**. Gaze X peels these halves,
  so each side has 4 depth rows. The baker refuses a column that isn't exactly 2 adjacent texels.
- **The blink is a 1-D profile along the strip.** A texel's off frame depends only on its
  texel column within its chevron, never its row. Gaze Y relies on this, and the baker refuses
  to bake if it ever stops being true. (The eyeshadow bands are counted in the same columns.)
- The old blink sheet (`ncho_eye_blink_mask.png`, frame k at rows `80−16k … 95−16k`) is no
  longer a bake source. It is still `ncho.mat`'s Emission 0 `_EmissionMap`, at frame 0, which
  equals `ncho_eye_glow_mask.png`.

## Authoring the blink

`Assets/_exegesis/ncho/ncho_tex/ncho_eye_blink_steps.png`, 512²:

- **Frame k** is the LED region shifted **down** by 16k rows (rows `80+16k … 95+16k`).
- **Frame 0** must equal the glow mask (every LED lit).
- The **last frame** is the first one with no LED lit, and up to 31 frames fit.
- **Lit** = opaque white; anything else (the draft uses dark grey on unlit LEDs, to keep the
  layout visible) is off.
- Within a chevron, a texel column must be all lit or all dark in each frame, and once dark it
  stays dark.

Loop: edit in Aseprite → export the PNG → **Tools > Exegesis > ncho Eyes > Bake LED Map** →
`NchoEyeLedMapTests` (they check that the map reproduces every frame pixel-exactly). The baker
errors, naming the texel, on any rule above. The shader reads the frame count from the map, so
adding or removing frames needs no shader change.

## LED map

`Assets/_exegesis/ncho_eyes/ncho_eye_led_map.png` is baked by
**Tools > Exegesis > ncho Eyes > Bake LED Map** (`NchoEyeLedMapBaker.cs`) from:
- the glow mask, for which texels are LEDs;
- the blink sheet, for when each goes dark;
- 8-connected components, for which chevron each texel belongs to.

It is RGBA8, point filtered, no mips, uncompressed and linear; the baker sets the importer.

Each channel stores a small integer n as the byte `n × 8`. Non-LED texels are all zero, and
every LED texel is non-zero in all channels.

| Ch | Value |
|---|---|
| R | chevron × 2 + half + 1 (1–8). Chevron: 0 texture-left rear, 1 texture-left front, 2 texture-right rear, 3 texture-right front. Half: 1 = the lower (face-forward) texel of its column. |
| G | off frame: first blink frame (1 … N−1) at which the LED is dark |
| B | texel-column index from the chevron's texture-left end, + 1 |
| A | texel-column index from the chevron's texture-right end, + 1 |

**Profile block**, in the top-left corner (R = 0 throughout, so it never reads as an LED):
- rows 0–3 (top-down) = chevron id, x = texel column from the chevron's texture-left end:
  G = off frame. (Before 0.8.0, B held the baked eyeshadow brightness.)
- row 4, x 0: G = frame count N.
- rows 5–8 (chevron id), x = blink frame: G = lowest lit column + 1, B = highest + 1 (both 0
  when nothing is lit). *Gaze Y Keep Visible* clamps the shift with these.

The shader reads the column a gaze-Y shift brings in from here.

The map is plain pixels, but fix the sources and re-bake rather than painting it:
`NchoEyeLedMapTests` fails whenever the committed map differs from a fresh bake.

## Prototype shader

`Exegesis/ncho LED Eyes (proto)` lives in `ncho_eyes_proto.shader`. Its behaviour is all in
`ncho_eyes_core.cginc` (`NchoEyeLevel`), which has no lighting or pipeline code, so the Poiyomi
module includes it unchanged.

Material sections:

- **Inputs**: the properties FX drives (`_NchoEyeLidL/R`, `_NchoEyeSquintL/R`, `_NchoEyeX`,
  `_NchoEyeY`, `_NchoEyeTrackingActive`, `_NchoEyeGazeXEnable`, `_NchoEyeShadow`).
  - These names are a VRChat contract shared with the module.
  - `NchoEyeContractTests` checks that both shaders declare every one the controller animates.
- **Debug inputs**: *Use Debug Inputs* overrides all of the above with inspector sliders. Use it
  to test any combination without the HMD.
- **Debug View** (prototype only):
  - **Chevron**: red = ncho-left, blue = ncho-right, four brightness steps from the rear
    chevron's back half (dimmest) to the front chevron's front half (brightest).
  - **Blink Off Frame**.
  - **Face Vertical**: green = up.
  - **Emission Level**.
- **Calibration**: the same settings as the module (see [Calibration](#calibration)).

### Testing it

Put `ncho_eyes_proto.mat` (or any material on this shader with the LED map assigned) on a
duplicate of ncho's `Body`. Calibrate with *Debug View = Chevron*: bright red should be on
ncho's left, front. Then use *Face Vertical*: green should be at the top on both sides.

## The Poiyomi module

`Assets/_exegesis/ncho_eyes/PoiModule/` contains:
- `VRLTC_ExegesisNchoEyes.poiTemplateCollection`: the code and properties.
- `VRLM_ExegesisNchoEyes.asset`: the module (Id `Exegesis_NchoEyes`), which maps each section
  to its hook. Unity wrote it; don't hand-edit its `fileID`s.

Current version: **0.12.0** (history below).

| Section | Hook |
|---|---|
| Properties (Special FX ▸ Nchọ LED Eyes) | `SPECIALFX_PROPERTIES` |
| `#pragma shader_feature_local POI_NCHO_EYES` | `BASE_PASS_KEYWORDS` |
| Floats / the LED map texture | `BASE_PROPERTY_VARIABLES_EXPOSED` / `BASE_PROPERTY_VARIABLES` |
| `ApplyNchoEyes`, which `#include`s `ncho_eyes_core.cginc` | `FRAGMENT_BASE_FUNCTIONS` |
| `ApplyNchoEyes(poiMesh, poiMods);` | `FRAGMENT_BASE_INIT_LATE` |

Where it shows up: in **Special FX**, as its own foldout, at the **end** of the category (after
Squish), not directly under Emissions.
- Poi orders a category's sections by each template's `Queue`, then by module order. Every
  Special FX module, Emission included, is at Queue 100, and user modules sort after Poi's own,
  so no Queue value lands between Emissions and Glitter. A lower Queue would put it at the
  *top* of Special FX instead.
- Nesting it inside the Emissions group, or inside Emission 0, would mean adding a hook to Poi's
  emission template. `_PoiyomiShaders/` is gitignored and Poi updates replace it, so that change
  would be unversioned and silently lost.
- If Poi ever adds such a hook, moving the module there is a one-line keyword change in
  `VRLM_ExegesisNchoEyes.asset`.

How it works:
- **It writes a mask, not emission.** `ApplyNchoEyes` writes each texel's emission level into a
  global mask (2R by default, Replace): 1 on lit LEDs (dimmed by the eyeshadow bands while
  eyeshadow is on), 0 everywhere else. `ncho.mat`'s Emission 0 takes that channel as its mask
  (blending **Replace**). Poiyomi's emission code is untouched, so everything that animates
  Emission 0 keeps working: eye colour, strength, open/closed, voice, overlay and battery
  colours.
- **Order.** Poi fills the global masks from textures in `FRAGMENT_BASE_INIT`, and Emission
  applies in `FRAGMENT_BASE_COLOR_LATE`. `INIT_LATE` sits between the two.
- **2R was free on `ncho.mat`.** Anisotropics reads 1R, and global mask texture 3 fills 4R–4A.
  Check the other channels before changing it.
- **Cost.** It runs in the base pass fragment only. Every pixel reads the LED map once; LED
  pixels read it twice more (frame count and profile). There is no vertex, grab-pass or
  other-pass work.
- **Guards.** Everything is inside `//ifex _NchoEyesEnable==0` and `#ifdef POI_NCHO_EYES`, and the
  module defaults off. *Use Debug Inputs* is `//ifex`'d too, so a locked material without it
  carries no debug branch.
- **Help boxes** are Thry `[Helpbox(1)]` dummy `Int` properties (`_NchoEyeHelp*`), as Poi itself
  uses. Tooltips are quoted `''…''`, because Thry splits its `--{…}` options on commas.
- **The include.** The core is `#include "Assets/_exegesis/ncho_eyes/ncho_eyes_core.cginc"`. The
  locker inlines `Assets/` includes, so a locked shader is self-contained.
- **One declaration per line.** The locker rewrites a non-animated property's declaration into
  its constant line by line, and `float _A, _B;` became `float 0.0, 1.0;`, which is a compile
  error.
- **Verified in the headless clone (0.12.0, Unity 6000.0.67f1):**
  - module installed into Poiyomi Pro;
  - a copy of `ncho.mat` locked with its real settings, with 0 shader errors;
  - all 9 inputs stayed uniforms.

### Setting ncho up (in the Editor)

Installing rebuilds Poiyomi's shaders. Do it in the Editor, like PS1 was.
1. Unlock `ncho.mat` if it is locked. Open **Poi ▸ Installed Modules**, enable *Nchọ LED Eyes*
   and click **Apply & Rebuild Shaders**. That records it in
   `Poi/Settings/PoiInstalledModules.json` and rebuilds every Poiyomi shader, which takes several
   minutes.
2. On `ncho.mat`:
   - **Special FX ▸ Nchọ LED Eyes** (the last section of Special FX): turn on *Enable*. Set *LED
     Map* to `ncho_eye_led_map.png`. Leave *Write To Global Mask* at 2R / Replace.
   - **Emission 0 ▸ Emission Mask ▸ Global Mask:** 2R, Blending **Replace**. The FX sets this
     index in game anyway; see *Eyeshadow* below.
   - Under *Inputs*, right-click each of the nine inputs and choose **Animated (when locked)**.
     Otherwise locking bakes them to constants and the FX has nothing to drive.
3. **Tools ▸ Exegesis ▸ Build FX Controllers.**
4. Check without the HMD: *Debug Inputs ▸ Use Debug Inputs* on the material. Turn it off again
   before uploading.

### Changing the module after it is installed

- **Installed Modules won't rebuild for an edit.** It only counts shaders as out of date when the
  *set* of enabled modules changes, so after an edit its button stays greyed out. That covers
  the template collection, the hook mapping in `VRLM_ExegesisNchoEyes.asset`, and the version.
- **Rebuild with Poi ▸ Modular Shaders Generator instead.** Unlock first, tick *Poiyomi Pro*
  (plus any other Poiyomi shader a material using the module is on), click *Generate Shaders*,
  then re-lock.
- **Changed defaults don't reach existing materials.** A material keeps the values it saved, so a
  new default only applies to properties the material never had. A changed default for an
  existing property has to be set on `ncho.mat` too. A new *animated* input also needs
  **Animated (when locked)**.
- **Version:** semantic versioning, in `Version` in `VRLM_ExegesisNchoEyes.asset`. Bump it with
  every change to the module, so the version shown in Installed Modules says which code a shader
  was built from. **Also bump the `vX.Y.Z` at the end of the section title** (`m_start_nchoEyes`
  in the template collection), so the material inspector shows it too.
  - Patch for a fix, minor for a new feature or property.
  - Renaming or removing a property is breaking, because materials store values by property
    name and the FX animates them. Before 1.0 that bumps the minor version; after 1.0, the
    major.

| Version | Change |
|---|---|
| 0.1.0 | First module: lids, squint, gaze X/Y, tracking active. |
| 0.2.0 | Eyeshadow input; progressive squint; gaze Y in whole LEDs with *Gaze Y Full Shift At*. Defaults: deadzone 0.5, max shift 8, squint full 0.6. |
| 0.3.0 | Blink from the authored sheet: N frames, frame count read from the map. *Lid Step* replaced by *Lid Closed At*, *Squint Max Frame* by *Squint Max* (a fraction). Eyeshadow darkens the top of each chevron from the eyeshadow mask, and moves with gaze Y; *Eyeshadow Level* replaced by *Eyeshadow Strength*. Gaze Y back to per-texel steps, max shift 6. New *Gaze X Enabled* input. Help boxes and tooltips on every setting. |
| 0.4.0 | Eyeshadow is a checkbox: *Eyeshadow Strength* removed, the mask applies exactly. *Squint Max* rounds to the nearest frame, fixing 0.867 landing one frame too closed. |
| 0.5.0 | *Gaze Y Full Shift At* split into *Up* (0.3) and *Down* (0.5). *Gaze Y Max Shift* default 8. |
| 0.6.0 | Gaze X neutral lights both chevrons on each side; past the deadzone the side looked toward keeps only its rear and the other only its front. *Gaze X Deadzone* default 0.4. |
| 0.7.0 | New *Gaze Y Deadzone* (0.1) and *Gaze Y Keep Visible* (4), which keeps a squint on the strip when looking down or up; the LED map gains per-frame window extents (re-baked). *Gaze Y Full Shift At* relabelled *Gaze Y Range* (same properties). New *Eyeshadow Lower: Height / Level*. |
| 0.7.1 | *Eyeshadow Lower* defaults 2 texels high at 0.094, matching the top (0.7.0 had 4 at 0.5). Module title shows the version: *Nchọ LED Eyes v0.7.1*. |
| 0.8.0 | Eyeshadow top from settings too: new *Eyeshadow Upper: Height / Level* (8 / 0.094, the old mask exactly), sharing the code with *Lower*. The eyeshadow mask is no longer baked; the LED map's profile B channel is now a plain marker (re-baked). |
| 0.8.1 | Eyeshadow bands follow the gaze shift but not the *Keep Visible* clamp, so they no longer jump as a squint opens at full gaze down (squint 0.5 showed 4 bright texels, then 0.43 flipped the top 2 to eyeshadow). |
| 0.9.0 | One *Eyeshadow Level* (0.094) for both bands, replacing *Upper/Lower Level*. It reuses the 0.2.0 property name `_NchoEyeShadowLevel`, which `ncho.mat` still had saved at 0.094. |
| 0.10.0 | *Gaze Y Deadzone* split into *Up* and *Down* (0.1 each); `ncho.mat` seeded with its tuned 0.25 for both. |
| 0.11.0 | Defaults from in-game tuning on a Bigscreen Beyond 2e + Baballonia + VRCFT setup (gaze Y reads about −0.7 to +0.4): *Gaze X Deadzone* 0.55; *Gaze Y Range* 0.375 up / 0.75 down; *Gaze Y Deadzone* 0.25 up / 0.4 down; *Squint On* 0.35. |
| 0.12.0 | Gaze X peels **half-chevrons**: each side has 4 depth rows, peeled one per step from the deadzone to the new *Gaze X Range* (0.8), up to *Gaze X Max Peel* (2). The LED map's R now also encodes the half (re-baked). **Widen** (lid 0.75 → 1, new *Lid Widen Start / Full*) winds the eyeshadow back by the new *Upper / Lower Widen Retract* (4 / 2). Neutral lid 0.75 everywhere (shader fallback, input defaults, FX parameter defaults). |

## FX and parameters

- **Layers.** ncho's `eyes_led_*` layers replace the spritesheet `blink` layer, which is retired
  (`NchoAvatar.RetiredLayers`). There are eight: `eyes_led_lidl`, `_lidr`, `_squintl`,
  `_squintr`, `_x`, `_y`, `_tracking` and `_gaze_x`.
  - Each float layer holds one generated 1D tree (`Shapes.FloatToMaterial`) that copies its
    VRCFT parameter onto its `_NchoEye*` property on `Body`. Lids and squint run 0–1; gaze runs
    −1 to 1.
  - **Gaze hold.** `eyes_led_x` and `eyes_led_y` also have a `_hold` state, entered while either
    lid is below 0.5 (`NchoAvatar.GazeHoldBelowLid`). It plays the empty clip, and with Write
    Defaults off that leaves the material at the last gaze. The Beyond 2e + Baballonia + VRCFT
    setup reports a centred gaze once the eyes close, which swapped the chevrons back to front
    mid-blink.
  - `eyes_led_tracking` and `eyes_led_gaze_x` are bool toggles (`Shapes.BoolToMaterial`).
  - With `blink` gone, nothing scrolls `_EmissionMap_ST` any more. It stays at the material's
    identity, which shows the old sheet's frame 0, the fully open eyes, so the module alone
    decides which LEDs light.
- **Config ▸ Gaze X** (`eyes_gaze_x`, saved, synced, default on).
  - It sits in ncho's own Config menu, `ncho_config_menu.asset`, in the slot that is a
    placeholder "snub" toggle elsewhere.
  - lemaitre and obi-me share `shared_config_menu.asset`.
  - Both come from the same `CommonExpressions` builder (`Config()` / `NchoConfig()`), so they
    can't drift apart.
- **Eyeshadow.** The shared `eyeshadow` layer animates Emission 0's global mask index
  (`_EmissionMask0GlobalMask`), and an animated value beats the material's. Its shared clips
  write 0 (off) and 13 (4R, `ncho_eyeshadow_glow_mask`), and both break the LED eyes:
  - 0 disconnected them in game: all four chevrons lit and nothing moved. The Editor looked
    fine, because with no animator running it shows the material's 2R. This is the
    [rcs-thrusters.md ▸ Footguns](rcs-thrusters.md) shape.
  - 13 replaced eye tracking with the eyeshadow texture entirely.
  - So ncho's eyeshadow states play generated clips, `eyeshadow_on_led_eyes` and
    `eyeshadow_off_led_eyes`. Both write **5 (2R)** and set `_NchoEyeShadow` to 1 or 0, and the
    module draws the eyeshadow itself from its Upper/Lower settings. lemaitre and obi-me keep the
    shared clips.
  - `NchoEyeContractTests.Fx_NeverDisconnectsEmission0FromTheLedMask` pins it.
  - Because of this, ncho's eye emission depends on the module being enabled: with it off,
    nothing writes 2R and Emission 0 goes dark.
- **Parameters.**
  - `FT/v2/EyeLidLeft/Right`, `FT/v2/EyeSquintLeft/Right`, `FT/v2/EyeX` and `FT/v2/EyeY`
    (floats).
  - `EyeTrackingActive`: a bool. VRCFT names it with no `v2/` prefix and only sends it on load or
    when it changes. It **defaults to true**.
    - In the first in-game test every gaze and lid value arrived (OSC debug) but this one never
      did, so a default of false left the eyes in neutral for good.
    - True costs nothing: at the other inputs' defaults the shader draws exactly the neutral
      eyes anyway.
  - The lids default to **0.75** (VRCFT's relaxed open), not 1, which would read as widened.
    - An explicit false from VRCFT still switches to neutral.
  - `eyes_gaze_x`, above.
- **Face tracking is synced.** The six floats and `EyeTrackingActive` are synced, not saved
  expression parameters, so remote viewers see the eyes move: 49 bits, and ncho is at 146 of
  256. VRChat interpolates synced floats for remote viewers, so they see slightly smoother eyes
  than the wearer does.
  - Plain floats rather than VRCFT's binary parameters: there's bit budget to spare, and binary
    would need decoding layers in the FX.
  - The old combined `FT/v2/EyeLid`/`EyeSquint` are dropped from ncho's expression parameters,
    which saves 16 bits. They stay as animator parameters, because lemaitre and obi-me still
    blink from them, and retiring an animator parameter (`CommonParameters.Retired`) is global.
