# Kokoro.VoiceGeneration

Generate dialogue from text in the Unity Editor. Choose a voice, preview the waveform, and save the take as a WAV asset you can assign to an AudioSource. VoiceStudio runs on your own machine or on a remote server. The Unity package is editor-only, so a game can play saved clips without a server connection.

The package ID is `com.kokoro.voicegeneration`. **VoiceStudio** is the only built-in provider. **OmniVoice** is the currently supported model.

## Requirements

- Unity 6.0 or later as declared in the package manifest. Development checks used Unity 6000.3.24f1.
- A running VoiceStudio server with a complete, configured `k2-fsa/OmniVoice` installation for generation.
- Unity Package Manager resolves `com.unity.nuget.newtonsoft-json` 3.2.2. No other Kokoro packages are required.

Install the model in VoiceStudio first. The editor checks for an existing installation before warming it. The server may download missing weights to repair that installation.

## Installation

### From a local checkout or release archive

1. Clone the repository or extract the release ZIP to a stable folder outside your Unity project.
2. Open **Window → Package Manager** in Unity.
3. Select **+ → Install package from disk** and choose the package's `package.json`.
4. Open **Window → Kokoro → Voice Generation**.

### From GitHub

With Git installed and access to the repository, select **+ → Install package from git URL** in Package Manager. To follow the repository's default branch, use

```text
https://github.com/Kokoro-Games/VoiceGeneration.git
```

Once the release tag is published, pin version 0.1.0 with

```text
https://github.com/Kokoro-Games/VoiceGeneration.git#v0.1.0
```

Install one copy of the package per project. If the sources already live under `Assets`, avoid adding a second copy through Package Manager.

## Generate your first line

1. Start VoiceStudio. In Unity, open **Edit → Project Settings → Kokoro → Voice Generation**.
2. Select **Local Machine** for the default `http://127.0.0.1:3900/` connection. For a remote server, choose **Add server**, enter its HTTPS base URL and, if required, its token without the Bearer prefix.
3. Choose **Save and activate**, then **Test saved active server**. Switch connections later with the server selector in the Voice Generation window.
4. In **Generation → Voice**, choose a language or leave it on Auto. Start with the default voice.
5. Enter a line in **Speech**, for example “The last train leaves in five minutes.” Click **Generate Speech** or press Ctrl+Enter (Cmd+Enter on macOS) in the text field.
6. Listen in **Preview**. Choose **Save AudioClip…** to import a WAV under Assets or **Export WAV…** for a file outside the project.

Save a take you want to keep before generating another one or closing the window. **Replace** asks for confirmation and preserves references to the previously saved asset.

## Reuse a voice and settings

In the Project window, use **Create → Kokoro → Voice Generation → Voice Profile** to save a voice identity. Choose a server voice, reference recording, design instructions, or the engine default. A server voice belongs to its original connection.

Create a **Generation Preset** from the same menu for speed, target duration, seed, steps, guidance, paragraph spacing, denoising and WAV bit depth. Assign a default preset to the profile or select an override. Open **Library** in the Voice Generation window to apply either asset to the current line.

## Monitor and troubleshoot

| Symptom | What to check |
| --- | --- |
| Server unavailable | Check the URL and token in Project Settings. Test the saved connection, then click Refresh. |
| Generation unavailable | Open **Monitoring → GPU and models** and check the installed checkpoint and model status. Complete installation or license steps in VoiceStudio. |
| Reference clip rejected | Use a readable AudioClip with Decompress On Load or select a WAV file in the editor. Check the engine's reference duration limit. |
| A request failed | Expand **Generation → Log** for timestamped stages. Copy or clear the last 200 entries. Cancelling stops the local wait and may leave inference running on the server. |

Monitoring can refresh automatically while visible. Unloading a model can affect other users of a shared server.

## Data and settings

Generation sends the text, selected options and any reference audio to the selected server. Use a trusted server and recordings you have permission to use. Connections are stored per project and machine. Tokens stay in memory until script reload or editor exit. Changing a connection URL clears its token. Shared defaults live in `ProjectSettings/Kokoro.VoiceGeneration.json`.

## Editor API

Reference `Kokoro.VoiceGeneration.Editor` from an editor-only assembly. A minimal call inside an async method with a `CancellationToken token` is

```csharp
var request = Kokoro.VoiceGeneration.VoiceGeneration.CreateRequest("The train is here.");
var result = await Kokoro.VoiceGeneration.VoiceGeneration.GenerateAsync(request, token);
await Kokoro.VoiceGeneration.VoiceGeneration.Preview.PlayAsync(result, token);
```

The active provider handles generation. To target VoiceStudio explicitly, get `VoiceGeneration.Providers.Get("voicestudio")`. Only projects that register another provider see a provider selector. The editor displays Monitoring when GPU or model services are available.

See the [integration examples](Guides~/PublicAPI.md) for profiles, presets, explicit connections, validation, progress, saving and temporary clip ownership.

## License

The Unity integration uses the [BSD Zero Clause license](LICENSE.md). You can use, modify, sell and redistribute it without attribution. The server, models, dependencies and voice recordings have their own terms.

[Changelog](CHANGELOG.md) · [Report an issue](https://github.com/Kokoro-Games/VoiceGeneration/issues)
