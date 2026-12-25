using System;
using System.IO;
using System.Xml.Serialization;

namespace FRTeachPendant
{
    /// <summary>
    /// Single configuration file holding the UI language preference and the
    /// complete device library (folders + devices). Inherits DeviceLibraryData
    /// so existing folder/device logic operates on the same object graph.
    /// </summary>
    [XmlRoot("Config")]
    public class AppConfig : DeviceLibraryData
    {
        public string Language { get; set; }

        public string BrowserEngine { get; set; }

        public AppConfig()
        {
            Language = ConfigStore.LanguageEnglish;
            BrowserEngine = string.Empty;
        }
    }

    public static class ConfigStore
    {
        public const string LanguageEnglish = "en";
        public const string LanguageChinese = "zh";

        public const string BrowserEngineEdge = "Edge";
        public const string BrowserEngineIe = "IE";

        private static readonly string DataDirectory = AppDomain.CurrentDomain.BaseDirectory;

        private static readonly string LegacyLocalDataFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FRTeachPendant",
            "devices.xml");

        private static readonly string LegacyBinDevicesFilePath =
            Path.Combine(DataDirectory, "devices.xml");

        public static string ConfigFilePath
        {
            get { return Path.Combine(DataDirectory, "config.xml"); }
        }

        public static AppConfig Current { get; private set; }

        public static AppConfig Load()
        {
            AppConfig config = null;
            bool migrated = false;

            try
            {
                if (File.Exists(ConfigFilePath))
                {
                    XmlSerializer serializer = new XmlSerializer(typeof(AppConfig));
                    using (FileStream stream = new FileStream(ConfigFilePath, FileMode.Open, FileAccess.Read))
                    {
                        config = serializer.Deserialize(stream) as AppConfig;
                    }
                }
                else
                {
                    // First run of the merged-config format: import the legacy
                    // device library from the application folder or the older
                    // per-user local application data folder.
                    DeviceLibraryData legacy = null;
                    string source = null;
                    if (File.Exists(LegacyBinDevicesFilePath))
                    {
                        source = LegacyBinDevicesFilePath;
                        legacy = ReadDeviceLibrary(LegacyBinDevicesFilePath);
                    }
                    else if (File.Exists(LegacyLocalDataFilePath))
                    {
                        source = LegacyLocalDataFilePath;
                        legacy = ReadDeviceLibrary(LegacyLocalDataFilePath);
                    }

                    config = new AppConfig();
                    if (legacy != null)
                    {
                        config.Folders = legacy.Folders ?? new System.Collections.Generic.List<DeviceFolder>();
                        config.Devices = legacy.Devices ?? new System.Collections.Generic.List<DeviceEntry>();
                        DiagnosticLog.Info("Migrated device library into config.xml from " + source);
                    }
                    migrated = true;
                }
            }
            catch (Exception ex)
            {
                DiagnosticLog.Warn(ex, "Failed to load config.xml; using empty configuration");
                config = null;
            }

            if (config == null)
                config = new AppConfig();

            config.Language = NormalizeLanguagePreference(config.Language);
            config.BrowserEngine = NormalizeBrowserEngine(config.BrowserEngine);
            if (config.Folders == null)
                config.Folders = new System.Collections.Generic.List<DeviceFolder>();
            if (config.Devices == null)
                config.Devices = new System.Collections.Generic.List<DeviceEntry>();

            DeviceStore.EnsureDefaultFolders(config);
            foreach (DeviceEntry device in config.Devices)
            {
                device.Model = "Auto";
                if (device.EchoPort <= 0 || device.EchoPort > 65535)
                    device.EchoPort = 80;
                if (device.FtpPort <= 0 || device.FtpPort > 65535)
                    device.FtpPort = 21;
            }

            Current = config;
            if (migrated)
                Save();

            return config;
        }

        public static void Save()
        {
            Save(Current);
        }

        public static void Save(DeviceLibraryData data)
        {
            if (data == null)
                return;

            try
            {
                AppConfig config = data as AppConfig;
                if (config == null)
                {
                    config = new AppConfig
                    {
                        Language = Current != null ? Current.Language : LanguageEnglish,
                        Folders = data.Folders,
                        Devices = data.Devices
                    };
                }
                Current = config;

                Directory.CreateDirectory(DataDirectory);
                XmlSerializer serializer = new XmlSerializer(typeof(AppConfig));
                using (FileStream stream = new FileStream(ConfigFilePath, FileMode.Create, FileAccess.Write))
                {
                    serializer.Serialize(stream, config);
                }
            }
            catch (Exception ex)
            {
                // Persistence failures must not block the device manager UI.
                DiagnosticLog.Warn(ex, "Failed to save config.xml");
            }
        }

        /// <summary>
        /// Returns the effective two-letter language code ("zh" or "en").
        /// When the saved preference is "auto", follows the Windows UI culture.
        /// </summary>
        public static string GetLanguageCode()
        {
            string pref = Current != null ? Current.Language : LanguageEnglish;
            return string.Equals(pref, LanguageChinese, StringComparison.OrdinalIgnoreCase)
                ? LanguageChinese : LanguageEnglish;
        }

        public static string GetLanguagePreference()
        {
            return Current != null ? Current.Language : LanguageEnglish;
        }

        public static void SetLanguagePreference(string preference)
        {
            string normalized = NormalizeLanguagePreference(preference);
            if (Current == null)
                Load();
            if (Current == null)
                return;
            Current.Language = normalized;
            Save();
        }

        private static string NormalizeLanguagePreference(string value)
        {
            if (string.IsNullOrEmpty(value))
                return LanguageEnglish;
            string v = value.Trim().ToLowerInvariant();
            return (v == LanguageChinese || v == "cn" || v.StartsWith("zh", StringComparison.Ordinal))
                ? LanguageChinese : LanguageEnglish;
        }

        private static string NormalizeBrowserEngine(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;
            string v = value.Trim();
            return string.Equals(v, BrowserEngineIe, StringComparison.OrdinalIgnoreCase)
                ? BrowserEngineIe
                : string.Equals(v, BrowserEngineEdge, StringComparison.OrdinalIgnoreCase)
                    ? BrowserEngineEdge
                    : string.Empty;
        }

        private static DeviceLibraryData ReadDeviceLibrary(string path)
        {
            try
            {
                XmlSerializer serializer = new XmlSerializer(typeof(DeviceLibraryData));
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read))
                {
                    return serializer.Deserialize(stream) as DeviceLibraryData;
                }
            }
            catch (Exception ex)
            {
                DiagnosticLog.Warn(ex, "Failed to read legacy device library: " + path);
                return null;
            }
        }
    }
}
