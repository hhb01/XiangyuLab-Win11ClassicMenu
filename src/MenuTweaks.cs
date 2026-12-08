// 祥宇實驗室 Win11 經典右鍵選單還原工具 —— 核心邏輯
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Microsoft.Win32;

namespace XiangyuLab.ClassicMenu
{
    internal sealed class WinInfo
    {
        public string Name;
        public string DisplayVersion;
        public int Build;
        public int Ubr;

        public bool IsWin11 { get { return Build >= 22000; } }
        /// <summary>24H2（26100）之後，2026 年 11 月起的更新會推送不再讀舊機碼的新版選單。</summary>
        public bool NeedsFeatureFlags { get { return Build >= 26100; } }

        public override string ToString()
        {
            return string.Format("{0} {1}（組建 {2}.{3}）", Name, DisplayVersion, Build, Ubr);
        }

        public static WinInfo Read()
        {
            WinInfo w = new WinInfo();
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            {
                string product = Convert.ToString(k.GetValue("ProductName", "Windows"));
                w.DisplayVersion = Convert.ToString(k.GetValue("DisplayVersion", ""));
                int.TryParse(Convert.ToString(k.GetValue("CurrentBuild", "0")), out w.Build);
                object ubr = k.GetValue("UBR");
                w.Ubr = ubr is int ? (int)ubr : 0;
                // Win11 的登錄仍寫「Windows 10」，依組建號碼修正
                w.Name = w.Build >= 22000 ? product.Replace("Windows 10", "Windows 11") : product;
            }
            return w;
        }
    }

    internal sealed class FeatureStatus
    {
        public uint Id;
        public bool OverrideWritten;   // 登錄裡有本工具的停用設定
        public bool LoadedDisabled;    // 這次開機實際載入的是「使用者停用」
        public string RuntimeText;
        public bool RebootPending { get { return OverrideWritten != LoadedDisabled; } }
    }

    internal sealed class MenuStatus
    {
        public WinInfo Win;
        public bool OldKey;
        public bool NewKey;
        public bool FlagsSupported;
        public List<FeatureStatus> Features = new List<FeatureStatus>();
        public bool AutoRepair;

        public bool FlagsApplied
        {
            get
            {
                if (!Win.NeedsFeatureFlags) return true;
                if (!FlagsSupported) return true;
                foreach (FeatureStatus f in Features) if (!f.OverrideWritten) return false;
                return true;
            }
        }

        public bool IsClassic { get { return OldKey && NewKey && FlagsApplied; } }
        public bool AnyApplied
        {
            get
            {
                if (OldKey || NewKey) return true;
                foreach (FeatureStatus f in Features) if (f.OverrideWritten) return true;
                return false;
            }
        }

        public bool RebootPending
        {
            get { foreach (FeatureStatus f in Features) if (f.RebootPending) return true; return false; }
        }
    }

    internal static class MenuTweaks
    {
        public const string AppName = "祥宇實驗室 Win11 經典右鍵選單還原工具";
        public const string ExeName = "XiangyuLab-Win11ClassicMenu.exe";

        /// <summary>傳統方法：讓檔案總管找不到新版選單元件，退回舊版。</summary>
        public const string OldClsid = "{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}";
        /// <summary>2026 年 11 月起（KB5127936 / KB5132061）新版選單改用的元件。</summary>
        public const string NewClsid = "{51668040-5e31-4023-bbe3-149163bd80f1}";
        /// <summary>新版右鍵選單的功能旗標。</summary>
        public static readonly uint[] FeatureIds = { 60813048u, 61934903u, 49453572u };

        public const string TaskName = @"XiangyuLab\Win11ClassicMenuRepair";

        public static string InstallDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"XiangyuLab\Win11ClassicMenu"); }
        }

        // ---------- 登錄 CLSID ----------
        // 直接寫入使用者的 Classes 登錄區（HKEY_USERS\<SID>_Classes），也就是檔案總管實際讀取的位置。
        // 不能用 HKCU\Software\Classes：從工作排程啟動的程式看到的是另一份資料，寫了檔案總管也看不到。
        private static RegistryKey OpenUserClasses(bool writable)
        {
            try
            {
                string sid = System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
                RegistryKey k = Registry.Users.OpenSubKey(sid + "_Classes", writable);
                if (k != null) return k;
            }
            catch { }
            return Registry.CurrentUser.OpenSubKey(@"Software\Classes", writable)
                ?? Registry.CurrentUser.CreateSubKey(@"Software\Classes");
        }

        private static string ClsidPath(string clsid) { return @"CLSID\" + clsid; }

        public static bool IsClsidBlocked(string clsid)
        {
            using (RegistryKey root = OpenUserClasses(false))
            using (RegistryKey k = root.OpenSubKey(ClsidPath(clsid) + @"\InprocServer32"))
            {
                if (k == null) return false;
                object v = k.GetValue(null);
                return v is string && ((string)v).Length == 0;
            }
        }

        private static void BlockClsid(string clsid)
        {
            using (RegistryKey root = OpenUserClasses(true))
            using (RegistryKey k = root.CreateSubKey(ClsidPath(clsid) + @"\InprocServer32"))
                k.SetValue(null, "", RegistryValueKind.String);
        }

        private static void UnblockClsid(string clsid)
        {
            using (RegistryKey root = OpenUserClasses(true))
                root.DeleteSubKeyTree(ClsidPath(clsid), false);
        }

        // ---------- 狀態 ----------
        public static MenuStatus GetStatus()
        {
            MenuStatus s = new MenuStatus();
            s.Win = WinInfo.Read();
            s.OldKey = IsClsidBlocked(OldClsid);
            s.NewKey = IsClsidBlocked(NewClsid);
            s.FlagsSupported = FeatureFlags.IsSupported;
            s.AutoRepair = IsAutoRepairInstalled();
            foreach (uint id in FeatureIds)
            {
                FeatureStatus f = new FeatureStatus();
                f.Id = id;
                f.OverrideWritten = s.FlagsSupported && FeatureFlags.HasBootDisableOverride(id);
                RtlFeatureConfiguration? boot = FeatureFlags.Query(id, false);
                f.LoadedDisabled = boot.HasValue && boot.Value.Priority == FeatureFlags.PriorityUser
                                   && boot.Value.EnabledState == FeatureState.Disabled;
                RtlFeatureConfiguration? rt = FeatureFlags.Query(id, true);
                f.RuntimeText = Describe(rt);
                s.Features.Add(f);
            }
            return s;
        }

        private static string Describe(RtlFeatureConfiguration? c)
        {
            if (!c.HasValue) return "未設定（Windows 預設）";
            string st = c.Value.EnabledState == FeatureState.Disabled ? "停用"
                      : c.Value.EnabledState == FeatureState.Enabled ? "啟用" : "預設";
            string who = c.Value.Priority == FeatureFlags.PriorityUser ? "使用者設定" : "Windows 推送（優先權 " + c.Value.Priority + "）";
            return st + "・" + who;
        }

        // ---------- 套用 / 還原 ----------
        /// <summary>只寫入目前使用者的兩個機碼（不需要管理員）。</summary>
        public static void ApplyUserKeys(Action<string> log)
        {
            BlockClsid(OldClsid);
            log("已寫入傳統舊版選單機碼 " + OldClsid);
            BlockClsid(NewClsid);
            log("已寫入 26H2 新版選單機碼 " + NewClsid);
        }

        /// <summary>改回舊版選單。回傳是否需要重新開機。</summary>
        public static bool Apply(Action<string> log)
        {
            WinInfo win = WinInfo.Read();
            ApplyUserKeys(log);

            bool reboot = false;
            if (win.NeedsFeatureFlags && FeatureFlags.IsSupported)
            {
                string err = FeatureFlags.Disable(FeatureIds);
                log("已停用新版選單功能旗標 " + string.Join("、", Array.ConvertAll(FeatureIds, x => x.ToString())));
                if (err != null) log("提醒：" + err);
                reboot = GetStatus().RebootPending;
            }
            else if (win.NeedsFeatureFlags)
            {
                log("這台電腦沒有功能旗標 API，只套用登錄機碼。");
            }
            else
            {
                log("此版本（組建 " + win.Build + "）只需要登錄機碼，不需修改功能旗標。");
            }
            return reboot;
        }

        /// <summary>還原成 Windows 11 新版選單。回傳是否需要重新開機。</summary>
        public static bool Restore(Action<string> log)
        {
            UnblockClsid(OldClsid);
            UnblockClsid(NewClsid);
            log("已移除兩個右鍵選單機碼");
            bool reboot = false;
            if (FeatureFlags.IsSupported)
            {
                bool had = false;
                foreach (uint id in FeatureIds) had |= FeatureFlags.HasBootDisableOverride(id);
                if (had)
                {
                    string err = FeatureFlags.Reset(FeatureIds);
                    log("已移除功能旗標覆寫，交回 Windows 預設");
                    if (err != null) log("提醒：" + err);
                }
                reboot = GetStatus().RebootPending;
            }
            if (IsAutoRepairInstalled())
            {
                string e = RemoveAutoRepair();
                log(e == null ? "已一併關閉「登入時自動修復」" : "關閉自動修復失敗：" + e);
            }
            return reboot;
        }

        // ---------- 檔案總管 ----------
        public static void RestartExplorer(Action<string> log)
        {
            int session = Process.GetCurrentProcess().SessionId;
            foreach (Process p in Process.GetProcessesByName("explorer"))
            {
                try { if (p.SessionId == session) { p.Kill(); p.WaitForExit(5000); } }
                catch { }
            }
            // Windows 會自動以一般權限重新啟動殼層；等不到才自己啟動
            for (int i = 0; i < 30; i++)
            {
                Thread.Sleep(200);
                if (ShellRunning(session)) { log("檔案總管已重新啟動"); return; }
            }
            Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"));
            log("檔案總管已重新啟動");
        }

        private static bool ShellRunning(int session)
        {
            foreach (Process p in Process.GetProcessesByName("explorer"))
                if (p.SessionId == session) return true;
            return false;
        }

        // ---------- 登入時自動修復（Windows 更新後自動重新套用） ----------
        // 分成兩部分：
        //  1. 系統部分（HKLM 功能旗標，需要管理員）：登入時執行的最高權限工作排程，參數 /repair-system
        //  2. 使用者部分（HKCU 機碼、重新啟動檔案總管）：HKCU\...\Run 啟動，參數 /repair
        //     不能放在工作排程裡：從工作排程啟動的程式看到的 HKCU\Software\Classes 是另一份資料，寫了檔案總管也讀不到。
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "XiangyuLab Win11ClassicMenu";

        public static bool IsAutoRepairInstalled()
        {
            int code; string output;
            RunHidden("schtasks.exe", "/Query /TN \"" + TaskName + "\"", out code, out output);
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath))
                return code == 0 && k != null && k.GetValue(RunValueName) != null;
        }

        public static string InstallAutoRepair(string currentExe)
        {
            try
            {
                Directory.CreateDirectory(InstallDir);
                string target = Path.Combine(InstallDir, ExeName);
                if (!string.Equals(Path.GetFullPath(currentExe), target, StringComparison.OrdinalIgnoreCase))
                    File.Copy(currentExe, target, true);
                string user = Environment.UserDomainName + "\\" + Environment.UserName;
                string args = string.Format("/Create /F /TN \"{0}\" /TR \"\\\"{1}\\\" /repair-system\" /SC ONLOGON /RU \"{2}\" /IT /RL HIGHEST",
                    TaskName, target, user);
                int code; string output;
                RunHidden("schtasks.exe", args, out code, out output);
                if (code != 0) return output.Trim();
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                    k.SetValue(RunValueName, "\"" + target + "\" /repair", RegistryValueKind.String);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        public static string RemoveAutoRepair()
        {
            int code; string output;
            RunHidden("schtasks.exe", "/Delete /F /TN \"" + TaskName + "\"", out code, out output);
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                if (k != null) k.DeleteValue(RunValueName, false);
            if (code != 0)
            {
                int qc; string qo;
                RunHidden("schtasks.exe", "/Query /TN \"" + TaskName + "\"", out qc, out qo);
                if (qc == 0) return output.Trim();   // 排程還在才算失敗
            }
            try
            {
                string target = Path.Combine(InstallDir, ExeName);
                if (File.Exists(target) && !string.Equals(Path.GetFullPath(Program.ExePath), target, StringComparison.OrdinalIgnoreCase))
                    File.Delete(target);
            }
            catch { }
            return null;
        }

        private static void RunHidden(string file, string args, out int exitCode, out string output)
        {
            ProcessStartInfo psi = new ProcessStartInfo(file, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (Process p = Process.Start(psi))
            {
                string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                p.WaitForExit();
                exitCode = p.ExitCode;
                output = o;
            }
        }

        public static void WriteRepairLog(string line)
        {
            try
            {
                // 一般權限寫不進管理員建立的 ProgramData 檔案，改記到使用者自己的資料夾
                string dir = Program.IsAdmin ? InstallDir
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"XiangyuLab\Win11ClassicMenu");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "repair.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + line + Environment.NewLine);
            }
            catch { }
        }
    }
}
