using System.Threading;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Kokoro.VoiceGeneration.Tests.Editor")]

namespace Kokoro.VoiceGeneration
{
    [UnityEditor.InitializeOnLoad]
    internal static class SpeechLifetime
    {
        static readonly CancellationTokenSource Lifetime = new CancellationTokenSource();
        internal static CancellationToken Token => Lifetime.Token;

        static SpeechLifetime()
        {
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += Lifetime.Cancel;
            UnityEditor.EditorApplication.quitting += Lifetime.Cancel;
        }
    }
}
