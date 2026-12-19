# Contributing to Kokoro.VoiceGeneration

We welcome bug reports, documentation fixes and pull requests for this Unity Editor package.

## Report a bug or suggest a feature

Search [existing issues](https://github.com/Kokoro-Games/VoiceGeneration/issues) first. For a bug, include your Unity and package versions, operating system, steps to reproduce, and expected and actual results. For connection issues, mention whether VoiceStudio runs locally or remotely.

Remove tokens, private server addresses and sensitive text from logs and screenshots. Only share recordings you have permission to publish.

For a new provider or a public API change, open an issue describing the workflow you want to support so we can discuss the design before you start.

## Set up a development checkout

1. Fork the repository, clone your fork and create a branch from `master`.
2. In a Unity 6 project, open **Window → Package Manager**, select **+ → Install package from disk** and choose the checkout's `package.json`.
3. Open **Kokoro → Audio → Voice Generation**. For live speech generation, follow the [VoiceStudio setup guide](../README.md).

## Make and test your change

- Keep editor code independent of private Kokoro packages. Use UI Toolkit and USS for editor UI.
- Keep provider-specific behavior in the provider. See the [public API examples](../Guides~/PublicAPI.md) for how other packages use the API.
- For behavior changes, add or update focused Edit Mode tests. Keep [public API tests](../Tests/PublicApi/PublicApiTests.cs) limited to APIs available to consumers.
- To discover package tests, add `com.kokoro.voicegeneration` to the top-level `testables` array in your Unity project's `Packages/manifest.json`. Open **Window → General → Test Runner**, select **EditMode** and run the affected tests.

## Submit a pull request

Target `master`. Explain what changed, link any related issue and list the checks you ran. Mention anything you could not verify. For visible editor changes, include a screenshot when useful. Leave generated documentation, release archives and local project settings out of the pull request.
