# docs

Project documentation for the exegesis ncho VRChat avatar (Unity 6000.0.67f1, BiRP).

- **[project.md](project.md)** — repo layout, Unity/render pipeline, VRChat property
  contract, and the "check the lockfile before headless Unity" rule. Start here.
- **[testing.md](testing.md)** — the HUD shader regression test suite: EditMode +
  golden-image tests, the headless-clone workflow, the clean-room install test for release
  packages, and hard-won gotchas.
- **[hud-shader.md](hud-shader.md)** — HUD shader architecture, render model,
  animation-contract properties, cleanup targets, and the IR/radar roadmap.
- **[callouts.md](callouts.md)** — status callouts: constant on-screen-size labels anchored
  to bones, one material for all of them; the `_CalloutOn*` contract and the mesh/UV contract.
- **[rcs-thrusters.md](rcs-thrusters.md)** — the RCS thruster shader: the in-shader
  allocation, the vertex-colour channel budget, the FX layers, and a **Footguns** section
  that is worth reading before touching any of it.
- **[rcs-imu.md](rcs-imu.md)** — build spec for the optional PhysBone pendulum that gives
  the thrusters pitch and roll. Not currently on the avatar.
- **[accessories.md](accessories.md)** — the accessory slot system: one int per mount point,
  the Poiyomi tile census, the preset layer, and how the RCS visibility gates read it.
- **[ncho-eyes.md](ncho-eyes.md)** — ncho's LED-chevron eyes: the rotated UV layout, the
  baked LED map, the prototype shader and its debug/calibration controls.
- **[ps1-color.md](ps1-color.md)**: the *PS1 Color Depth* Poiyomi module: 15-bit color
  with the PS1's 4×4 ordered dither, the hook it uses, and how emission/HDR keeps its brightness.
- **[animator-generation.md](animator-generation.md)** — the two generator tools, the animator
  invariants they encode, and what a migration to Animator As Code would have to preserve.
- **[blender-addons.md](blender-addons.md)**: the Blender add-ons used on the `.blend`
  sources, where to get them, and how to bring them forward after a Blender upgrade.
- **[releasing.md](releasing.md)** — tag-triggered `.unitypackage` releases, what the
  package builder includes, and the Poiyomi must-be-unlocked rule and its pre-commit hook.
- **[changelog/](changelog/)** — one Keep a Changelog file per released package
  ([props](changelog/props.md), [exegesis](changelog/exegesis.md)); each version's section
  becomes its release notes.

`AGENTS.md` at the project root is the tool-agnostic entry point that points here.
`CLAUDE.md` is a thin file that `@import`s `AGENTS.md` (Claude Code auto-loads
`CLAUDE.md`); edit `AGENTS.md`, not `CLAUDE.md`.
