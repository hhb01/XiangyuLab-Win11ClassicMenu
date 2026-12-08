// 祥宇實驗室 Win11 經典右鍵選單還原工具
// 指令列：/apply 套用、/restore 還原
//         /repair         登入時由 HKCU Run 啟動（一般權限）：補回機碼、等系統部分完成、必要時提醒重新開機
//         /repair-system  登入時由工作排程以最高權限執行：補回 HKLM 功能旗標
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("祥宇實驗室 Win11 經典右鍵選單還原工具")]
[assembly: AssemblyDescription("一鍵把 Windows 11 右鍵選單改回舊版，支援 21H2～26H2")]
[assembly: AssemblyCompany("祥宇實驗室")]
[assembly: AssemblyProduct("祥宇實驗室 Win11 經典右鍵選單還原工具")]
[assembly: AssemblyCopyright("© 2026 祥宇實驗室")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace XiangyuLab.ClassicMenu
{
    internal static class Program
    {
        public const string Version = "1.0.0";
        public static string ExePath { get { return Application.ExecutablePath; } }

        public static bool IsAdmin
        {
            get { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string cmd = args.Length > 0 ? args[0].ToLowerInvariant().TrimStart('/', '-') : "";
            try
            {
                switch (cmd)
                {
                    case "repair":
                        return RepairUser();
                    case "repair-system":
                        return RepairSystem();
                }

                // 其餘功能都需要系統管理員：自己要求提升權限
                if (!IsAdmin) return Relaunch(args);

                switch (cmd)
                {
                    case "apply":
                        MenuTweaks.Apply(s => { });
                        MenuTweaks.RestartExplorer(s => { });
                        return 0;
                    case "restore":
                        MenuTweaks.Restore(s => { });
                        MenuTweaks.RestartExplorer(s => { });
                        return 0;
                }
            }
            catch (Exception ex)
            {
                MenuTweaks.WriteRepairLog("錯誤：" + ex.Message);
                return 1;
            }

            Application.Run(new MainForm());
            return 0;
        }

        private static int Relaunch(string[] args)
        {
            ProcessStartInfo psi = new ProcessStartInfo(ExePath, string.Join(" ", args));
            psi.UseShellExecute = true;
            psi.Verb = "runas";
            try { Process.Start(psi); return 0; }
            catch (Win32Exception)
            {
                MessageBox.Show("需要系統管理員權限才能修改右鍵選單，請在 UAC 視窗選「是」。",
                    MenuTweaks.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 1;
            }
        }

        /// <summary>工作排程（最高權限）：Windows 更新若移除了功能旗標覆寫，就補回來。</summary>
        private static int RepairSystem()
        {
            MenuStatus s = MenuTweaks.GetStatus();
            if (!s.Win.NeedsFeatureFlags || !s.FlagsSupported || s.FlagsApplied)
            {
                MenuTweaks.WriteRepairLog("系統檢查：功能旗標設定都還在");
                return 0;
            }
            string err = FeatureFlags.Disable(MenuTweaks.FeatureIds);
            MenuTweaks.WriteRepairLog("系統檢查：功能旗標被移除，已重新停用" + (err == null ? "" : "（" + err + "）"));
            return 0;
        }

        /// <summary>HKCU Run（一般權限，跟檔案總管同一個環境）：補回機碼，必要時提醒重新開機。</summary>
        private static int RepairUser()
        {
            MenuStatus s = MenuTweaks.GetStatus();
            bool changed = false;
            if (!s.OldKey || !s.NewKey)
            {
                MenuTweaks.ApplyUserKeys(MenuTweaks.WriteRepairLog);
                changed = true;
            }

            // 等系統部分（工作排程）把功能旗標補好，最多 60 秒
            if (s.Win.NeedsFeatureFlags && s.FlagsSupported && !s.FlagsApplied)
            {
                changed = true;
                for (int i = 0; i < 60 && !s.FlagsApplied; i++)
                {
                    Thread.Sleep(1000);
                    s = MenuTweaks.GetStatus();
                }
            }
            else
            {
                s = MenuTweaks.GetStatus();
            }

            if (!changed)
            {
                MenuTweaks.WriteRepairLog("使用者檢查：設定都還在");
                return 0;
            }

            MenuTweaks.RestartExplorer(MenuTweaks.WriteRepairLog);
            MenuTweaks.WriteRepairLog(string.Format("偵測到設定被 Windows 更新移除，已自動重新套用（驗證：舊機碼={0} 新機碼={1} 旗標={2}）",
                s.OldKey, s.NewKey, s.FlagsApplied));
            if (s.RebootPending)
            {
                MessageBox.Show(
                    "Windows 更新把右鍵選單改回新版了，已經自動幫你重新套用。\n\n請重新開機，讓設定永久保存。",
                    MenuTweaks.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            return 0;
        }
    }
}
