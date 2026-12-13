#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
using System;
using System.Runtime.InteropServices;
using System.Text;

namespace CityHighways.Net
{
    // Generic credentials with session persistence disappear on Windows sign-out.
    public sealed class WindowsReconnectStore : IReconnectStore
    {
        const uint Generic = 1;
        const uint Session = 1;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Credential
        {
            public uint flags, type;
            public string target, comment;
            public System.Runtime.InteropServices.ComTypes.FILETIME lastWritten;
            public uint size;
            public IntPtr blob;
            public uint persist, attributeCount;
            public IntPtr attributes, alias, user;
        }

        [DllImport("advapi32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern bool CredReadW(string target, uint type, uint flags, out IntPtr result);

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        static extern bool CredWriteW(ref Credential credential, uint flags);

        [DllImport("advapi32.dll", ExactSpelling = true)]
        static extern void CredFree(IntPtr result);

        public string Read(string target)
        {
            if (!CredReadW(target, Generic, 0, out var result)) return null;
            try
            {
                var value = Marshal.PtrToStructure<Credential>(result);
                if (value.size != 64 || value.blob == IntPtr.Zero) return null;
                return Marshal.PtrToStringAnsi(value.blob, 64);
            }
            finally { CredFree(result); }
        }

        public void Write(string target, string key)
        {
            if (!ReconnectCredentialCache.IsValid(key)) return;
            var bytes = Encoding.ASCII.GetBytes(key);
            var handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try
            {
                var value = new Credential
                {
                    type = Generic, target = target, persist = Session,
                    size = (uint)bytes.Length, blob = handle.AddrOfPinnedObject()
                };
                if (!CredWriteW(ref value, 0))
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            }
            finally
            {
                Array.Clear(bytes, 0, bytes.Length);
                handle.Free();
            }
        }
    }
}
#endif
