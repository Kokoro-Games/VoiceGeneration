# Kokoro.VoiceGeneration editor integration

Reference `Kokoro.VoiceGeneration.Editor` from an **Editor-only** assembly. Call the helpers below on Unity's main thread. The imported WAV can ship with a game without the editor assembly.

## Generate through the active provider

In an async editor method, use the following pattern with a `CancellationToken token` and the imports from the complete example below.

```csharp
var request = Generation.CreateRequest("Welcome back.");
var check = Generation.Validate(request);
{
    if (!check.IsValid)
    {
        throw new ArgumentException(check.Message);
    }
}//Validation
var result = await Generation.GenerateAsync(request, token);
await Generation.Preview.PlayAsync(result, token);
```

A provider is the speech backend. A server is one connection to that backend. An engine is the synthesis implementation on that server. The bundled provider is VoiceStudio and the supported engine is OmniVoice.

## Generate and save on a selected VoiceStudio connection

Use the connection ID from `Generation.Servers.All`, or pass null for the active connection. A profile bound to a server must use its original connection. Setting a request's `ServerId` checks identity and does not redirect the request.

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using Kokoro.VoiceGeneration;
using UnityEngine;
using Generation = Kokoro.VoiceGeneration.VoiceGeneration;

public static class DialogueAudio
{
    public static async Task<AudioClip> SaveAsync(string text, VoiceProfileSO profile,
        VoiceGenerationPresetSO preset, string serverId, string filename, CancellationToken token)
    {
        var client = new VoiceStudioProvider(Generation.CreateClient(serverId));
        var request = Generation.CreateRequest(text, profile, preset);
        request.Engine = client.DefaultEngine;
        var path = Generation.Assets.DefaultPath(filename);
        {
            var check = client.Validate(request);
            if (!check.IsValid)
            {
                throw new ArgumentException(check.Message);
            }
        }//Validation

        var progress = new Progress<VoiceGenerationProgress>(update =>
        {
            Debug.Log(update.Message);
        });
        var result = await client.GenerateAsync(request, progress, token);
        return await Generation.Assets.SaveAsync(result, path, token);
    }
}
```

Pass an unused filename such as `Greeting.wav`. Saving never overwrites an existing file. For a deliberate replacement, use `Generation.Assets.ReplaceAsync(result, clip, token)` with a generated clip. For raw WAV data, keep `result.AudioBytes` and skip the save.

An explicit preset replaces the profile's default preset. Change individual request fields after construction to override the preset for one line. Local validation checks input and reference data without contacting the server. Generation requires installed OmniVoice. VoiceStudio may repair missing weights.

## Preview without importing

Add this method to the same class to play a result through the shared editor preview.

```csharp
public static async Task PreviewAsync(VoiceGenerationRequest request, CancellationToken token)
{
    var result = await Generation.GenerateAsync(request, token);
    await Generation.Preview.PlayAsync(result, token);
}
```

Call `Generation.Preview.Stop()` when finished with the shared preview. If your tool needs its own clip, use `await Generation.GenerateClipAsync(request, token)` and call `UnityEngine.Object.DestroyImmediate(clip)` after playback.

## Register a provider from another package

Implement [IVoiceGenerationProvider](../Editor/Providers/Contracts/ProviderContracts.cs) in an editor assembly. Supply a unique ID and display name, validate locally, observe cancellation and return a complete WAV in `VoiceGenerationResult`. Keep credentials, paths and speech text out of progress messages. A minimal provider supports plain text.

```csharp
public static void SelectExtension(IVoiceGenerationProvider provider)
{
    Generation.Providers.Register(provider);
    Generation.Providers.SetActive(provider.Id);
}
```

Register once per editor domain on the main thread. Registration alone keeps the user's current selection. Call `Generation.Providers.Unregister(provider.Id)` when removing an extension. To use a registered provider directly without changing selection, call `Generation.Providers.Get(id)` and pass it a request appropriate for its engine.

- Implement `IVoiceDiscoveryProvider` to advertise languages, reference audio, voice design, expression tags, speed and advanced settings. Populate only supported features.
- Implement `IVoiceServerProvider` for voices bound to a saved connection. The profile stores both provider and server IDs. Reference and design profiles remain portable.
- Implement `IVoiceMonitoringProvider` for GPU data or [IVoiceModelService](../Editor/Providers/Contracts/ModelContracts.cs) for model management. Only flag installed repositories as loadable when the provider can safely warm them.
- The [consumer tests](../Tests/PublicApi/PublicApiTests.cs) include a small offline implementation. It is confined to the test assembly.

## Integration contracts

- Use `IVoiceGenerationProvider` for generation and local validation. `VoiceGeneration.CreateClient(serverId)` returns a provider-specific VoiceStudio HTTP client. Pass a typed cancellation token or use `token: default` to distinguish overloads.
- The built-in provider reports percentages for model loading only. Generation completion precedes any asset import.
- Handle `OperationCanceledException` separately from `TimeoutException`. A cancelled request may continue running on the server. Use `VoiceGenerationException.ErrorCode` for service errors and `VoiceValidationResult.ErrorCode` for local checks.
- See the [consumer assembly tests](../Tests/PublicApi/PublicApiTests.cs) for offline examples using only public members.
