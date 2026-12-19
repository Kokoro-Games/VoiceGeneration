# Changelog

## 0.1.1 — 2026-12-19

- Move the editor window to **Kokoro → Audio → Voice Generation**.
- Add the documentation URL to the package manifest and distribute DocFX sources separately.
- Exclude GitHub files from npm packages.

## 0.1.0 — 2026-12-18

### Added

- Register editor speech providers through a common API. VoiceStudio is the only bundled provider.
- Generate OmniVoice speech from text using local or remote VoiceStudio connections.
- Reuse voice profiles and generation presets through Unity ScriptableObjects and the project library.
- Preview waveforms, play and seek takes, export WAVs, and import or replace generated audio assets.
- Track generation stages, cancel the local wait, and inspect a timestamped session log.
- Monitor GPU memory and manage installed and loaded models from a dedicated tab.
- Integrate generation, discovery, validation and audio services into other editor tools through the public C# API.

### Compatibility

- Editor-only package targeting Unity 6000.0 with Unity Newtonsoft JSON 3.2.2.
- Package ID `com.kokoro.voicegeneration` and editor assembly `Kokoro.VoiceGeneration.Editor`. This pre-release rename has no migration layer.
