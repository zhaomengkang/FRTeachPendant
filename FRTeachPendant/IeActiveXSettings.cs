using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace FRTeachPendant
{
    /// <summary>
    /// Allows all ActiveX controls to run inside the embedded IE frame during
    /// this application's session. IE has no COM property for ActiveX
    /// permissions; they are governed by the Internet Explorer security zone
    /// registry entries (KB 182569). Previous values are saved on startup and
    /// restored on exit so the user's normal IE settings are not changed
    /// permanently.
    /// </summary>
    internal static class IeActiveXSettings
    {
        private const string ZonesRoot =
            @"Software\Microsoft\Windows\CurrentVersion\Internet Settings\Zones";
        // XP SP2+ / Protected Mode zone settings can override Zones values.
        private const string LockdownZonesRoot =
            @"Software\Microsoft\Windows\CurrentVersion\Internet Settings\Lockdown_Zones";
        private const string IeZoomKey = @"Software\Microsoft\Internet Explorer\Zoom";
        private const string IeSecurityKey = @"Software\Microsoft\Internet Explorer\Security";
        private const string IeInfoBarKey =
            @"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_SECURITYBAND";
        private const int NormalZoomFactor = 100000; // 100%

        // 0 = My Computer, 1 = Local Intranet, 2 = Trusted Sites,
        // 3 = Internet, 4 = Restricted Sites.
        private static readonly int[] ZoneIds = { 0, 1, 2, 3, 4 };

        // 0 = Enable, 1 = Prompt, 3 = Disable.
        private static readonly KeyValuePair<string, int>[] PolicyValues =
        {
            new KeyValuePair<string, int>("1001", 0),  // Download signed ActiveX controls
            new KeyValuePair<string, int>("1004", 0),  // Download unsigned ActiveX controls
            new KeyValuePair<string, int>("1200", 0),  // Run ActiveX controls and plug-ins
            new KeyValuePair<string, int>("1201", 0),  // Initialize/script ActiveX not marked safe
            new KeyValuePair<string, int>("1206", 0),  //Scripting of IE Web browser control
            new KeyValuePair<string, int>("1208", 0),  // Allow unused ActiveX without prompt
            new KeyValuePair<string, int>("1209", 0),  // Allow Scriptlets
            new KeyValuePair<string, int>("120A", 0),  // Override per-site ActiveX restrictions
            new KeyValuePair<string, int>("120B", 0),  // Override per-site ActiveX restrictions
            new KeyValuePair<string, int>("1400", 0),  // Active scripting
            new KeyValuePair<string, int>("1402", 0),  // Scripting of Java applets
            new KeyValuePair<string, int>("1405", 0),  // Script ActiveX marked safe for scripting
            new KeyValuePair<string, int>("1406", 0),  // Access data sources across domains: allow (eliminates "unspecified potential security risk" dialog)
            new KeyValuePair<string, int>("1407", 0),  // Allow paste operations via script
            new KeyValuePair<string, int>("1606", 0),  // Userdata persistence
            new KeyValuePair<string, int>("1607", 0),  // Navigate sub-frames across different domains
            new KeyValuePair<string, int>("1609", 0),  // Display mixed content: enable without prompt
            new KeyValuePair<string, int>("1804", 0),  // Launching applications and files in an IFRAME
            new KeyValuePair<string, int>("2000", 0),  // Binary and script behaviors
            new KeyValuePair<string, int>("2200", 0),  // Automatic prompting for file downloads
            new KeyValuePair<string, int>("2201", 1),  // Automatic prompting for ActiveX: off
            new KeyValuePair<string, int>("2500", 0),  // Protected Mode: off
            new KeyValuePair<string, int>("2702", 0),  // ActiveX Filtering: off
            new KeyValuePair<string, int>("1806", 0),  // Launching applications and unsafe files: enable (no "unspecified potential security risk" dialog)
            new KeyValuePair<string, int>("1A00", 0)   // Automatic logon with current credentials
        };

        private sealed class SavedValue
        {
            public string Path;
            public string Name;
            public object Value;
        }

        private static readonly List<SavedValue> savedValues = new List<SavedValue>();
        private static bool applied;

        private const uint WM_SETTINGCHANGE = 0x001A;
        private const uint SMTO_ABORTIFHUNG = 0x0002;
        private static readonly IntPtr HWND_BROADCAST = new IntPtr(0xFFFF);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SendMessageTimeout(
            IntPtr hWnd, uint Msg, IntPtr wParam, string lParam,
            uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        public static void Apply()
        {
            if (applied)
                return;
            applied = true;
            try
            {
                // HKLM policy may override HKCU zone settings; log if present.
                using (RegistryKey hklmPolicy = Registry.LocalMachine.OpenSubKey(
                    @"SOFTWARE\Policies\Microsoft\Windows\CurrentVersion\Internet Settings"))
                {
                    if (hklmPolicy != null)
                    {
                        object hklmOnly = hklmPolicy.GetValue("Security_HKLM_only");
                        if (hklmOnly is int && (int)hklmOnly == 1)
                        {
                            DiagnosticLog.Warn(
                                "IE Security_HKLM_only policy is enabled; HKCU ActiveX settings may be overridden");
                        }
                    }
                }

                foreach (string root in new[] { ZonesRoot, LockdownZonesRoot })
                {
                    foreach (int zone in ZoneIds)
                    {
                        string path = root + "\\" + zone;
                        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(path, true))
                        {
                            if (key == null)
                                continue;
                            foreach (KeyValuePair<string, int> policy in PolicyValues)
                            {
                                object previous = key.GetValue(policy.Key);
                                savedValues.Add(new SavedValue
                                {
                                    Path = path,
                                    Name = policy.Key,
                                    Value = previous
                                });
                                key.SetValue(policy.Key, policy.Value, RegistryValueKind.DWord);
                            }
                        }
                    }
                }

                // Reset any leftover IE zoom (e.g. from earlier wheel zoom)
                // so the fixed 640x480 ECHO layout never overflows the frame.
                using (RegistryKey zoomKey = Registry.CurrentUser.OpenSubKey(IeZoomKey, true))
                {
                    if (zoomKey != null)
                    {
                        object prevZoom = zoomKey.GetValue("ZoomFactor");
                        savedValues.Add(new SavedValue
                        {
                            Path = IeZoomKey,
                            Name = "ZoomFactor",
                            Value = prevZoom
                        });
                        zoomKey.SetValue("ZoomFactor", NormalZoomFactor, RegistryValueKind.DWord);

                        object prevReset = zoomKey.GetValue("ResetZoomOnStartup2");
                        savedValues.Add(new SavedValue
                        {
                            Path = IeZoomKey,
                            Name = "ResetZoomOnStartup2",
                            Value = prevReset
                        });
                        zoomKey.SetValue("ResetZoomOnStartup2", 1, RegistryValueKind.DWord);

                        foreach (string subName in zoomKey.GetSubKeyNames())
                        {
                            using (RegistryKey subKey = zoomKey.OpenSubKey(subName, true))
                            {
                                if (subKey == null)
                                    continue;
                                object prevSubZoom = subKey.GetValue("ZoomFactor");
                                if (prevSubZoom == null)
                                    continue;
                                savedValues.Add(new SavedValue
                                {
                                    Path = IeZoomKey + "\\" + subName,
                                    Name = "ZoomFactor",
                                    Value = prevSubZoom
                                });
                                subKey.SetValue("ZoomFactor", NormalZoomFactor, RegistryValueKind.DWord);
                            }
                        }
                    }
                }

                // Suppress the "Your current security settings put your
                // computer at risk" information bar shown when ActiveX is
                // enabled for the FANUC ECHO zones.
                SetSavedDword(IeSecurityKey, "DisableSecuritySettingsCheck", 1);
                SetSavedDword(IeSecurityKey, "DisableFixSecuritySettings", 1);
                SetSavedDword(IeSecurityKey, "DisableSecuritySettings", 1);
                SetSavedDword(IeInfoBarKey, "iexplore.exe", 0);

                IntPtr result;
                SendMessageTimeout(
                    HWND_BROADCAST, WM_SETTINGCHANGE, IntPtr.Zero,
                    @"Software\Microsoft\Windows\CurrentVersion\Internet Settings",
                    SMTO_ABORTIFHUNG, 1000, out result);

                DiagnosticLog.Info("Enabled all IE ActiveX controls for pendant session");
            }
            catch (Exception ex)
            {
                DiagnosticLog.Warn(ex, "Failed to enable IE ActiveX controls");
            }
        }

        private static void SetSavedDword(string path, string name, int value)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(path))
                {
                    if (key == null)
                        return;
                    object previous = key.GetValue(name);
                    savedValues.Add(new SavedValue
                    {
                        Path = path,
                        Name = name,
                        Value = previous
                    });
                    key.SetValue(name, value, RegistryValueKind.DWord);
                }
            }
            catch (Exception ex)
            {
                DiagnosticLog.Warn(ex, "Failed to set IE security value: " + path + "\\" + name);
            }
        }

        public static void Restore()
        {
            if (!applied)
                return;
            applied = false;
            try
            {
                foreach (SavedValue item in savedValues)
                {
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(item.Path, true))
                    {
                        if (key == null)
                            continue;
                        if (item.Value == null)
                            key.DeleteValue(item.Name, false);
                        else
                            key.SetValue(item.Name, item.Value);
                    }
                }
                savedValues.Clear();
                DiagnosticLog.Info("Restored IE ActiveX security zone settings");
            }
            catch (Exception ex)
            {
                DiagnosticLog.Warn(ex, "Failed to restore IE ActiveX settings");
            }
        }
    }
}
