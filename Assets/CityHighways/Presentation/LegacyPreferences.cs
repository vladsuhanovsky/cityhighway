using System;
using UnityEngine;
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
using System.Runtime.InteropServices;
using System.Text;
#endif

namespace CityHighways.Presentation
{
    // Unity stores Windows preferences under the product name. Import only
    // this game's settings into PlayerPrefs. Never modify the old registry key.
    internal static class LegacyPreferences
    {
        const string Imported = "ViaTopia.ImportedSettings.v1";

        internal static string Key(string raw, out bool integer)
        {
            integer = false;
            if (string.IsNullOrEmpty(raw)) return null;
            int suffix = raw.LastIndexOf("_h", StringComparison.Ordinal);
            if (suffix > 0 && uint.TryParse(raw.Substring(suffix + 2), out _))
                raw = raw.Substring(0, suffix);
            switch (raw)
            {
                case "CityHighways.Display.v1":
                case "CityHighways.Setup.v1":
                case "CityHighways.Language":
                case "CityHighways.Net.Address":
                    return raw;
                case "CityHighways.TutorialDone.v1":
                case "CityHighways.TutorialGameDone.v1":
                case "CityHighways.CoopBriefing.v1":
                case "CityHighways.NewsSeen":
                    integer = true;
                    return raw;
            }
            if (raw.StartsWith("CityHighways.WardrobePreset.v1.", StringComparison.Ordinal)) return raw;
            integer = raw.StartsWith("CityHighways.Bookmark.", StringComparison.Ordinal);
            return integer ? raw : null;
        }

        internal static void ImportOnce()
        {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            if (!GameIdentity.Retail(Application.companyName, Application.productName) ||
                PlayerPrefs.HasKey(Imported)) return;
            try
            {
                if (!ReadSettings()) return;
                PlayerPrefs.SetInt(Imported, 1);
                PlayerPrefs.Save();
            }
            catch (Exception e)
            {
                Debug.LogWarning("ViaTopia: не удалось перенести настройки (" + e.GetType().Name + ").");
            }
#endif
        }

#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern int RegOpenKeyExW(IntPtr parent, string path, uint reserved, uint access, out IntPtr key);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern int RegEnumValueW(IntPtr key, uint index, StringBuilder name, ref uint chars,
            IntPtr reserved, out uint kind, [Out] byte[] value, ref uint bytes);
        [DllImport("advapi32.dll")]
        static extern int RegCloseKey(IntPtr key);

        static bool ReadSettings()
        {
            string path = Application.isEditor
                ? @"Software\Unity\UnityEditor\CityHighways\City Highways"
                : @"Software\CityHighways\City Highways";
            const int currentUser = unchecked((int)0x80000001);
            const uint queryValue = 1;
            int opened = RegOpenKeyExW(new IntPtr(currentUser), path, 0, queryValue, out var key);
            if (opened != 0) return opened == 2; // No previous installation.
            try
            {
                var name = new StringBuilder(512);
                var value = new byte[128 * 1024];
                for (uint index = 0; ; ++index)
                {
                    name.Clear();
                    uint chars = (uint)name.Capacity, bytes = (uint)value.Length;
                    int status = RegEnumValueW(key, index, name, ref chars, IntPtr.Zero, out uint kind, value, ref bytes);
                    if (status == 259) return true; // ERROR_NO_MORE_ITEMS
                    if (status == 234) continue; // Oversized or unrelated value.
                    if (status != 0) return false;
                    string pref = Key(name.ToString(), out bool integer);
                    if (pref == null || PlayerPrefs.HasKey(pref)) continue;
                    if (integer && kind == 4 && bytes == 4)
                        PlayerPrefs.SetInt(pref, BitConverter.ToInt32(value, 0));
                    else if (!integer && (kind == 1 || kind == 3))
                    {
                        var encoding = kind == 1 ? Encoding.Unicode : Encoding.UTF8;
                        PlayerPrefs.SetString(pref, encoding.GetString(value, 0, (int)bytes).TrimEnd('\0'));
                    }
                }
            }
            finally { RegCloseKey(key); }
        }
#endif
    }
}
