# Kokoro.VoiceGeneration

Use this Unity 6 editor package to generate, preview and import speech from a local or remote VoiceStudio server. Prefer the existing services before building equivalents. Keep project-specific integration code outside this package and treat implementation changes as separate work unless explicitly requested.

- Reference `Kokoro.VoiceGeneration.Editor` from an editor-only assembly. Unity resolves Newtonsoft JSON 3.2.2. Use imported WAVs in player builds.
- Configure the connection under Project Settings → Kokoro → Voice Generation. Use HTTPS remotely. Only warm an installed OmniVoice checkpoint. Never initiate a new model installation.
- Start with [VoiceGeneration](Editor/API/VoiceGenerationFacade.cs) for request construction, validation, generation, preview and asset saving. Use the [provider contracts](Editor/Providers/Contracts/ProviderContracts.cs) for extensions. [VoiceStudio](Editor/Providers/VoiceStudio/VoiceStudioProvider.cs) is the only built-in provider. Use `CreateClient(serverId)` for an explicit VoiceStudio connection. A request's server ID checks identity without switching connections.
- Reuse [voice profiles](Editor/ScriptableObjects/VoiceProfileSO.cs) and [generation presets](Editor/ScriptableObjects/VoiceGenerationPresetSO.cs). Apply per-line overrides after request creation.
- Use the editor thread for Unity objects, registry access and asset operations. Destroy caller-owned temporary clips after use. Cancellation may leave inference running remotely. Keep credentials and speech text out of logs.

Use the `NameSO` suffix for ScriptableObject classes and matching filenames, for example `VoiceProfileSO`. Keep Voice Generation independent of private Kokoro packages.

See the [installation and editor guide](README.md) and [public API examples](Guides~/PublicAPI.md). Keep [consumer tests](Tests/PublicApi/PublicApiTests.cs) independent of internal APIs. Do not grant their assembly friend access.

## Documentation

The local [DocFX source](docfx_project~/index.md) includes the [architecture](docfx_project~/docs/architecture.md), [API map](docfx_project~/docs/api-overview.md), [provider extension guide](docfx_project~/docs/providers.md) and [documentation workflow](docfx_project~/docs/documentation.md). The source and generated site are Git-ignored. For a clone, extract the [DocFX source ZIP](https://github.com/Kokoro-Games/VoiceGeneration/releases/download/v0.1.1/Kokoro.VoiceGeneration-0.1.1-DocFX-source.zip) at the package root. Keep the shared Codex template read-only and generate metadata or build HTML only when requested.

## Verification workflow

Active mode: **Lightweight**

This is a temporary trial to reduce token use. Follow the active mode in future sessions unless the user requests a different scope. To restore the previous workflow, change only the active mode above to **Full**. A one-off request for more testing does not end the trial.

### Lightweight

- Read only relevant code and changed lines. Keep updates and reports short. Retrieve summaries first and inspect detailed logs only for failures.
- Check Unity compilation once after a coherent batch of code changes. Recheck after fixing errors. Skip compilation for documentation-only edits.
- Write or update useful tests where appropriate. Run only focused checks for the changed behavior. The user runs the full Edit Mode suite in Unity Test Runner unless they explicitly ask the agent to run it.
- Capture screenshots only when needed to verify or diagnose a visual change. Reserve clean-project validation for release preparation or explicit requests. Run live speech generation only on explicit request.
- Briefly report what was verified and any material gaps. Never imply that skipped checks passed.

### Full

- Restore agent-led verification. Compile and run the full Voice Generation Edit Mode suite after each implementation. Investigate failures, fix them and rerun affected checks.
- Verify changed UI and workflows in Unity, including relevant layouts and screenshots. Check standalone installation for dependency, packaging and release changes. Exercise relevant live-server workflows when authorized and available.
- Report results, blockers and remaining gaps.

### Reviewing the trial

When the user shares Test Runner results or reports a regression, identify any issue the lighter checks missed and the smallest check that could have caught it. When reviewing the trial, weigh saved time and token use against missed regressions, rework and manual testing effort. Use measured figures only when available. Keep both modes documented so the decision is reversible.
