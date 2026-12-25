using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;

namespace FRTeachPendant
{
    public class DeviceFolder
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string ParentId { get; set; }

        public DeviceFolder()
        {
            Id = string.Empty;
            Name = string.Empty;
            ParentId = string.Empty;
        }
    }

    public class DeviceEntry
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Ip { get; set; }
        public string UserName { get; set; }
        public string Password { get; set; }
        public string FolderId { get; set; }
        public string Model { get; set; }
        public int EchoPort { get; set; }
        public int FtpPort { get; set; }
        public string Notes { get; set; }

        [XmlIgnore]
        public DeviceReachability Reachability { get; set; }

        [XmlIgnore]
        public string LastChecked { get; set; }

        public DeviceEntry()
        {
            Id = string.Empty;
            Name = string.Empty;
            Ip = string.Empty;
            UserName = "anonymous";
            Password = "anonymous@";
            FolderId = DeviceStore.RootFolderId;
            Model = "Auto";
            EchoPort = 80;
            FtpPort = 21;
            Notes = string.Empty;
            Reachability = DeviceReachability.Offline;
            LastChecked = string.Empty;
        }
    }

    public enum DeviceReachability
    {
        Offline,
        Online
    }

    [XmlRoot("DeviceLibrary")]
    public class DeviceLibraryData
    {
        public List<DeviceFolder> Folders { get; set; }
        public List<DeviceEntry> Devices { get; set; }

        public DeviceLibraryData()
        {
            Folders = new List<DeviceFolder>();
            Devices = new List<DeviceEntry>();
        }
    }

    public static class DeviceStore
    {
        public const string RootFolderId = "__ALL__";
        public const string UnassignedFolderId = "__UNASSIGNED__";

        public static string DataFilePath
        {
            get { return ConfigStore.ConfigFilePath; }
        }

        public static DeviceLibraryData Load()
        {
            return ConfigStore.Load();
        }

        public static void Save(DeviceLibraryData data)
        {
            ConfigStore.Save(data);
        }

        public static string NewId()
        {
            return Guid.NewGuid().ToString("N");
        }

        internal static void EnsureDefaultFolders(DeviceLibraryData data)
        {
            if (!Exists(data, UnassignedFolderId))
            {
                data.Folders.Add(new DeviceFolder
                {
                    Id = UnassignedFolderId,
                    Name = "Unassigned",
                    ParentId = string.Empty
                });
            }
        }

        public static bool Exists(DeviceLibraryData data, string folderId)
        {
            if (data == null || data.Folders == null || string.IsNullOrEmpty(folderId))
                return false;

            foreach (DeviceFolder folder in data.Folders)
            {
                if (string.Equals(folder.Id, folderId, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public static string GetFolderName(DeviceLibraryData data, string folderId)
        {
            if (string.IsNullOrEmpty(folderId) ||
                string.Equals(folderId, RootFolderId, StringComparison.OrdinalIgnoreCase))
                return "All devices";

            if (data != null && data.Folders != null)
            {
                foreach (DeviceFolder folder in data.Folders)
                {
                    if (string.Equals(folder.Id, folderId, StringComparison.OrdinalIgnoreCase))
                        return folder.Name;
                }
            }

            return "Unassigned";
        }

        public static List<string> GetDescendantFolderIds(DeviceLibraryData data, string folderId)
        {
            List<string> result = new List<string>();
            if (string.IsNullOrEmpty(folderId) ||
                string.Equals(folderId, RootFolderId, StringComparison.OrdinalIgnoreCase))
            {
                if (data != null && data.Folders != null)
                {
                    foreach (DeviceFolder folder in data.Folders)
                        result.Add(folder.Id);
                }
                return result;
            }

            result.Add(folderId);
            if (data == null || data.Folders == null)
                return result;

            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (DeviceFolder folder in data.Folders)
                {
                    if (string.IsNullOrEmpty(folder.ParentId) || result.Contains(folder.Id))
                        continue;

                    if (result.Contains(folder.ParentId))
                    {
                        result.Add(folder.Id);
                        changed = true;
                    }
                }
            }
            return result;
        }

        public static bool WouldCreateCycle(DeviceLibraryData data, string folderId, string newParentId)
        {
            if (data == null || string.IsNullOrEmpty(folderId) || string.IsNullOrEmpty(newParentId))
                return false;
            if (string.Equals(folderId, newParentId, StringComparison.OrdinalIgnoreCase))
                return true;

            string current = newParentId;
            while (!string.IsNullOrEmpty(current))
            {
                if (string.Equals(current, folderId, StringComparison.OrdinalIgnoreCase))
                    return true;

                string parent = string.Empty;
                foreach (DeviceFolder folder in data.Folders)
                {
                    if (string.Equals(folder.Id, current, StringComparison.OrdinalIgnoreCase))
                    {
                        parent = folder.ParentId;
                        break;
                    }
                }
                current = parent;
            }
            return false;
        }
    }
}
