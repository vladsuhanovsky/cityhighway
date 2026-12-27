#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
using System;
using System.Runtime.InteropServices;
using System.Text;

namespace CityHighways.Net
{
    // Generic credentials with session persistence disappear on Windows sign-out.
    public sealed class WindowsReconnectStore : IReconnectStore, IReturnCardStore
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

        [DllImport("advapi32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern bool CredDeleteW(string target, uint type, uint flags);

        const int CardLimit = 2400;
        const string CardPrefix = "CityHighways/return/v1/";

        string IReturnCardStore.ReadCard(string target) => ReadValue(CardPrefix + target, true);
        void IReturnCardStore.WriteCard(string target, string value)
        {
            if (!string.IsNullOrEmpty(value) && Encoding.UTF8.GetByteCount(value) <= CardLimit)
                WriteBytes(CardPrefix + target, Encoding.UTF8.GetBytes(value));
        }
        void IReturnCardStore.RemoveCard(string target) => CredDeleteW(CardPrefix + target, Generic, 0);

        public string Read(string target) => ReadValue(target, false);

        static string ReadValue(string target, bool card)
        {
            if (!CredReadW(target, Generic, 0, out var result)) return null;
            try
            {
                var value = Marshal.PtrToStructure<Credential>(result);
                if (value.blob == IntPtr.Zero || value.size == 0 || value.size > CardLimit) return null;
                if (!card) return value.size == 64 ? Marshal.PtrToStringAnsi(value.blob, 64) : null;
                var bytes = new byte[(int)value.size];
                Marshal.Copy(value.blob, bytes, 0, bytes.Length);
                return Encoding.UTF8.GetString(bytes);
            }
            finally { CredFree(result); }
        }

        public void Write(string target, string key)
        {
            if (!ReconnectCredentialCache.IsValid(key)) return;
            WriteBytes(target, Encoding.ASCII.GetBytes(key));
        }

        static void WriteBytes(string target, byte[] bytes)
        {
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
