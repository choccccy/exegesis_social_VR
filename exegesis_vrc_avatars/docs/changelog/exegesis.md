# Changelog: Exegesis

All notable changes to the full Exegesis package (`exegesis-vX.Y.Z` releases, everything in
`Assets/_exegesis/`) are documented here. Props changes go in [props.md](props.md) *and* here,
since the props ship in this package too.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this
project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html). The release
workflow copies a version's section into its GitHub release; see [releasing.md](../releasing.md).

## [Unreleased]

### Added
- *PS1 Color Depth*, a Poiyomi module that reduces the final color to the PS1's 15-bit output
  with its 4×4 ordered dither. Emission is included without losing brightness. Enable it under
  *Poi > Installed Modules*; see `docs/ps1-color.md`.

### Fixed
- ncho's *Vertex Rounding* toggle no longer references a submenu that doesn't exist.
- ncho's *Blushie* menu entry no longer references an icon that was never committed; it has no
  icon for now.
- The `exegesis` scene's AudioLink player no longer points at a local video that isn't in the
  package; it's back on AudioLink's default YouTube URL.
- The `exegesis` scene no longer references a skybox material that doesn't exist.
- The README's install step now lists the *Nchọ LED Eyes* module, which ncho's eyes need to
  light up.
- The README's PS1 install step names the actual Poiyomi menu (*Poi > Installed Modules*), and
  no longer claims the PS1 effects are missing without it.

## [1.0.0] - 2026-11-05

### Added
- First release of the whole `Assets/_exegesis/` folder: onye Nchọgharị, mkpụrụobi mepụta,
  the Dr. Agnès Lemaître telepresence frame, the props, the HUD and RCS thruster shaders, and
  the `exegesis` scene.
- TheCodeWarrior's PS1 Poiyomi module, bundled at `Assets/Editor/Poi_PS1/`.

[Unreleased]: https://github.com/choccccy/exegesis_social_VR/compare/exegesis-v1.0.0...HEAD
[1.0.0]: https://github.com/choccccy/exegesis_social_VR/releases/tag/exegesis-v1.0.0
