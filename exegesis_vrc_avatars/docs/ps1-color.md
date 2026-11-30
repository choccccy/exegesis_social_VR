# PS1 color depth

A Poiyomi 11 third-party module, *PS1 Color Depth*. It reduces each pixel's final color to a
limited color depth using the PS1 GPU's 4×4 ordered dither. The default is 63 levels per channel
(6-bit, 64 values, tuned on ncho); 31 is the PS1's exact 15-bit output (5 bits per channel). It is the
color half of the PS1 look. The geometry half (vertex snapping and affine UVs) is TheCodeWarrior's
PS1 module in `Assets/Editor/Poi_PS1/`, and the two are independent.

Like the [LED eyes module](ncho-eyes.md), it is built from the official Poi modular-shader docs
and Poi's own feature modules. It is not modelled on Poi_PS1.

## Files

`Assets/_exegesis/ps1_color/`:
- `ps1_color_core.cginc`: the math (`PS1DitherOffset`, `PS1Quantize`, exact sRGB curves).
  It uses no Poi types.
- `PoiModule/VRLTC_ExegesisPS1Color.poiTemplateCollection`: properties and code.
- `PoiModule/VRLM_ExegesisPS1Color.asset`: the module (Id `Exegesis_PS1Color`). Unity wrote it,
  in the headless clone; don't hand-edit its `fileID`s.
- `Tests/Editor/`: `PS1ColorMath.cs`, a C# port of the core, and `PS1ColorTests.cs`.

Current version: **0.4.7**. The versioning rules are the eyes module's
([Changing the module](ncho-eyes.md#changing-the-module-after-it-is-installed)), including bumping
the `vX.Y.Z` in the section title.

| Section | Hook |
|---|---|
| Properties (Special FX ▸ PS1 Color Depth) | `SPECIALFX_PROPERTIES` |
| `#pragma shader_feature_local POI_EXEGESIS_PS1_COLOR` | `BASE_PASS_KEYWORDS` |
| Floats | `BASE_PROPERTY_VARIABLES_EXPOSED` |
| `#include` of the core | `FRAGMENT_BASE_FUNCTIONS` |
| The lighting snap | `FRAGMENT_BASE_INIT`, Queue **10** |
| The quantize step | `FRAGMENT_BASE_EMISSION_COMPOSITION`, Queue **1000** |

## Settings

| Setting | Default | What it does |
|---|---|---|
| **Levels Per Channel** | 63 | Steps per channel. 63 = 6-bit (values 0–63); 31 = PS1 5-bit (values 0–31). Lower is harsher. |
| **Dither Strength** | 1 | 1 = PS1 dither amplitude, 0 = plain banding. |
| **Dither Anchor** | Surface | *Surface* locks the pattern to the main texture's texels, so it stays put on the avatar and matches in both VR eyes. *Screen* is the PS1's screen-space pattern, which slides over the avatar when the camera or your head moves. |
| **Dither Cells Per Texel** | 1 | Surface anchor: cells across one main-texture texel. 2 gives each texel a 2×2 patch of the pattern. |
| **Dither Size Mode** | View Angle | Screen anchor only: how the dither cell is sized. *View Angle* keeps it the same apparent size on every monitor and headset. *Screen Pixels* is a fixed pixel count, which looks smaller on higher-resolution displays. |
| **Dither Size (arcminutes)** | 20 | View Angle mode: apparent size of one cell, in 1/60ths of a degree. A PS1 pixel on a TV across the room was about 3. Try 6–12 in VR. |
| **Dither Size (pixels)** | 4 | Screen Pixels mode: pixels per cell, 1–12 in the inspector (animations can go higher). Property `_PS1ColorDitherScale`. |
| **Snap Lighting To Cells** | on | Lights each dither cell as one block, so shading and the main light's shadow edges step with the cells instead of cutting through them. Off: lighting stays smooth per pixel and only the final color is reduced. |
| **Include Emission** | on | On: emission (LED eyes, glow) is reduced together with the surface. Off: emission is added afterwards, smooth. |

## How it works

- **Where it runs.** `FRAGMENT_BASE_EMISSION_COMPOSITION` is the last hook in Poi's base-pass
  fragment. At that point lighting, Post Processing and the alpha clip are done,
  `poiSurfaceEmission` is computed but not yet added, and fog is still to come. With *Include
  Emission* on, the module adds the emission into `finalColor`, quantizes the sum, and zeroes
  `poiSurfaceEmission`. Poi's own Neutral Emission module edits `poiSurfaceEmission` at the same
  hook at Queue 100, so this module uses 1000 to run after it.
- **"Reduce" means fewer steps, not darker.** The PS1 truncated, so its dither matrix averages −½
  unit and the output is slightly darkened. Here the offset is shifted by +½ unit and each value
  rounds to the nearest step. Averaged over a 4×4 tile, the output is within 1/16 of a step of the
  input (a test pins this).
- **HDR is kept.** The sRGB curve is applied exactly (not UnityCG's polynomial fit) and extended
  above 1, so emission at 3.0 comes out at about 3.0, snapped to the same grid. Bloom in worlds
  still sees bright emission.
- **Quantized in gamma space,** as the PS1 did on its display values. Quantizing linear values
  would give coarse bands in the shadows and fine ones in the highlights.
- **Surface anchor (default).** Dither cell = `floor(uv × textureSize × cellsPerTexel) & 3`, using
  the main texture's UV channel, tiling and size (`_MainTex_TexelSize`; 256 if there is no main
  texture).
  - **Why it's the default.** A screen-space pattern on a headset moves with your head, and each
    eye gets its own pattern that doesn't line up on the surface. Your eyes can't fuse the two, so
    the dither seems to float in front of the avatar and shimmer. On a PS1 the TV didn't move,
    so this never came up. Locked to texels, both eyes see the same cells at the surface's depth,
    and the dither reads like part of the pixel-art texture.
  - **Distance fade.** When a cell gets smaller than 2 screen pixels, the dither strength fades
    out, reaching 0 at 1 pixel, because smaller cells alias into shimmer. The fade comes from
    `fwidth` of the cell coordinate, so it is computed outside the anchor branch. Banding stays;
    only the dither fades.
  - **Limits.** The pattern breaks at UV seams (it looks like texture detail), and cell size
    follows each part's texel density. Negative and tiled UVs keep the pattern continuous.
- **Screen anchor.** Dither cell = `floor(poiCam.posScreenPixels / cellPixels) & 3`, which is
  screen space, like Poi's own alpha dithering. This is how the console did it. It's useful for
  desktop and screenshots.
- **View Angle sizing.** `cellPixels = arcminutes × π/10800 × ½ × _ScreenParams.y ×
  UNITY_MATRIX_P[1][1]`. `P[1][1]` is cot(vertical FOV / 2), so `½ × height × P[1][1]` is pixels per
  radian at the screen center. Each camera measures it for itself: per eye in VR (render scale
  included), the desktop camera at its own FOV, and mirrors and handheld cameras at theirs. A
  higher-resolution headset gets proportionally more pixels per cell, and a wider FOV fewer.
  Orthographic cameras have no angle, so they fall back to the pixel setting. The size is
  measured at the center; lens distortion and off-center pixels are not compensated, which is
  unnoticeable for a dither.
- **Lighting snap.** Reducing only the final color left lighting smooth per pixel: inside one
  cell, each pixel got its own light, so shadow edges and shading gradients stayed pixel-fine
  and cut through the cells. The snap moves each pixel's lighting inputs to the center of its
  cell before Poi lights it:
  - **Where.** `FRAGMENT_BASE_INIT` at Queue 10. Poi's fragment data (Queue 0) has filled
    `poiMesh` and `poiCam` by then, and its light data (Queue 20) hasn't read them yet.
  - **How.** It finds the screen offset `ds` from the pixel to its cell center. For Surface it
    solves `[ddx(c) ddy(c)]·ds = cellCenter − c` (Cramer's rule). For Screen it is simply the
    cell center minus the pixel. Each smooth input is then extrapolated as
    `a + ddx(a)·ds.x + ddy(a)·ds.y`. That is exact on flat triangles and close on curved ones.
  - **What moves.** `i.worldPos` and `poiMesh.worldPos`, `poiMesh.normals[0]`,
    `i._ShadowCoord` (the main light's screen-space shadow, under `SHADOWS_SCREEN`), and the
    view directions. The normal-mapped `normals[1]` isn't smooth across texels, so it isn't
    extrapolated; it is carried along with the geometric normal's change instead. Texture
    sampling is untouched.
  - **Safeguards.** The offset is scaled by the Surface distance fade. It is dropped where the
    solve breaks down (singular at UV seams or edge-on, or longer than 256 px).
  - **Silhouettes.** Near an edge, a pixel's cell center can be past the silhouette. There the
    extrapolated position and normal describe nothing real: the normal tilts away from the camera
    and the shadow lookup lands on another surface. Such a pixel doesn't snap at all and keeps
    its own lighting. A center counts as off-surface if the extrapolated normal faces the camera
    the other way from this pixel's normal. Or, where the depth texture exists (with screen-space
    shadows), if the depth there doesn't match this surface's extrapolated eye depth
    (`PS1DepthMatches`). The tolerance is 0.2% of the depth (about 2 mm at 1 m), plus the
    surface's depth change per pixel (for grazing angles), growing with the snap distance (for
    curvature). It has to be that tight: avatar parts are separate meshes a few millimeters
    apart, and the earlier fixed 2% (2 cm at 1 m) let a panel and the body under it pass as one
    surface, so edge cells borrowed the other mesh's lighting and shadow.
  - **Texel-centered shadow lookups.** The shadow mask is sampled with bilinear filtering, and a
    cell center rarely lands on a pixel center, so a moved lookup blended up to four mask
    texels. At an edge some of those belong to the other surface, while the depth check only
    tested one. So every moved lookup (cell centers, MSAA neighbors) is first put on the center
    of the texel it falls in (`PS1SnapToTexelCenter`). Seen as a lone bright block on ncho's
    pack where the bust overlaps it: the pack's cell read part of the lit bust's shadow value.
  - **MSAA edges.** The main light's shadow is a per-screen-pixel mask, worked out for whatever
    surface `_CameraDepthTexture` holds at that pixel. With MSAA, an edge pixel that this surface
    only partly covers is still shaded once, at the pixel center, which can belong to the
    surface behind or in front. Its samples would get that surface's shadow: lit dots on a
    shadowed edge, dark dots on a lit one. If an unsnapped pixel's own lookup fails the depth
    check, the first of its 8 neighbors that passes is used instead. Orthographic cameras keep
    their own lookup. Poi's *Clean Casted Shadows* uses the same depth test for its taps.
    - **What it can't fix.** Surfaces that don't use this module (world geometry, other
      people's avatars) still get the halo where your avatar's edge covers the pixel center.
      That is Unity's MSAA + screen-space shadow behavior, and it shows with the module off too.
  - **Side effect.** Anything after the lighting that reads positions or normals also becomes
    per cell: specular, rim, matcaps, reflections. That is intended for the PS1 look.
  - **Verified.** In renders from the headless clone (a sphere with `ncho.mat`, a soft
    shadowed directional light and a pole casting a shadow), the shadow stripe and the specular
    highlight step with the cells in both anchors. With the snap off they stay smooth.

## Limits

- **Base pass only.** Realtime pixel lights (the ForwardAdd pass) add their light on top
  without quantization, so a strong pixel light shows smooth gradients over the bands. Most
  VRChat worlds light avatars with probes and vertex lights. Quantizing each add pass separately
  would not help, because the sum of quantized values is not on the grid.
- The outline pass, shadow caster and other passes are untouched. The lighting snap is base
  pass only too, so pixel lights in the add pass stay smooth.

## Setting it up (in the Editor)

1. Unlock the materials. Open **Poi ▸ Installed Modules**, tick *PS1 Color Depth*, and click
   **Apply & Rebuild Shaders**. This takes several minutes.
2. On each material, open **Special FX ▸ PS1 Color Depth** (at the end of Special FX) and turn
   on *Enable*. The candidates are the materials that already use Poi_PS1: `ncho.mat`,
   `ncho_props.mat`, `lemaitre.mat`, `obi-me.mat`, `obi-me_glass.mat`.
3. Nothing is animated, so nothing needs *Animated (when locked)*. Lock as usual. The locker
   bakes the settings to constants and inlines the core.

**Verified in the headless clone (0.1.0, Unity 6000.0.67f1):** the module installed alongside
PS1 and the LED eyes, and all 27 Poiyomi shaders regenerated. Copies of `ncho.mat`,
`ncho_props.mat`, `lemaitre.mat` and `obi-me_glass.mat` locked with it enabled, with 0 shader
errors, and every pass compiled.

## History

| Version | Change |
|---|---|
| 0.1.0 | First module: N-level quantize in gamma space, centered PS1 dither, dither scale, include-emission toggle. |
| 0.1.1 | American spelling: the module and section are now *PS1 Color Depth*. No code change. |
| 0.2.0 | *Dither Size Mode*: View Angle (new default, resolution- and FOV-independent) or Screen Pixels. The pixel limit is raised from 4 to 12. |
| 0.3.0 | *Dither Anchor*: Surface (new default; locked to main-texture texels, fades out below 2 px per cell) or Screen (the previous behavior). |
| 0.4.0 | *Snap Lighting To Cells* (default on): lighting inputs and the main light's shadow lookup are moved to each cell's center (`FRAGMENT_BASE_INIT`, Queue 10), so shading and shadow edges step with the dither cells. |
| 0.4.1 | Defaults are now ncho's tuned settings: 61 levels, 20 arcminutes, 4 pixels. Existing materials keep the values they saved. |
| 0.4.2 | Default *Levels Per Channel* is 63 (exact 6-bit) instead of 61. |
| 0.4.3 | Fix: shadow fringes at silhouettes. The snapped shadow lookup is depth-checked, so it can't read another surface's shadow. |
| 0.4.4 | Fix: dotted lit or dark lines along silhouettes with MSAA. A lookup that fails the depth check falls back to a matching neighboring pixel. This also applies with *Snap Lighting To Cells* off, as long as the snap code is compiled in. |
| 0.4.5 | Fix: shading slivers at silhouettes with the snap on. A pixel whose cell center is off the surface (by facing or depth) now keeps its own lighting, not just its own shadow. |
| 0.4.6 | Fix: edge artefacts where one mesh overlaps another close behind it (a panel over the body). The depth check's tolerance is now 0.2% of the depth plus the surface's depth slope, not a fixed 2%, so meshes a few millimeters apart are told apart. |
| 0.4.7 | Fix: lone bright or dark cells where one mesh overlaps another (ncho's pack behind the bust). Moved shadow lookups are centered on a texel, so the bilinear-filtered mask can't blend in the other surface. Reproduced and verified from the scene's *Camera (1)*. |
