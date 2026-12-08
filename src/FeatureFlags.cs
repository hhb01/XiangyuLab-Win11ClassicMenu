// 祥宇實驗室 Win11 經典右鍵選單還原工具
// Windows 功能旗標（Feature Management）存取：自行實作，資料結構參考 Windows ntdll 公開行為。
using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace XiangyuLab.ClassicMenu
{
    internal enum FeatureState : uint { Default = 0, Disabled = 1, Enabled = 2 }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RtlFeatureConfiguration
    {
        public uint FeatureId;
        public uint CompactState;   // bits 0-3 priority, 4-5 enabled state, 8-13 variant ...
        public uint VariantPayload;

        public uint Priority { get { return CompactState & 0xF; } }
        public FeatureState EnabledState { get { return (FeatureState)((CompactState >> 4) & 0x3); } }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RtlFeatureConfigurationUpdate
    {
        public uint FeatureId;
        public uint Priority;
        public uint EnabledState;
        public uint EnabledStateOptions;
        public uint Variant;            // UCHAR + 3 reserved bytes
        public uint VariantPayloadKind;
        public uint VariantPayload;
        public uint Operation;          // 1 = FeatureState, 2 = VariantState, 4 = ResetState
    }

    internal static class FeatureFlags
    {
        private const uint StoreBoot = 0;
        private const uint StoreRuntime = 1;
        public const uint PriorityUser = 8;
        private const uint OpFeatureState = 1;
        private const uint OpVariantState = 2;
        private const uint OpResetState = 4;
        private const int BsdFeatureConfigState = 17;
        private const int BsdBootPending = 1;

        private const string OverridesRoot = @"SYSTEM\CurrentControlSet\Control\FeatureManagement\Overrides";

        [DllImport("ntdll.dll")]
        private static extern int RtlQueryFeatureConfiguration(uint featureId, uint type, ref ulong changeStamp, out RtlFeatureConfiguration config);

        [DllImport("ntdll.dll")]
        private static extern int RtlSetFeatureConfigurations(ref ulong previousChangeStamp, uint type,
            [In] RtlFeatureConfigurationUpdate[] updates, int count);

        [DllImport("ntdll.dll")]
        private static extern int RtlSetSystemBootStatus(int itemType, ref int data, int dataLength, IntPtr returnLength);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string name);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
        private static extern IntPtr GetProcAddress(IntPtr module, string name);

        /// <summary>這台 Windows 是否有功能旗標 API（Win10 2004 之後才有）。</summary>
        public static bool IsSupported
        {
            get
            {
                IntPtr ntdll = GetModuleHandle("ntdll.dll");
                return ntdll != IntPtr.Zero
                    && GetProcAddress(ntdll, "RtlQueryFeatureConfiguration") != IntPtr.Zero
                    && GetProcAddress(ntdll, "RtlSetFeatureConfigurations") != IntPtr.Zero;
            }
        }

        // ---- 登錄機碼名稱混淆（Windows 用來存放開機覆寫設定的名稱格式） ----
        private static uint SwapBytes(uint x)
        {
            x = (x >> 16) | (x << 16);
            return ((x & 0xFF00FF00) >> 8) | ((x & 0x00FF00FF) << 8);
        }

        private static uint RotateLeft1(uint v) { return (v << 1) | (v >> 31); }
        private static uint RotateRight1(uint v) { return (v >> 1) | (v << 31); }

        public static uint ObfuscateId(uint id)
        {
            return RotateLeft1(SwapBytes(id ^ 0x74161A4E) ^ 0x8FB23D4F) ^ 0x833EA8FF;
        }

        public static uint DeobfuscateId(uint id)
        {
            return SwapBytes(RotateRight1(id ^ 0x833EA8FF) ^ 0x8FB23D4F) ^ 0x74161A4E;
        }

        private static string OverrideKeyPath(uint id)
        {
            return OverridesRoot + "\\" + PriorityUser + "\\" + ObfuscateId(id);
        }

        // ---- 查詢 ----
        /// <summary>查詢目前生效中的狀態（runtime=true 為執行階段，false 為開機時載入的設定）。null 表示沒有任何設定。</summary>
        public static RtlFeatureConfiguration? Query(uint id, bool runtime)
        {
            if (!IsSupported) return null;
            ulong stamp = 0;
            RtlFeatureConfiguration cfg;
            int status = RtlQueryFeatureConfiguration(id, runtime ? StoreRuntime : StoreBoot, ref stamp, out cfg);
            if (status != 0) return null;
            return cfg;
        }

        /// <summary>登錄裡是否有我們寫的「開機時停用」覆寫。</summary>
        public static bool HasBootDisableOverride(uint id)
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(OverrideKeyPath(id)))
            {
                if (k == null) return false;
                object v = k.GetValue("EnabledState");
                return v is int && (int)v == (int)FeatureState.Disabled;
            }
        }

        // ---- 寫入 ----
        /// <summary>以「使用者」優先權停用功能：同時寫入執行階段與開機設定。回傳錯誤訊息，成功回傳 null。</summary>
        public static string Disable(uint[] ids)
        {
            if (!IsSupported) return "這個 Windows 版本沒有功能旗標 API";
            RtlFeatureConfigurationUpdate[] updates = new RtlFeatureConfigurationUpdate[ids.Length];
            for (int i = 0; i < ids.Length; i++)
            {
                updates[i].FeatureId = ids[i];
                updates[i].Priority = PriorityUser;
                updates[i].EnabledState = (uint)FeatureState.Disabled;
                updates[i].Operation = OpFeatureState | OpVariantState;
            }
            ulong stamp = 0;
            int status = RtlSetFeatureConfigurations(ref stamp, StoreRuntime, updates, updates.Length);

            // 開機設定：寫入登錄，重新開機後才會套用
            foreach (uint id in ids)
            {
                using (RegistryKey k = Registry.LocalMachine.CreateSubKey(OverrideKeyPath(id)))
                {
                    k.SetValue("EnabledState", (int)FeatureState.Disabled, RegistryValueKind.DWord);
                    k.SetValue("EnabledStateOptions", 0, RegistryValueKind.DWord);
                    k.SetValue("Variant", 0, RegistryValueKind.DWord);
                    k.SetValue("VariantPayload", 0, RegistryValueKind.DWord);
                    k.SetValue("VariantPayloadKind", 0, RegistryValueKind.DWord);
                }
            }
            MarkBootPending();
            return status == 0 ? null : string.Format("執行階段設定回傳 0x{0:X8}（開機設定已寫入）", status);
        }

        /// <summary>移除我們加的覆寫，回到 Windows 預設。</summary>
        public static string Reset(uint[] ids)
        {
            if (!IsSupported) return null;
            RtlFeatureConfigurationUpdate[] updates = new RtlFeatureConfigurationUpdate[ids.Length];
            for (int i = 0; i < ids.Length; i++)
            {
                updates[i].FeatureId = ids[i];
                updates[i].Priority = PriorityUser;
                updates[i].Operation = OpResetState;
            }
            ulong stamp = 0;
            int status = RtlSetFeatureConfigurations(ref stamp, StoreRuntime, updates, updates.Length);

            foreach (uint id in ids)
                Registry.LocalMachine.DeleteSubKeyTree(OverrideKeyPath(id), false);
            MarkBootPending();
            return status == 0 ? null : string.Format("執行階段重設回傳 0x{0:X8}（開機設定已移除）", status);
        }

        private static void MarkBootPending()
        {
            try
            {
                int state = BsdBootPending;
                RtlSetSystemBootStatus(BsdFeatureConfigState, ref state, sizeof(int), IntPtr.Zero);
            }
            catch { }
        }

        public static bool SelfTest()
        {
            uint[] samples = { 0, 1, 60813048, 61934903, 49453572, 0xFFFFFFFF };
            foreach (uint s in samples)
                if (DeobfuscateId(ObfuscateId(s)) != s) return false;
            return Marshal.SizeOf(typeof(RtlFeatureConfiguration)) == 12
                && Marshal.SizeOf(typeof(RtlFeatureConfigurationUpdate)) == 32;
        }
    }
}
