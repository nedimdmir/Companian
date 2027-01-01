using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;

namespace Companian
{
    /// <summary>Creates a per-user, on-demand elevated task and its desktop launcher.</summary>
    internal static class ElevatedShortcut
    {
        private const string TaskName = "OtomasyonAraci";

        private static string ShortcutPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    TaskName + ".lnk");
            }
        }

        public static string BuildTaskXml(string user, string exePath)
        {
            string safeUser = SecurityElement.Escape(user ?? "");
            string safeExe = SecurityElement.Escape(exePath ?? "");
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                "  <RegistrationInfo>\r\n" +
                "    <Description>" + SecurityElement.Escape(AppInfo.Name + " — on-demand elevated launcher") + "</Description>\r\n" +
                "  </RegistrationInfo>\r\n" +
                "  <Triggers />\r\n" +
                "  <Principals>\r\n" +
                "    <Principal id=\"Author\">\r\n" +
                "      <UserId>" + safeUser + "</UserId>\r\n" +
                "      <LogonType>InteractiveToken</LogonType>\r\n" +
                "      <RunLevel>HighestAvailable</RunLevel>\r\n" +
                "    </Principal>\r\n" +
                "  </Principals>\r\n" +
                "  <Settings>\r\n" +
                "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
                "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
                "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
                "    <AllowHardTerminate>true</AllowHardTerminate>\r\n" +
                "    <StartWhenAvailable>false</StartWhenAvailable>\r\n" +
                "    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\r\n" +
                "    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n" +
                "    <Enabled>true</Enabled>\r\n" +
                "    <Hidden>false</Hidden>\r\n" +
                "    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\r\n" +
                "  </Settings>\r\n" +
                "  <Actions Context=\"Author\">\r\n" +
                "    <Exec>\r\n" +
                "      <Command>" + safeExe + "</Command>\r\n" +
                "      <Arguments>--elevated-task-run</Arguments>\r\n" +
                "    </Exec>\r\n" +
                "  </Actions>\r\n" +
                "</Task>\r\n";
        }

        /// <summary>Returns true if the executable lives inside a user-writable directory where LPE replacement is possible.</summary>
        public static bool IsUserWritableLocation(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return true;
            string full;
            try { full = Path.GetFullPath(exePath).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar; }
            catch (Exception) { return true; }

            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (!string.IsNullOrEmpty(pf) && full.StartsWith(pf.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return false;
            if (!string.IsNullOrEmpty(pf86) && full.StartsWith(pf86.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return false;
            return true;
        }

        public static void Request()
        {
            try
            {
                if (IsUserWritableLocation(Application.ExecutablePath))
                {
                    DialogResult confirm = MessageBox.Show(
                        Lang.F("uac_lpe_warn", Path.GetDirectoryName(Application.ExecutablePath)),
                        AppInfo.Name,
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button2);
                    if (confirm != DialogResult.Yes) return;
                }
                if (IsAdministrator())
                {
                    Setup();
                    return;
                }
                ProcessStartInfo start = new ProcessStartInfo
                {
                    FileName = Application.ExecutablePath,
                    Arguments = "--setup-elevated-shortcut",
                    Verb = "runas",
                    UseShellExecute = true
                };
                Process.Start(start);
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (ex.NativeErrorCode != 1223) MessageBox.Show(Lang.F("uac_setup_fail", ex.Message), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show(Lang.F("uac_setup_fail", ex.Message), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public static void Setup()
        {
            try
            {
                if (!IsAdministrator()) throw new InvalidOperationException(Lang.T("uac_setup_not_admin"));

                string exe = Application.ExecutablePath;
                string user = Environment.UserDomainName + "\\" + Environment.UserName;
                string tempXml = Path.Combine(Path.GetTempPath(), "CompanianTask-" + Guid.NewGuid().ToString("N") + ".xml");
                try
                {
                    File.WriteAllText(tempXml, BuildTaskXml(user, exe), Encoding.Unicode);
                    // Using Task Scheduler XML avoids locale-dependent /sd date formatting failures.
                    RunSchtasks("/create /f /tn " + Quote(TaskName) + " /xml " + Quote(tempXml));
                }
                finally
                {
                    try { if (File.Exists(tempXml)) File.Delete(tempXml); } catch { }
                }

                string shortcut = ShortcutPath;
                string script = "Set s = CreateObject(\"WScript.Shell\")\r\n" +
                    "Set l = s.CreateShortcut(" + VbsString(shortcut) + ")\r\n" +
                    "l.TargetPath = " + VbsString(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "schtasks.exe")) + "\r\n" +
                    "l.Arguments = \"/run /tn " + TaskName + "\"\r\n" +
                    "l.WorkingDirectory = " + VbsString(Path.GetDirectoryName(exe)) + "\r\n" +
                    "l.Description = " + VbsString(AppInfo.Name + " — elevated task") + "\r\n" +
                    "l.Save\r\n";
                string temp = Path.Combine(Path.GetTempPath(), "CompanianShortcut-" + Guid.NewGuid().ToString("N") + ".vbs");
                try
                {
                    File.WriteAllText(temp, script, Encoding.Unicode);
                    ProcessStartInfo wscript = new ProcessStartInfo("wscript.exe", "//B //Nologo " + Quote(temp))
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                    using (Process p = Process.Start(wscript))
                    {
                        if (!p.WaitForExit(10000) || p.ExitCode != 0)
                            throw new InvalidOperationException("Windows could not create the desktop shortcut.");
                    }
                    if (!File.Exists(shortcut)) throw new InvalidOperationException("Windows did not create the desktop shortcut.");
                }
                finally { try { if (File.Exists(temp)) File.Delete(temp); } catch { } }

                MessageBox.Show(Lang.T("uac_setup_ok"), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(Lang.F("uac_setup_fail", ex.Message), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>Best-effort removal of the optional elevated shortcut and scheduled task during uninstall.</summary>
        public static void CleanupOnUninstall()
        {
            try
            {
                string lnk = ShortcutPath;
                if (File.Exists(lnk)) File.Delete(lnk);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            try
            {
                ProcessStartInfo info = new ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "schtasks.exe"),
                    Arguments = "/delete /f /tn " + Quote(TaskName),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (Process p = Process.Start(info))
                {
                    if (p != null) p.WaitForExit(5000);
                }
            }
            catch (System.ComponentModel.Win32Exception) { }
            catch (InvalidOperationException) { }
        }

        private static bool IsAdministrator()
        {
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }

        private static void RunSchtasks(string args)
        {
            ProcessStartInfo info = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "schtasks.exe"),
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (Process p = Process.Start(info))
            {
                string output = p.StandardOutput.ReadToEnd();
                string error = p.StandardError.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0) throw new InvalidOperationException((error + " " + output).Trim());
            }
        }

        private static string Quote(string value)
        {
            value = value ?? "";
            StringBuilder result = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in value)
            {
                if (c == '\\') { slashes++; continue; }
                if (c == '"') result.Append('\\', slashes * 2 + 1);
                else result.Append('\\', slashes);
                result.Append(c);
                slashes = 0;
            }
            result.Append('\\', slashes * 2).Append('"');
            return result.ToString();
        }

        private static string VbsString(string value)
        {
            return "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";
        }
    }
}
