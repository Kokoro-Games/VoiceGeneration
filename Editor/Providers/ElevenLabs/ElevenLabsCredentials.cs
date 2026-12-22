using System;
using System.Runtime.InteropServices;

namespace Kokoro.VoiceGeneration
{
    internal sealed class ElevenLabsCredentials
    {
        internal static readonly ElevenLabsCredentials Local = new("Kokoro.VoiceGeneration/ElevenLabs/" + UnityEngine.Application.dataPath);

#if UNITY_EDITOR_WIN
        const uint Generic = 1;
        const uint LocalMachine = 2;
        const int NotFound = 1168;
        readonly string target;

        internal ElevenLabsCredentials(string target)
        {
            this.target = target;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Credential
        {
            public uint Flags;
            public uint Type;
            public string TargetName;
            public IntPtr Comment;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
            public uint BlobSize;
            public IntPtr Blob;
            public uint Persist;
            public uint AttributeCount;
            public IntPtr Attributes;
            public IntPtr TargetAlias;
            public string UserName;
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CredRead(string target, uint type, uint flags, out IntPtr credential);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CredWrite(ref Credential credential, uint flags);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CredDelete(string target, uint type, uint flags);

        [DllImport("advapi32.dll")]
        static extern void CredFree(IntPtr buffer);

        static VoiceGenerationException Failure(int error) =>
            new($"Windows Credential Manager error {error}. Check access to your Windows credentials.");

        internal string Read()
        {
            IntPtr pointer;
            {
                if (!CredRead(target, Generic, 0, out pointer))
                {
                    int error = Marshal.GetLastWin32Error();
                    return error == NotFound ? null : throw Failure(error);
                }
            }//Validation
            try
            {
                var value = Marshal.PtrToStructure<Credential>(pointer);
                return Marshal.PtrToStringUni(value.Blob, (int)value.BlobSize / 2);
            }
            finally
            {
                CredFree(pointer);
            }
        }

        internal void Save(string key)
        {
            var value = new Credential
            {
                Type = Generic,
                TargetName = target,
                UserName = "ElevenLabs",
                Persist = LocalMachine,
                BlobSize = (uint)key.Length * 2,
                Blob = Marshal.StringToCoTaskMemUni(key)
            };
            try
            {
                if (!CredWrite(ref value, 0))
                {
                    throw Failure(Marshal.GetLastWin32Error());
                }
            }
            finally
            {
                Marshal.ZeroFreeCoTaskMemUnicode(value.Blob);
            }
        }

        internal void Clear()
        {
            if (!CredDelete(target, Generic, 0))
            {
                int error = Marshal.GetLastWin32Error();
                if (error != NotFound)
                {
                    throw Failure(error);
                }
            }
        }
#else
        string sessionKey;
        internal ElevenLabsCredentials(string target)
        {
        }

        internal string Read() => sessionKey;
        internal void Save(string key) => sessionKey = key;
        internal void Clear() => sessionKey = null;
#endif
    }
}
