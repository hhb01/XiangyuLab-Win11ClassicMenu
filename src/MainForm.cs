// 祥宇實驗室 Win11 經典右鍵選單還原工具 —— 主視窗
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace XiangyuLab.ClassicMenu
{
    internal sealed class MainForm : Form
    {
        private static readonly Color Accent = Color.FromArgb(0, 103, 192);
        private static readonly Color AccentHover = Color.FromArgb(0, 84, 160);
        private static readonly Color Good = Color.FromArgb(16, 124, 16);
        private static readonly Color Warn = Color.FromArgb(202, 80, 16);
        private static readonly Color Muted = Color.FromArgb(96, 96, 96);
        private static readonly Color CardBg = Color.White;
        private static readonly Color PageBg = Color.FromArgb(243, 243, 243);
        private const string BlogUrl = "https://edu.hhb01.com";

        private readonly string fontName;
        private Label lblStatus, lblStatusHint;
        private TableLayoutPanel tblDetail;
        private Button btnApply, btnRestore, btnExplorer, btnReboot;
        private CheckBox chkAuto;
        private TextBox txtLog;
        private bool busy, suppressAutoEvent;

        public MainForm()
        {
            fontName = FontExists("Microsoft JhengHei UI") ? "Microsoft JhengHei UI" : SystemFonts.MessageBoxFont.Name;
            Text = MenuTweaks.AppName + "  v" + Program.Version;
            Font = new Font(fontName, 9.75f);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            ClientSize = new Size(640, 700);
            MinimumSize = new Size(560, 640);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = PageBg;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            BuildUi();
            Shown += (s, e) => { Log("歡迎使用！本工具會修改登錄與 Windows 功能旗標，隨時可按「還原」恢復。"); RefreshStatus(); };
        }

        private static bool FontExists(string name)
        {
            using (Font f = new Font(name, 10f)) return f.Name == name;
        }

        private Font F(float size, FontStyle style) { return new Font(fontName, size, style); }

        // ================= 介面 =================
        private void BuildUi()
        {
            // ---- 標題列（漸層） ----
            Panel header = new Panel { Dock = DockStyle.Top, Height = 104 };
            header.Paint += (s, e) =>
            {
                using (LinearGradientBrush b = new LinearGradientBrush(header.ClientRectangle,
                    Color.FromArgb(0, 90, 220), Color.FromArgb(0, 178, 190), LinearGradientMode.ForwardDiagonal))
                    e.Graphics.FillRectangle(b, header.ClientRectangle);
            };
            PictureBox logo = new PictureBox
            {
                Image = LoadLogo(),
                SizeMode = PictureBoxSizeMode.Zoom,
                Size = new Size(68, 68),
                Location = new Point(20, 18),
                BackColor = Color.Transparent
            };
            Label title = new Label
            {
                Text = "Win11 經典右鍵選單還原工具",
                Font = F(16f, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(100, 20)
            };
            Label sub = new Label
            {
                Text = "祥宇實驗室出品 ・ 一鍵改回舊版右鍵選單 ・ 支援 21H2 ～ 26H2",
                Font = F(9.75f, FontStyle.Regular),
                ForeColor = Color.FromArgb(225, 240, 255),
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(102, 58)
            };
            header.Controls.AddRange(new Control[] { logo, title, sub });

            // ---- 主體 ----
            TableLayoutPanel body = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(18, 14, 18, 8),
                ColumnCount = 1,
                RowCount = 5,
                BackColor = PageBg
            };
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));   // 狀態卡
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));   // 主按鈕
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));   // 次按鈕
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));   // 自動修復
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // 紀錄

            body.Controls.Add(BuildStatusCard(), 0, 0);

            btnApply = MakeButton("一鍵改回舊版右鍵選單", true);
            btnApply.Height = 52;
            btnApply.Font = F(12.5f, FontStyle.Bold);
            btnApply.Dock = DockStyle.Fill;
            btnApply.Margin = new Padding(0, 12, 0, 6);
            btnApply.Click += (s, e) => RunAction(true);
            body.Controls.Add(btnApply, 0, 1);

            TableLayoutPanel row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, AutoSize = true, Margin = new Padding(0) };
            for (int i = 0; i < 3; i++) row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
            btnRestore = MakeButton("還原成新版選單", false);
            btnExplorer = MakeButton("重新啟動檔案總管", false);
            btnReboot = MakeButton("重新開機", false);
            btnRestore.Click += (s, e) => RunAction(false);
            btnExplorer.Click += (s, e) => RunBackground("重新啟動檔案總管", () => MenuTweaks.RestartExplorer(Log));
            btnReboot.Click += (s, e) => AskReboot(false);
            btnRestore.Margin = new Padding(0, 0, 4, 0);
            btnExplorer.Margin = new Padding(4, 0, 4, 0);
            btnReboot.Margin = new Padding(4, 0, 0, 0);
            row.Controls.Add(btnRestore, 0, 0);
            row.Controls.Add(btnExplorer, 1, 0);
            row.Controls.Add(btnReboot, 2, 0);
            body.Controls.Add(row, 0, 2);

            chkAuto = new CheckBox
            {
                Text = "登入時自動檢查：Windows 更新把選單改回新版時，自動重新套用",
                AutoSize = true,
                Margin = new Padding(2, 12, 0, 6),
                ForeColor = Color.FromArgb(32, 32, 32)
            };
            chkAuto.CheckedChanged += ChkAuto_CheckedChanged;
            body.Controls.Add(chkAuto, 0, 3);

            txtLog = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Font = F(9f, FontStyle.Regular),
                Margin = new Padding(0, 4, 0, 0)
            };
            body.Controls.Add(txtLog, 0, 4);

            // ---- 頁尾 ----
            Panel footer = new Panel { Dock = DockStyle.Bottom, Height = 34, BackColor = PageBg, Padding = new Padding(18, 0, 18, 0) };
            LinkLabel link = new LinkLabel
            {
                Text = "祥宇實驗室 edu.hhb01.com",
                AutoSize = true,
                LinkColor = Accent,
                ActiveLinkColor = AccentHover,
                Location = new Point(18, 8)
            };
            link.LinkClicked += (s, e) => { try { Process.Start(BlogUrl); } catch { } };
            Label ver = new Label
            {
                Text = "v" + Program.Version + " ・ 免費軟體",
                AutoSize = true,
                ForeColor = Muted,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            footer.Controls.Add(link);
            footer.Controls.Add(ver);
            footer.Resize += (s, e) => ver.Location = new Point(footer.ClientSize.Width - ver.Width - 18, 8);

            Controls.Add(body);
            Controls.Add(footer);
            Controls.Add(header);
        }

        private Control BuildStatusCard()
        {
            Panel card = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = CardBg,
                Padding = new Padding(16, 12, 16, 12),
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(0)
            };
            card.Paint += (s, e) =>
            {
                Rectangle r = card.ClientRectangle; r.Width -= 1; r.Height -= 1;
                using (Pen p = new Pen(Color.FromArgb(222, 222, 222))) e.Graphics.DrawRectangle(p, r);
            };

            TableLayoutPanel inner = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 1, AutoSize = true, BackColor = CardBg };
            lblStatus = new Label { Text = "正在檢查…", Font = F(14f, FontStyle.Bold), AutoSize = true, Margin = new Padding(0, 0, 0, 2) };
            lblStatusHint = new Label { Text = "", ForeColor = Muted, AutoSize = true, Margin = new Padding(1, 0, 0, 8) };
            tblDetail = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(0) };
            tblDetail.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            tblDetail.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            inner.Controls.Add(lblStatus);
            inner.Controls.Add(lblStatusHint);
            inner.Controls.Add(tblDetail);
            card.Controls.Add(inner);
            return card;
        }

        private Button MakeButton(string text, bool primary)
        {
            Button b = new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                Height = 40,
                Dock = DockStyle.Fill,
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            if (primary)
            {
                b.BackColor = Accent; b.ForeColor = Color.White;
                b.FlatAppearance.BorderSize = 0;
                b.FlatAppearance.MouseOverBackColor = AccentHover;
                b.FlatAppearance.MouseDownBackColor = Color.FromArgb(0, 66, 128);
            }
            else
            {
                b.BackColor = Color.White; b.ForeColor = Color.FromArgb(32, 32, 32);
                b.FlatAppearance.BorderColor = Color.FromArgb(208, 208, 208);
                b.FlatAppearance.MouseOverBackColor = Color.FromArgb(245, 245, 245);
                b.FlatAppearance.MouseDownBackColor = Color.FromArgb(232, 232, 232);
            }
            return b;
        }

        private static Image LoadLogo()
        {
            Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png");
            return s == null ? null : Image.FromStream(s);
        }

        // ================= 狀態 =================
        private void RefreshStatus()
        {
            MenuStatus st;
            try { st = MenuTweaks.GetStatus(); }
            catch (Exception ex) { Log("讀取狀態失敗：" + ex.Message); return; }

            tblDetail.SuspendLayout();
            tblDetail.Controls.Clear();
            tblDetail.RowStyles.Clear();
            tblDetail.RowCount = 0;
            AddDetail("系統版本", st.Win.ToString(), null);
            AddDetail("傳統舊版機碼", st.OldKey ? "已設定" : "未設定", st.OldKey);
            AddDetail("26H2 新版機碼", st.NewKey ? "已設定" : "未設定", st.NewKey);
            if (st.Win.NeedsFeatureFlags && st.FlagsSupported)
            {
                foreach (FeatureStatus f in st.Features)
                {
                    string v = (f.OverrideWritten ? "已停用" : "未停用") + "　目前：" + f.RuntimeText;
                    if (f.RebootPending) v += "（重新開機後永久保存）";
                    AddDetail("功能旗標 " + f.Id, v, f.OverrideWritten);
                }
            }
            else if (st.Win.IsWin11)
            {
                AddDetail("功能旗標", "此版本不需要修改", null);
            }
            tblDetail.ResumeLayout();

            if (!st.Win.IsWin11)
            {
                SetStatus("這台電腦不是 Windows 11", Muted, "Windows 10 本來就是舊版右鍵選單，不需要這個工具。");
            }
            else if (st.IsClassic && st.RebootPending)
            {
                SetStatus("✔ 已改回舊版右鍵選單（建議重新開機）", Good, "已經立即生效。重新開機一次，設定才會永久保存。");
            }
            else if (st.IsClassic)
            {
                SetStatus("✔ 已改回舊版右鍵選單", Good, "在桌面或檔案上按右鍵試試看。如果還是新版，請重新開機一次。");
            }
            else if (st.AnyApplied && st.RebootPending)
            {
                SetStatus("已還原，重新開機後恢復新版選單", Warn, "請重新開機完成還原。");
            }
            else if (st.AnyApplied)
            {
                SetStatus("只設定了一部分", Warn, "可能被 Windows 更新改掉了，請再按一次「一鍵改回舊版右鍵選單」。");
            }
            else
            {
                SetStatus("目前是 Windows 11 新版右鍵選單", Accent, "按下方藍色按鈕，就能改回舊版（傳統）右鍵選單。");
            }

            suppressAutoEvent = true;
            chkAuto.Checked = st.AutoRepair;
            suppressAutoEvent = false;
            btnReboot.Font = F(9.75f, st.RebootPending ? FontStyle.Bold : FontStyle.Regular);
            btnReboot.ForeColor = st.RebootPending ? Warn : Color.FromArgb(32, 32, 32);
        }

        private void SetStatus(string text, Color color, string hint)
        {
            lblStatus.Text = text;
            lblStatus.ForeColor = color;
            lblStatusHint.Text = hint;
        }

        private void AddDetail(string name, string value, bool? ok)
        {
            Label n = new Label { Text = name, AutoSize = true, ForeColor = Muted, Margin = new Padding(0, 3, 14, 3) };
            Label v = new Label { Text = value, AutoSize = true, Margin = new Padding(0, 3, 0, 3) };
            if (ok.HasValue)
            {
                v.Text = (ok.Value ? "● " : "○ ") + value;
                v.ForeColor = ok.Value ? Good : Color.FromArgb(150, 150, 150);
            }
            int r = tblDetail.RowCount++;
            tblDetail.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tblDetail.Controls.Add(n, 0, r);
            tblDetail.Controls.Add(v, 1, r);
        }

        // ================= 動作 =================
        private void RunAction(bool apply)
        {
            if (!apply)
            {
                if (MessageBox.Show(this, "要把右鍵選單還原成 Windows 11 新版嗎？\n（會移除本工具寫入的所有設定）",
                        MenuTweaks.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            }
            bool reboot = false;
            RunBackground(apply ? "改回舊版右鍵選單" : "還原成新版選單", () =>
            {
                reboot = apply ? MenuTweaks.Apply(Log) : MenuTweaks.Restore(Log);
                MenuTweaks.RestartExplorer(Log);
            }, () => { if (reboot) AskReboot(true); });
        }

        private void RunBackground(string what, Action work) { RunBackground(what, work, null); }

        private void RunBackground(string what, Action work, Action after)
        {
            if (busy) return;
            busy = true;
            SetButtons(false);
            Log("—— " + what + " ——");
            Thread t = new Thread(() =>
            {
                try { work(); Log("完成。"); }
                catch (UnauthorizedAccessException) { Log("權限不足：請用「以系統管理員身分執行」開啟本工具。"); }
                catch (Exception ex) { Log("發生錯誤：" + ex.Message); }
                BeginInvoke(new Action(() =>
                {
                    busy = false;
                    SetButtons(true);
                    RefreshStatus();
                    if (after != null) after();
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        private void SetButtons(bool enabled)
        {
            btnApply.Enabled = btnRestore.Enabled = btnExplorer.Enabled = btnReboot.Enabled = chkAuto.Enabled = enabled;
            Cursor = enabled ? Cursors.Default : Cursors.WaitCursor;
        }

        private void AskReboot(bool afterChange)
        {
            string msg = afterChange
                ? "設定已經立即生效了！\n\n建議重新開機一次，讓功能旗標設定永久保存。要現在重新開機嗎？（請先儲存其他程式的工作）"
                : "要現在重新開機嗎？（請先儲存其他程式的工作）";
            if (MessageBox.Show(this, msg, MenuTweaks.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 3") { CreateNoWindow = true, UseShellExecute = false });
            }
            else if (afterChange)
            {
                Log("記得之後重新開機，舊版選單才會完全生效。");
            }
        }

        private void ChkAuto_CheckedChanged(object sender, EventArgs e)
        {
            if (suppressAutoEvent) return;
            bool on = chkAuto.Checked;
            string err = on ? MenuTweaks.InstallAutoRepair(Application.ExecutablePath) : MenuTweaks.RemoveAutoRepair();
            if (err == null)
                Log(on ? "已開啟登入時自動檢查（程式已複製到 " + MenuTweaks.InstallDir + "）" : "已關閉登入時自動檢查");
            else
                Log((on ? "開啟" : "關閉") + "自動檢查失敗：" + err);
            RefreshStatus();
        }

        private void Log(string line)
        {
            if (InvokeRequired) { BeginInvoke(new Action<string>(Log), line); return; }
            txtLog.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + line + Environment.NewLine);
        }
    }
}
