using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows.Forms;

namespace FRTeachPendant
{
    internal static class Program
    {
        /// <summary>
        /// Main entry point of the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            AddSupportRuntimeDirectories();

            CheckUifRegistration();

            Application.EnableVisualStyles();
            Application.Run(new mainForm());
        }

        private static void CheckUifRegistration()
        {
            string[] typeLibGuids = new string[]
            {
                "{34F4C4DB-A64B-4D87-99DA-042F7FB7DEBA}",
                "{71060659-0E45-11D3-81B6-0000E206D650}",
                "{F8A2CDB9-DC5A-49D2-90D1-559CAB110FFA}"
            };

            List<string> missing = new List<string>();
            foreach (string guid in typeLibGuids)
            {
                if (!CheckRegistryKeyExists(@"TypeLib\" + guid))
                    missing.Add(guid);
            }

            if (missing.Count == 0)
                return;

            MessageBox.Show(
                "FANUC UIF 控件注册不完整。" + Environment.NewLine +
                "请重新运行 FRiPendantInstallV2026.12.09.exe，在选择界面中点击 Repair/修复。" + Environment.NewLine +
                "程序仍会启动，但示教器画面可能无法显示。",
                "FRiPendant",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }

        private static void AddSupportRuntimeDirectories()
        {
            string exeDirectory = Path.GetDirectoryName(Application.ExecutablePath);
            if (string.IsNullOrEmpty(exeDirectory))
                return;

            List<string> candidates = new List<string>();
            string parentDirectory = Directory.GetParent(exeDirectory) == null
                ? null
                : Directory.GetParent(exeDirectory).FullName;

            string[] runtimeDirs = new string[]
            {
                Path.Combine("Support", "VB6"),
                Path.Combine("Support", "MFC42"),
                Path.Combine("Support", "FANUCUserAppSettings")
            };

            if (!string.IsNullOrEmpty(parentDirectory))
            {
                foreach (string relative in runtimeDirs)
                    candidates.Add(Path.Combine(parentDirectory, relative));
            }

            foreach (string relative in runtimeDirs)
                candidates.Add(Path.Combine(exeDirectory, relative));

            List<string> existingDirs = new List<string>();
            foreach (string candidate in candidates)
            {
                if (Directory.Exists(candidate) && !existingDirs.Contains(candidate))
                    existingDirs.Add(candidate);
            }

            if (existingDirs.Count == 0)
                return;

            List<string> pathEntries = new List<string>(existingDirs);
            pathEntries.Add(Environment.GetEnvironmentVariable("PATH") ?? string.Empty);
            Environment.SetEnvironmentVariable("PATH", string.Join(";", pathEntries.ToArray()));

            foreach (string dir in existingDirs)
            {
                try
                {
                    AddDllDirectory(dir);
                }
                catch
                {
                    // AddDllDirectory is not available on older Windows versions.
                    // The PATH update above still makes the runtime folders visible.
                }
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool AddDllDirectory(string lpPathName);

        static bool CheckRegistryKeyExists(string path)
        {
            try
            {
                using (RegistryKey key = Registry.ClassesRoot.OpenSubKey(path, false))
                {
                    return key != null;
                }
            }
            catch (SecurityException)
            {
                // The current user may not have sufficient permission to access the registry key
                Console.WriteLine("Insufficient permission to check the registry key.");
                return false;
            }
        }
    }
}