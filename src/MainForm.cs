using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Media;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Companian
{
    internal sealed class Reminder
    {
        public string Message;
        public int Minutes;
        public bool Repeat;
        public bool Sound;
        public DateTime Next;
    }

    internal static class ReminderStore
    {
        private static string FilePath { get { return Path.Combine(Settings.Dir, "reminders.json"); } }

        public static List<Reminder> Load()
        {
            List<Reminder> list = new List<Reminder>();
            try
            {
                if (!File.Exists(FilePath)) return list;
                IList items = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(FilePath, Encoding.UTF8)) as IList;
                if (items == null) return list;
                DateTime now = DateTime.Now;
                foreach (object item in items)
                {
                    IDictionary<string, object> d = item as IDictionary<string, object>;
                    if (d == null) continue;
                    string msg = DropUtil.Str(d, "message") ?? "";
                    int min = Math.Max(1, DropUtil.IntVal(d, "minutes", 30));
                    bool rep = DropUtil.BoolVal(d, "repeat", false);
                    bool snd = DropUtil.BoolVal(d, "sound", true);
                    string nextRaw = DropUtil.Str(d, "next");
                    DateTime next;
                    if (!DateTime.TryParse(nextRaw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out next))
                        next = now.AddMinutes(min);
                    if (next < now && rep) next = now.AddMinutes(min);
                    list.Add(new Reminder { Message = msg, Minutes = min, Repeat = rep, Sound = snd, Next = next });
                }
            }
            catch (Exception) { }
            return list;
        }

        public static void Save(IList<Reminder> list)
        {
            try
            {
                Directory.CreateDirectory(Settings.Dir);
                StringBuilder sb = new StringBuilder("[");
                for (int i = 0; i < list.Count; i++)
                {
                    Reminder r = list[i];
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"message\":").Append(DropUtil.JsonStr(r.Message))
                      .Append(",\"minutes\":").Append(r.Minutes.ToString(CultureInfo.InvariantCulture))
                      .Append(",\"repeat\":").Append(r.Repeat ? "true" : "false")
                      .Append(",\"sound\":").Append(r.Sound ? "true" : "false")
                      .Append(",\"next\":").Append(DropUtil.JsonStr(r.Next.ToString("o", CultureInfo.InvariantCulture))).Append('}');
                }
                sb.Append(']');
                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception) { }
        }
    }

    internal sealed class MainForm : Form
    {
        private const int HotkeyClicker = 1;
        private const int HotkeyCapture = 2;
        private const int PageCount = 7;
        private const int PageClicker = 0;
        private const int PageShutdown = 1;
        private const int PageAwake = 2;
        private const int PageReminder = 3;
        private const int PageSetup = 4;
        private const int PageDrop = 5;
        private const int PageSettings = 6;

        private enum ClickerState { Idle, Waiting, Running, Done }

        private sealed class PropCols
        {
            public ListView List;
            public float[] Weights;
            public int[] MinWidths;
        }

        private static readonly string[] NavKeys = { "nav_clicker", "nav_shutdown", "nav_awake", "nav_reminder", "nav_setup", "nav_drop", "nav_settings" };
        private static readonly string[] NavGlyphs = { "\uE962", "\uE7E8", "\uE706", "\uE823", "\uE896", "\uE72D", "\uE713" };
        private static readonly int[] QuickMinutes = { 15, 30, 60, 120 };
        private static readonly string[] StartHkNames = { "F4", "F6", "F7", "F9", "F10" };
        private static readonly uint[] StartHkVks = { Native.VK_F4, Native.VK_F6, Native.VK_F7, Native.VK_F9, Native.VK_F10 };
        private static readonly string[] CapHkNames = { "F8", "F11", "F12" };
        private static readonly uint[] CapHkVks = { Native.VK_F8, Native.VK_F11, Native.VK_F12 };
        private static readonly string[] AutoKeyNames = { "Space", "Enter", "Tab", "Escape", "E", "F", "R", "1", "2", "3", "4", "5" };
        private static readonly ushort[] AutoKeyVks = { Native.VK_SPACE, Native.VK_RETURN, Native.VK_TAB, Native.VK_ESCAPE, Native.VK_E, Native.VK_F, Native.VK_R, Native.VK_1, Native.VK_2, Native.VK_3, Native.VK_4, Native.VK_5 };

        private readonly Settings settings;
        private readonly Clicker clicker = new Clicker();
        private readonly KeepAwake awake = new KeepAwake();
        private readonly DropServer dropServer = new DropServer();
        private readonly List<KeyValuePair<Control, string>> texts = new List<KeyValuePair<Control, string>>();
        private readonly FlowLayoutPanel[] pages = new FlowLayoutPanel[PageCount];
        private readonly bool[] pageBuilt = new bool[PageCount];
        private readonly List<NavItem> navItems = new List<NavItem>();
        private readonly List<PropCols> propLists = new List<PropCols>();
        private readonly List<string> failedHotkeys = new List<string>();
        private readonly List<Reminder> reminders = new List<Reminder>();
        private readonly List<ToastForm> openToasts = new List<ToastForm>();
        private readonly List<string> pendingDropLogs = new List<string>();
        private readonly Icon appIcon;

        private Theme theme;
        private bool allowShow;
        private bool loading;
        private bool exiting;
        private bool cleanedUp;
        private bool skipSave;
        private bool trayHintShown;
        private bool dropStartedOnce;
        private bool hotspotQueriedOnce;
        private int currentPage;
        private int lastCardWidth = 760;
        private int lastResizedWidth = -1;
        private int lastResizedPage = -1;
        private int hkStartIdx = 1; // F6
        private int hkCapIdx = 0;   // F8

        private SmoothPanel content;
        private Label lblNavFooter;
        private NotifyIcon tray;
        private ContextMenuStrip trayMenu;
        private ToolStripMenuItem trayShow, trayClicker, trayExit;
        private System.Windows.Forms.Timer secondTimer, fastTimer, pickTimer;

        // Auto clicker
        private Button btnClicker, btnPick, btnWindowPick;
        private Label lblClickerStatus, lblLivePos, lblRate, lblWindowTarget;
        private StatusBadge badgeClicker;
        private RadioButton rbCursor, rbFixed, rbWindow, rbCount, rbDuration, rbInfinite;
        private NumericUpDown nX, nY, nH, nM, nS, nMs, nJitter, nCount, nDuration, nDelay;
        private ComboBox cbInputMode, cbKey, cbButton, cbClickType;
        private ClickerState clickerState = ClickerState.Idle;
        private int clickerValue;
        private string clickerErrorKey;
        private int pickLeft;
        private Button pickButton;
        private bool pickingWindowTarget;
        private IntPtr targetWindow;
        private int targetOffsetX, targetOffsetY;
        private string targetWindowTitle = "";

        // Click sequence
        private readonly List<ClickStep> steps = new List<ClickStep>();
        private RadioButton rbSequence;
        private CardPanel cardClick, cardSeq;
        private ListView lvSeq;
        private NumericUpDown sqX, sqY, sqDelay;
        private ComboBox sqButton, sqType;
        private Button sqPick;
        private Label lblSeqInfo;
        private string seqFile;
        private bool sequenceRun;

        // Shutdown timer
        private Label lblSdBig, lblSdInfo;
        private StatusBadge badgeSd;
        private Button btnSdStart, btnSdCancel;
        private readonly List<Button> quickButtons = new List<Button>();
        private ComboBox cbAction;
        private RadioButton rbAfter, rbAt;
        private NumericUpDown sdH, sdM, sdS, atH, atM;
        private CheckBox chkForce, chkWarn;
        private DateTime? sdDue;
        private PowerAction sdAction;
        private bool sdForce;
        private bool warnShown;
        private WarningForm warnForm;

        // Keep awake
        private Label lblAwBig, lblAwInfo;
        private StatusBadge badgeAw;
        private Button btnAwake;
        private CheckBox chkDisplay, chkJiggle;
        private RadioButton rbAwForever, rbAwFor;
        private NumericUpDown nAwMin;
        private DateTime? awUntil;
        private int jiggleTick;

        // Reminders
        private TextBox txtRm;
        private NumericUpDown nRmMin;
        private CheckBox chkRmRepeat, chkRmSound;
        private ListView lvRm;

        // Bulk install
        private readonly SetupRunner setup = new SetupRunner();
        private readonly List<SetupItem> setupItems = new List<SetupItem>();
        private readonly List<Control> setupEditors = new List<Control>();
        private ListView lvSetup, lvSearch;
        private Button btnSetup, btnSearch;
        private Label lblSetupStatus;
        private TextBox txtSearch, txtArgs, txtLog;
        private CheckBox chkUserOnly;
        private bool setupFilling;
        private bool setupRan;
        private bool checkingWinget;

        // Local File Drop
        private readonly List<DropContact> dropContacts = new List<DropContact>();
        private readonly List<DropSharedFile> dropSharedFiles = new List<DropSharedFile>();
        private List<DropPeer> dropPeersCache = new List<DropPeer>();
        private StatusBadge badgeDrop, badgeHotspot;
        private Label lblDropStatus, lblHotspotCreds, lblDropUrl;
        private ProgressBar pbDrop;
        private Button btnDropCancel, btnHotspotToggle, btnCopyUrl;
        private ComboBox cbDropVisQuick, cbDropVis, cbDropApprove, cbDropAdapter;
        private TextBox txtDropName, txtDropPin, txtDropDir, txtDropContactName, txtDropLog, txtDropText;
        private CheckBox chkDropLan;
        private PictureBox picWifiQr, picWebQr;
        private ListView lvDropPeers, lvDropShared, lvDropContacts;
        private HotspotStatus lastHotspot = new HotspotStatus();
        private bool hotspotBusy;
        private bool dropSending;
        private string lastReceivedText = "";
        private string dropStartError;

        // Settings
        private ComboBox cbLang, cbTheme, cbHkStart, cbHkCapture;
        private CheckBox chkTop, chkTray, chkAuto, chkDesk;
        private Button btnInstall, btnUninstall, btnElevatedShortcut, btnCheckUpdate;
        private Label lblInstallState, lblAbout;
        private LinkLabel lnkGit;
        private bool prefTopMost, prefTrayToTray = true;

        public MainForm(Settings settings, bool startInTray)
        {
            this.settings = settings;
            allowShow = !startInTray;
            hkStartIdx = Math.Max(0, Math.Min(StartHkVks.Length - 1, settings.GetInt("hk_start", 1)));
            hkCapIdx = Math.Max(0, Math.Min(CapHkVks.Length - 1, settings.GetInt("hk_capture", 0)));
            prefTopMost = settings.GetBool("topmost", false);
            prefTrayToTray = settings.GetBool("tray", true);

            // Load lightweight persistent data without building inactive pages.
            dropContacts.AddRange(DropContactStore.Load());
            reminders.AddRange(ReminderStore.Load());

            SuspendLayout();
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = AppInfo.Name;
            Font = Fonts.Body;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1100, 760);
            MinimumSize = new Size(860, 600);
            appIcon = LoadAppIcon();
            Icon = appIcon;

            theme = Theme.Get(settings.Get("theme", "dark") != "light");
            BuildShell();
            BuildTray();
            ResumeLayout(false);

            TopMost = prefTopMost;
            int startPage = Math.Max(0, Math.Min(PageCount - 1, settings.GetInt("page", 0)));
            theme.Apply(this);
            ApplyShellTexts();
            SelectPage(startPage);

            clicker.Countdown += delegate(int s) { Ui(delegate { SetClickerState(ClickerState.Waiting, s); UpdateNavDots(); }); };
            clicker.Progress += delegate(int n) { Ui(delegate { SetClickerState(ClickerState.Running, n); }); };
            clicker.Failed += delegate { Ui(delegate { clickerErrorKey = "clk_input_fail"; }); };
            clicker.Finished += delegate(int n) { Ui(delegate { SetClickerState(clickerErrorKey == null ? ClickerState.Done : ClickerState.Idle, n); UpdateNavDots(); }); };
            setup.ItemChanged += delegate(SetupItem it) { Ui(delegate { UpdateSetupRow(it); UpdateSetupUi(); }); };
            setup.Log += delegate(string line) { Ui(delegate { AppendSetupLog(line); }); };
            setup.Finished += delegate { Ui(delegate { UpdateSetupUi(); UpdateNavDots(); }); };

            dropServer.IncomingRequestCallback = PromptIncomingTransfer;
            dropServer.ContactAutoAdded += delegate(DropContact c) { Ui(delegate { OnDropContactAutoAdded(c); }); };
            dropServer.LogMessage += delegate(string msg) { Ui(delegate { AppendDropLog(msg); }); };
            dropServer.PeersChanged += delegate { Ui(delegate { RefreshDropPeers(); }); };
            dropServer.TransferProgress += delegate(string file, int pct) { Ui(delegate { UpdateDropProgress(false, file, pct); }); };
            dropServer.FileReceived += delegate(string path, long size, string from)
            {
                Ui(delegate
                {
                    new ToastForm(theme, AppInfo.Name + " Drop",
                        Path.GetFileName(path) + " (" + DropUtil.FormatBytes(size) + ") ← " + from).Show();
                });
            };
            dropServer.TextReceived += delegate(string text, string from)
            {
                Ui(delegate
                {
                    lastReceivedText = text;
                    string preview = text.Length > 100 ? text.Substring(0, 100) + "…" : text;
                    new ToastForm(theme, AppInfo.Name + " Drop · " + from, preview).Show();
                });
            };

            secondTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            secondTimer.Tick += OnSecondTick;
            SyncSecondTimer();
            fastTimer = new System.Windows.Forms.Timer { Interval = 250 };
            fastTimer.Tick += delegate { UpdateLivePosition(); };
            pickTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            pickTimer.Tick += OnPickTick;

            Lang.Changed += OnLanguageChanged;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ResizeActivePage(true);
            if (!dropStartedOnce)
            {
                dropStartedOnce = true;
                DropConfig cfg = BuildDropConfig();
                dropServer.UpdateConfig(cfg);
                if (cfg.Visibility != DropVisibility.Off)
                    ThreadPool.QueueUserWorkItem(delegate { StartDropServerAsync(); });
                else
                    UpdateDropStatusUi();
            }
        }

        private void SyncSecondTimer()
        {
            if (secondTimer == null) return;
            bool need = sdDue.HasValue || awake.Active || reminders.Count > 0;
            if (need && !secondTimer.Enabled) secondTimer.Start();
            else if (!need && secondTimer.Enabled) secondTimer.Stop();
        }

        private static void FixNumericMargins(Control parent, float scale)
        {
            foreach (Control c in parent.Controls)
            {
                if (c is NumericUpDown)
                    c.Margin = new Padding(0, (int)Math.Round(2 * scale), (int)Math.Round(4 * scale), (int)Math.Round(2 * scale));
                else
                    FixNumericMargins(c, scale);
            }
        }

        // ------------------------------------------------------------------ layout helpers

        private static Icon LoadAppIcon()
        {
            using (Stream s = typeof(MainForm).Assembly.GetManifestResourceStream("Companian.app.ico"))
            {
                if (s != null) return new Icon(s);
            }
            return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }

        private T Bind<T>(T control, string key) where T : Control
        {
            if (key != null) texts.Add(new KeyValuePair<Control, string>(control, key));
            return control;
        }

        private Label Lbl(string key) { return Bind(new Label { AutoSize = true, Margin = new Padding(0, 6, 6, 0) }, key); }
        private Label Unit(string key) { return Bind(new Label { AutoSize = true, Margin = new Padding(0, 6, 12, 0), Tag = "muted" }, key); }
        private Label Muted(string key) { return Bind(new Label { AutoSize = true, Margin = new Padding(0, 4, 0, 2), Tag = "muted", MaximumSize = new Size(lastCardWidth - 44, 0) }, key); }

        private static NumericUpDown Num(int min, int max, int value, int width)
        {
            return new NumericUpDown
            {
                Minimum = min, Maximum = max, Value = value, Width = width,
                BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 2, 4, 2), TextAlign = HorizontalAlignment.Right
            };
        }

        private static ComboBox Combo(int width) { return new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = width, Margin = new Padding(0, 2, 12, 2) }; }
        private CheckBox Chk(string key) { return Bind(new CheckBox { AutoSize = true, Margin = new Padding(0, 4, 12, 3) }, key); }
        private RadioButton Radio(string key) { return Bind(new RadioButton { AutoSize = true, Margin = new Padding(0, 4, 8, 3) }, key); }

        private Button Btn(string key, string role)
        {
            return Bind(new Button
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(106, 36),
                Padding = new Padding(14, 0, 14, 0), Margin = new Padding(0, 4, 8, 3), Tag = role
            }, key);
        }

        private Button SmallBtn(string key)
        {
            Button b = Btn(key, null);
            b.MinimumSize = new Size(76, 30);
            b.Padding = new Padding(10, 0, 10, 0);
            return b;
        }

        private static SmoothFlowPanel Row(params Control[] controls)
        {
            SmoothFlowPanel p = new SmoothFlowPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0, 2, 0, 2)
            };
            p.Controls.AddRange(controls);
            return p;
        }

        private CardPanel Card(string titleKey, bool accentTop, params Control[] rows)
        {
            CardPanel p = new CardPanel { AccentTop = accentTop };
            if (titleKey != null)
            {
                Label heading = Bind(new Label
                {
                    AutoSize = true, Font = Fonts.Section, Tag = "accenttext", Margin = new Padding(0, 0, 0, 8)
                }, titleKey);
                p.Controls.Add(heading);
            }
            foreach (Control r in rows)
            {
                p.Controls.Add(r);
                RegisterResponsive(p, r);
            }
            return p;
        }

        private CardPanel Card(string titleKey, params Control[] rows) { return Card(titleKey, false, rows); }

        private static void RegisterResponsive(CardPanel card, Control c)
        {
            if (c is ListView || (c is TextBox && ((TextBox)c).Multiline) || c is ProgressBar)
                card.FillControls.Add(c);
            else if (c is Label && (c.Tag as string) == "muted")
                card.WrapLabels.Add((Label)c);
            foreach (Control child in c.Controls)
                if (child is Label && (child.Tag as string) == "muted") card.WrapLabels.Add((Label)child);
        }

        private void RegisterProportionalColumns(ListView list, float[] weights, int[] minWidths)
        {
            propLists.Add(new PropCols { List = list, Weights = weights, MinWidths = minWidths });
        }

        private void SetupListView(ListView list)
        {
            list.OwnerDraw = true;
            list.GridLines = false;
            list.DrawColumnHeader += delegate(object sender, DrawListViewColumnHeaderEventArgs e)
            {
                if (theme == null) { e.DrawDefault = true; return; }
                e.Graphics.FillRectangle(theme.CardHeaderBrush, e.Bounds);
                e.Graphics.DrawLine(theme.BorderPen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, Fonts.SmallBold,
                    Rectangle.Inflate(e.Bounds, -10, 0), theme.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            };
            list.DrawItem += delegate(object sender, DrawListViewItemEventArgs e)
            {
                if (list.View != View.Details) e.DrawDefault = true;
            };
            list.DrawSubItem += delegate(object sender, DrawListViewSubItemEventArgs e)
            {
                if (theme == null) { e.DrawDefault = true; return; }
                e.Graphics.FillRectangle(e.Item.Selected ? theme.NavActiveBrush : theme.InputBrush, e.Bounds);
                Color rowText = list.Enabled ? theme.Text : theme.Muted;

                int left = 10;
                if (list.CheckBoxes && e.ColumnIndex == 0)
                {
                    Rectangle box = new Rectangle(e.Bounds.Left + 8, e.Bounds.Top + (e.Bounds.Height - 14) / 2, 14, 14);
                    e.Graphics.FillRectangle(e.Item.Checked ? theme.AccentBrush : theme.SurfaceBrush, box);
                    e.Graphics.DrawRectangle(e.Item.Checked ? theme.BorderPen : theme.BorderStrongPen, box);
                    if (e.Item.Checked)
                    {
                        e.Graphics.DrawLine(theme.CheckTickPen, box.Left + 3, box.Top + 7, box.Left + 6, box.Top + 10);
                        e.Graphics.DrawLine(theme.CheckTickPen, box.Left + 6, box.Top + 10, box.Left + 11, box.Top + 3);
                    }
                    left = 29;
                }

                Rectangle text = Rectangle.FromLTRB(e.Bounds.Left + left, e.Bounds.Top + 1, e.Bounds.Right - 8, e.Bounds.Bottom - 1);
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, list.Font, text, rowText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                if (e.ColumnIndex == list.Columns.Count - 1)
                    e.Graphics.DrawLine(theme.BorderPen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            };
        }

        private FlowLayoutPanel NewPage(int index, string titleKey, string subtitleKey)
        {
            SmoothFlowPanel p = new SmoothFlowPanel
            {
                Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
                AutoScroll = true, Padding = new Padding(32, 26, 28, 28), Visible = false
            };
            Label title = Bind(new Label { AutoSize = true, Font = Fonts.Header, Margin = new Padding(0, 0, 0, 2) }, titleKey);
            Label sub = Bind(new Label { AutoSize = true, Tag = "muted", Margin = new Padding(2, 0, 0, 14), MaximumSize = new Size(lastCardWidth, 0) }, subtitleKey);
            p.Controls.Add(title);
            p.Controls.Add(sub);
            content.Controls.Add(p);
            pages[index] = p;
            return p;
        }

        private static void Group(params RadioButton[] buttons)
        {
            foreach (RadioButton rb in buttons)
            {
                RadioButton self = rb;
                self.CheckedChanged += delegate
                {
                    if (!self.Checked) return;
                    foreach (RadioButton other in buttons)
                        if (other != self) other.Checked = false;
                };
            }
        }

        private static void SetCombo(ComboBox cb, params string[] keys)
        {
            if (cb == null) return;
            int index = cb.SelectedIndex;
            cb.BeginUpdate();
            cb.Items.Clear();
            foreach (string k in keys) cb.Items.Add(Lang.T(k));
            cb.SelectedIndex = index < 0 ? 0 : Math.Min(index, keys.Length - 1);
            cb.EndUpdate();
        }

        private static decimal Clamp(NumericUpDown n, int value)
        {
            return Math.Max(n.Minimum, Math.Min(n.Maximum, value));
        }

        private void Ui(MethodInvoker action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(action); }
            catch (InvalidOperationException) { }
        }

        // ------------------------------------------------------------------ responsive engine

        private void ResizeActivePage(bool force)
        {
            if (content == null || WindowState == FormWindowState.Minimized) return;
            if (currentPage < 0 || currentPage >= PageCount || pages[currentPage] == null) return;
            int cw = content.ClientSize.Width;
            if (!force && lastResizedPage == currentPage && Math.Abs(cw - lastResizedWidth) < 4) return;
            lastResizedWidth = cw;
            lastResizedPage = currentPage;

            int avail = cw - SystemInformation.VerticalScrollBarWidth - 62;
            int cardW = Math.Max(500, Math.Min(1080, avail));
            lastCardWidth = cardW;

            FlowLayoutPanel page = pages[currentPage];
            page.SuspendLayout();
            foreach (Control c in page.Controls)
            {
                CardPanel cp = c as CardPanel;
                if (cp != null) cp.SetCardWidth(cardW);
                else if (c is Label && (c.Tag as string) == "muted") c.MaximumSize = new Size(cardW, 0);
            }

            // Adjust single-line wide text boxes gracefully for 860px minimum windows
            int wideInput = Math.Max(220, Math.Min(420, cardW - 220));
            if (txtRm != null && IsDescendantOf(txtRm, page)) txtRm.Width = wideInput;
            if (txtArgs != null && IsDescendantOf(txtArgs, page)) txtArgs.Width = Math.Max(180, Math.Min(360, cardW - 260));
            if (txtDropDir != null && IsDescendantOf(txtDropDir, page)) txtDropDir.Width = Math.Max(180, Math.Min(360, cardW - 310));
            if (txtSearch != null && IsDescendantOf(txtSearch, page)) txtSearch.Width = Math.Max(180, Math.Min(320, cardW - 280));

            foreach (PropCols pc in propLists)
            {
                if (!IsDescendantOf(pc.List, page)) continue;
                int totalW = Math.Max(200, pc.List.ClientSize.Width - 2);
                if (totalW < 220) totalW = cardW - 48;
                int used = 0;
                for (int i = 0; i < pc.List.Columns.Count && i < pc.Weights.Length; i++)
                {
                    int w = (i == pc.List.Columns.Count - 1)
                        ? Math.Max(pc.MinWidths[i], totalW - used)
                        : Math.Max(pc.MinWidths[i], (int)Math.Floor(totalW * pc.Weights[i]));
                    pc.List.Columns[i].Width = w;
                    used += w;
                }
            }
            page.ResumeLayout(true);
        }

        private static bool IsDescendantOf(Control c, Control root)
        {
            Control cur = c;
            while (cur != null) { if (cur == root) return true; cur = cur.Parent; }
            return false;
        }

        // ------------------------------------------------------------------ shell & lazy page building

        private void BuildShell()
        {
            content = new SmoothPanel { Dock = DockStyle.Fill };
            content.SizeChanged += delegate { ResizeActivePage(false); };

            SmoothPanel nav = new SmoothPanel { Dock = DockStyle.Left, Width = 236, Tag = "nav" };
            nav.Paint += delegate(object sender, PaintEventArgs e)
            {
                if (theme != null) e.Graphics.DrawLine(theme.BorderPen, nav.Width - 1, 0, nav.Width - 1, nav.Height);
            };

            PictureBox logo = new PictureBox
            {
                Image = new Icon(appIcon, 32, 32).ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom,
                Location = new Point(20, 22), Size = new Size(36, 36)
            };
            Label brand = new Label { Text = AppInfo.Name, Font = Fonts.Brand, AutoSize = true, Location = new Point(66, 20) };
            Label version = new Label { Text = "v" + AppInfo.Version + " · Suite", Font = Fonts.Small, AutoSize = true, Location = new Point(68, 46), Tag = "muted" };

            SmoothFlowPanel list = new SmoothFlowPanel
            {
                FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true,
                Location = new Point(0, 84), Size = new Size(235, Math.Max(0, nav.Height - 122)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Tag = "nav"
            };
            for (int i = 0; i < NavKeys.Length; i++)
            {
                int index = i;
                NavItem item = new NavItem { Width = 235, Glyph = NavGlyphs[i] };
                item.Click += delegate { SelectPage(index); };
                navItems.Add(item);
                list.Controls.Add(item);
            }

            lblNavFooter = Bind(new Label
            {
                Font = Fonts.Small, AutoSize = true, Tag = "muted",
                Anchor = AnchorStyles.Left | AnchorStyles.Bottom, Location = new Point(20, nav.Height - 30)
            }, "nav_footer");
            nav.Resize += delegate
            {
                list.Size = new Size(Math.Max(0, nav.Width - 1), Math.Max(0, nav.Height - 122));
                lblNavFooter.Top = nav.Height - 30;
            };

            nav.Controls.AddRange(new Control[] { logo, brand, version, list, lblNavFooter });
            Controls.Add(content);
            Controls.Add(nav);
        }

        private void FillPageCombos(int pageIndex)
        {
            switch (pageIndex)
            {
                case PageClicker:
                    SetCombo(cbInputMode, "clk_mode_mouse", "clk_mode_key");
                    SetCombo(cbButton, "btn_left", "btn_right", "btn_middle");
                    SetCombo(cbClickType, "clk_single", "clk_double");
                    SetCombo(sqButton, "btn_left", "btn_right", "btn_middle");
                    SetCombo(sqType, "clk_single", "clk_double");
                    break;
                case PageShutdown:
                    SetCombo(cbAction, Power.ActionKeys);
                    break;
                case PageDrop:
                    SetCombo(cbDropVisQuick, "dr_vis_off", "dr_vis_everyone", "dr_vis_contacts");
                    SetCombo(cbDropVis, "dr_vis_off", "dr_vis_everyone", "dr_vis_contacts");
                    SetCombo(cbDropApprove, "dr_approve_ask", "dr_approve_contacts", "dr_approve_auto");
                    break;
                case PageSettings:
                    SetCombo(cbTheme, "th_dark", "th_light");
                    break;
            }
        }

        private void EnsurePageBuilt(int index)
        {
            if (pageBuilt[index]) return;
            pageBuilt[index] = true;

            bool prevLoading = loading;
            loading = true;
            SuspendLayout();
            switch (index)
            {
                case PageClicker: BuildClickerPage(); FillPageCombos(index); LoadClickerSettings(); break;
                case PageShutdown: BuildShutdownPage(); FillPageCombos(index); LoadShutdownSettings(); break;
                case PageAwake: BuildAwakePage(); LoadAwakeSettings(); break;
                case PageReminder: BuildReminderPage(); LoadReminderSettings(); break;
                case PageSetup: BuildSetupPage(); LoadSetupSettings(); break;
                case PageDrop: BuildDropPage(); FillPageCombos(index); LoadDropSettings(); break;
                case PageSettings: BuildSettingsPage(); FillPageCombos(index); LoadGeneralSettings(); break;
            }
            FixNumericMargins(pages[index], CurrentAutoScaleDimensions.Width / 96f);
            theme.Apply(pages[index]);
            ApplyPageTexts(index, true);
            ResumeLayout(false);
            loading = prevLoading;
        }

        private void SelectPage(int index)
        {
            EnsurePageBuilt(index);
            currentPage = index;
            for (int i = 0; i < PageCount; i++)
            {
                if (pages[i] != null) pages[i].Visible = i == index;
                navItems[i].Selected = i == index;
            }
            ActiveControl = null;
            settings.Set("page", index);
            UpdateLiveTimer();
            ResizeActivePage(true);

            if (index == PageDrop)
            {
                RefreshDropAdapters();
                RefreshDropPeers();
                if (!hotspotQueriedOnce)
                {
                    hotspotQueriedOnce = true;
                    RefreshHotspotAsync();
                }
            }
        }

        private void UpdateNavDots()
        {
            if (navItems.Count < PageCount) return;
            navItems[PageClicker].ActiveDot = clickerState == ClickerState.Waiting || clickerState == ClickerState.Running;
            navItems[PageShutdown].ActiveDot = sdDue.HasValue;
            navItems[PageAwake].ActiveDot = awake.Active;
            navItems[PageReminder].ActiveDot = reminders.Count > 0;
            navItems[PageSetup].ActiveDot = setup.IsRunning;
            navItems[PageDrop].ActiveDot = dropServer.IsRunning && dropServer.GetConfigSnapshot().Visibility != DropVisibility.Off;
        }

        private void UpdateLiveTimer()
        {
            if (fastTimer == null) return;
            if (Visible && WindowState != FormWindowState.Minimized && pages[PageClicker] != null && pages[PageClicker].Visible) fastTimer.Start();
            else fastTimer.Stop();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); UpdateLiveTimer(); }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); UpdateLiveTimer(); }

        private void BuildTray()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            trayMenu = menu;
            trayShow = new ToolStripMenuItem();
            trayShow.Font = new Font(menu.Font, FontStyle.Bold);
            trayShow.Click += delegate { ShowFromTray(); };
            trayClicker = new ToolStripMenuItem();
            trayClicker.Click += delegate { ToggleClicker(); };
            trayExit = new ToolStripMenuItem();
            trayExit.Click += delegate { ExitApp(true); };
            menu.Items.AddRange(new ToolStripItem[] { trayShow, trayClicker, new ToolStripSeparator(), trayExit });

            tray = new NotifyIcon
            {
                Icon = new Icon(appIcon, SystemInformation.SmallIconSize),
                Text = AppInfo.Name, ContextMenuStrip = menu, Visible = true
            };
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowFromTray(); };
            ApplyTrayTheme();
        }

        // ------------------------------------------------------------------ page builders

        private void BuildClickerPage()
        {
            FlowLayoutPanel page = NewPage(PageClicker, "nav_clicker", "clk_sub");

            badgeClicker = new StatusBadge();
            btnClicker = Btn(null, "accent");
            btnClicker.MinimumSize = new Size(164, 40);
            btnClicker.Font = Fonts.Bold;
            btnClicker.Click += delegate { ToggleClicker(); };
            lblClickerStatus = new Label { AutoSize = true, Margin = new Padding(8, 12, 0, 0), MaximumSize = new Size(520, 0) };
            page.Controls.Add(Card(null, true, Row(btnClicker, badgeClicker, lblClickerStatus)));

            rbCursor = Radio("clk_pos_cursor");
            rbFixed = Radio("clk_pos_fixed");
            rbWindow = Radio("clk_pos_window");
            rbSequence = Radio("clk_pos_sequence");
            rbSequence.CheckedChanged += delegate { UpdateSequenceMode(); };
            nX = Num(-100000, 100000, 0, 76);
            nY = Num(-100000, 100000, 0, 76);
            nX.ValueChanged += delegate { if (!loading) rbFixed.Checked = true; };
            nY.ValueChanged += delegate { if (!loading) rbFixed.Checked = true; };
            btnPick = Btn("clk_pick", null); btnPick.Click += delegate { StartPick(btnPick); };
            btnWindowPick = Btn("clk_window_pick", null); btnWindowPick.Click += delegate { rbWindow.Checked = true; StartPick(btnWindowPick); };
            lblWindowTarget = new Label { AutoSize = true, Margin = new Padding(0, 2, 0, 2), Tag = "accenttext" };
            lblLivePos = new Label { AutoSize = true, Margin = new Padding(0, 4, 0, 0), Tag = "muted" };
            Group(rbCursor, rbFixed, rbWindow, rbSequence);
            page.Controls.Add(Card("clk_card_pos",
                Row(rbCursor),
                Row(rbFixed, new Label { Text = "X", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, nX,
                    new Label { Text = "Y", AutoSize = true, Margin = new Padding(8, 6, 4, 0) }, nY, btnPick),
                Row(rbWindow, btnWindowPick),
                Row(lblWindowTarget),
                Row(rbSequence),
                Row(lblLivePos),
                Muted("clk_pick_hint"),
                Muted("clk_window_hint")));

            BuildSequenceCard(page);

            cbInputMode = Combo(156);
            cbInputMode.SelectedIndexChanged += delegate { UpdateInputModeUi(); };
            cbKey = Combo(110);
            cbKey.Items.AddRange(AutoKeyNames);
            cbKey.SelectedIndex = 0;

            cbButton = Combo(116);
            cbClickType = Combo(136);
            nH = Num(0, 23, 0, 52); nM = Num(0, 59, 0, 52); nS = Num(0, 59, 0, 52); nMs = Num(0, 999, 100, 64);
            nJitter = Num(0, 5000, 0, 72);
            foreach (NumericUpDown n in new[] { nH, nM, nS, nMs }) n.ValueChanged += delegate { UpdateRate(); };
            lblRate = new Label { AutoSize = true, Margin = new Padding(0, 4, 0, 0), Tag = "accenttext", Font = Fonts.SmallBold };
            Label typeLabel = Lbl("clk_type"); typeLabel.Margin = new Padding(8, 6, 6, 0);
            Label keyLabel = Lbl("clk_key_label"); keyLabel.Margin = new Padding(8, 6, 6, 0);
            cardClick = Card("clk_card_click",
                Row(Lbl("clk_input_mode"), cbInputMode, keyLabel, cbKey),
                Row(Lbl("clk_button"), cbButton, typeLabel, cbClickType),
                Row(Lbl("clk_interval"), nH, Unit("unit_h"), nM, Unit("unit_m"), nS, Unit("unit_s"), nMs, Unit("unit_ms")),
                Row(Lbl("clk_jitter"), nJitter, Unit("unit_ms")),
                Row(lblRate));
            page.Controls.Add(cardClick);

            rbCount = Radio("clk_rep_count");
            rbDuration = Radio("clk_rep_duration");
            rbInfinite = Radio("clk_rep_infinite");
            nCount = Num(1, 100000000, 100, 104);
            nDuration = Num(1, 604800, 60, 104);
            nDelay = Num(0, 3600, 2, 68);
            nCount.ValueChanged += delegate { if (!loading) rbCount.Checked = true; };
            nDuration.ValueChanged += delegate { if (!loading) rbDuration.Checked = true; };
            Group(rbCount, rbDuration, rbInfinite);
            page.Controls.Add(Card("clk_card_repeat",
                Row(rbCount, nCount), Row(rbDuration, nDuration), Row(rbInfinite), Row(Lbl("clk_delay"), nDelay)));
        }

        private void BuildSequenceCard(FlowLayoutPanel page)
        {
            lvSeq = new SmoothListView
            {
                View = View.Details, FullRowSelect = true, HideSelection = false, MultiSelect = false,
                HeaderStyle = ColumnHeaderStyle.Nonclickable, BorderStyle = BorderStyle.FixedSingle,
                Size = new Size(640, 200), Margin = new Padding(0, 2, 0, 4)
            };
            SetupListView(lvSeq);
            foreach (int width in new[] { 46, 80, 80, 100, 110, 140 }) lvSeq.Columns.Add("", width);
            RegisterProportionalColumns(lvSeq, new[] { 0.08f, 0.14f, 0.14f, 0.18f, 0.20f, 0.26f }, new[] { 40, 64, 64, 72, 84, 96 });
            lvSeq.SelectedIndexChanged += delegate { OnSequenceSelected(); };
            lvSeq.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Delete) RemoveStep(); };

            Button up = SmallBtn("seq_up"); up.Click += delegate { MoveStep(-1); };
            Button down = SmallBtn("seq_down"); down.Click += delegate { MoveStep(1); };
            Button remove = SmallBtn("seq_remove"); remove.Click += delegate { RemoveStep(); };
            Button clear = SmallBtn("seq_clear"); clear.Click += delegate { ClearSteps(); };

            sqX = Num(-100000, 100000, 0, 76); sqY = Num(-100000, 100000, 0, 76);
            sqPick = Btn("clk_pick", null); sqPick.Click += delegate { StartPick(sqPick); };
            sqButton = Combo(116); sqType = Combo(136);
            sqDelay = Num(0, ClickStep.MaxDelayMs, 500, 104);
            Label typeLabel = Lbl("clk_type"); typeLabel.Margin = new Padding(8, 6, 6, 0);

            Button add = Btn("seq_add", "accent"); add.Click += delegate { AddStep(); };
            Button update = Btn("seq_update", null); update.Click += delegate { UpdateStep(); };
            Button save = Btn("seq_save", null); save.Click += delegate { SaveSequenceFile(); };
            Button load = Btn("seq_load", null); load.Click += delegate { LoadSequenceFile(); };
            lblSeqInfo = new Label { AutoSize = true, Tag = "muted", Margin = new Padding(0, 2, 0, 4) };

            cardSeq = Card("seq_card", lvSeq, lblSeqInfo, Row(up, down, remove, clear),
                Row(new Label { Text = "X", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, sqX,
                    new Label { Text = "Y", AutoSize = true, Margin = new Padding(8, 6, 4, 0) }, sqY, sqPick),
                Row(Lbl("clk_button"), sqButton, typeLabel, sqType),
                Row(Lbl("seq_delay"), sqDelay, Unit("unit_ms")),
                Row(add, update, save, load), Muted("seq_hint"));
            cardSeq.Visible = false;
            page.Controls.Add(cardSeq);
        }

        private void BuildShutdownPage()
        {
            FlowLayoutPanel page = NewPage(PageShutdown, "nav_shutdown", "sd_sub");
            badgeSd = new StatusBadge();
            lblSdBig = new Label { AutoSize = true, Font = Fonts.Big, Margin = new Padding(0) };
            lblSdInfo = new Label { AutoSize = true, Tag = "muted", Margin = new Padding(3, 0, 0, 8) };
            btnSdStart = Btn("sd_start", "accent"); btnSdStart.Click += delegate { StartShutdownTimer(); };
            btnSdCancel = Btn("sd_cancel", "danger"); btnSdCancel.Click += delegate { CancelShutdownTimer(); };
            page.Controls.Add(Card(null, true, Row(lblSdBig, badgeSd), Row(lblSdInfo), Row(btnSdStart, btnSdCancel)));

            cbAction = Combo(260);
            page.Controls.Add(Card("sd_card_action", Row(cbAction)));

            rbAfter = Radio("sd_after"); rbAt = Radio("sd_at");
            sdH = Num(0, 999, 1, 60); sdM = Num(0, 59, 0, 52); sdS = Num(0, 59, 0, 52);
            atH = Num(0, 23, 23, 52); atM = Num(0, 59, 0, 52);
            foreach (NumericUpDown n in new[] { sdH, sdM, sdS }) n.ValueChanged += delegate { if (!loading) rbAfter.Checked = true; };
            foreach (NumericUpDown n in new[] { atH, atM }) n.ValueChanged += delegate { if (!loading) rbAt.Checked = true; };
            Group(rbAfter, rbAt);

            SmoothFlowPanel quickRow = Row(Lbl("sd_quick"));
            foreach (int minutes in QuickMinutes)
            {
                int m = minutes;
                Button b = SmallBtn(null);
                b.Click += delegate { loading = true; sdH.Value = m / 60; sdM.Value = m % 60; sdS.Value = 0; loading = false; rbAfter.Checked = true; };
                quickButtons.Add(b);
                quickRow.Controls.Add(b);
            }
            page.Controls.Add(Card("sd_card_when",
                Row(rbAfter, sdH, Unit("unit_h"), sdM, Unit("unit_m"), sdS, Unit("unit_s")),
                quickRow,
                Row(rbAt, atH, new Label { Text = ":", AutoSize = true, Margin = new Padding(0, 5, 4, 0) }, atM)));

            chkForce = Chk("sd_force"); chkWarn = Chk("sd_warn");
            page.Controls.Add(Card("aw_card_options", Row(chkWarn), Row(chkForce)));
        }

        private void BuildAwakePage()
        {
            FlowLayoutPanel page = NewPage(PageAwake, "nav_awake", "aw_sub");
            badgeAw = new StatusBadge();
            lblAwBig = new Label { AutoSize = true, Font = Fonts.Header, Margin = new Padding(0, 2, 10, 2) };
            lblAwInfo = new Label { AutoSize = true, Tag = "muted", Margin = new Padding(2, 0, 0, 8) };
            btnAwake = Btn(null, "accent"); btnAwake.Click += delegate { if (awake.Active) StopAwake(); else StartAwake(); };
            page.Controls.Add(Card(null, true, Row(lblAwBig, badgeAw), Row(lblAwInfo), Row(btnAwake)));

            chkDisplay = Chk("aw_display"); chkDisplay.CheckedChanged += delegate { if (awake.Active) awake.Enable(chkDisplay.Checked); };
            chkJiggle = Chk("aw_jiggle");
            rbAwForever = Radio("aw_forever"); rbAwFor = Radio("aw_for");
            nAwMin = Num(1, 10080, 60, 80); nAwMin.ValueChanged += delegate { if (!loading) rbAwFor.Checked = true; };
            Group(rbAwForever, rbAwFor);
            page.Controls.Add(Card("aw_card_options", Row(chkDisplay), Row(chkJiggle), Row(rbAwForever), Row(rbAwFor, nAwMin)));
        }

        private void BuildReminderPage()
        {
            FlowLayoutPanel page = NewPage(PageReminder, "nav_reminder", "rm_sub");
            txtRm = new TextBox { Width = 400, Margin = new Padding(0, 3, 8, 2), BorderStyle = BorderStyle.FixedSingle, MaxLength = 200 };
            nRmMin = Num(1, 10080, 30, 80);
            chkRmRepeat = Chk("rm_repeat"); chkRmRepeat.Margin = new Padding(8, 4, 12, 3);
            chkRmSound = Chk("rm_sound");
            Button add = Btn("rm_add", "accent"); add.Click += delegate { AddReminder(); };
            txtRm.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { AddReminder(); e.SuppressKeyPress = true; } };
            page.Controls.Add(Card("rm_card_new", true, Row(Lbl("rm_message"), txtRm), Row(Lbl("rm_after"), nRmMin, chkRmRepeat, chkRmSound), Row(add)));

            lvRm = new SmoothListView
            {
                View = View.Details, FullRowSelect = true, HideSelection = false, HeaderStyle = ColumnHeaderStyle.Nonclickable,
                BorderStyle = BorderStyle.FixedSingle, Size = new Size(640, 200), Margin = new Padding(0, 2, 0, 4)
            };
            SetupListView(lvRm);
            lvRm.Columns.Add("", 350); lvRm.Columns.Add("", 125); lvRm.Columns.Add("", 125);
            RegisterProportionalColumns(lvRm, new[] { 0.56f, 0.22f, 0.22f }, new[] { 180, 96, 96 });
            Button remove = Btn("rm_remove", null); remove.Click += delegate { RemoveSelectedReminders(); };
            lvRm.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Delete) RemoveSelectedReminders(); };
            page.Controls.Add(Card("rm_card_list", lvRm, Row(remove)));
        }

        private void BuildSetupPage()
        {
            FlowLayoutPanel page = NewPage(PageSetup, "nav_setup_title", "su_sub");
            btnSetup = Btn(null, "accent"); btnSetup.MinimumSize = new Size(170, 40); btnSetup.Font = Fonts.Bold;
            btnSetup.Click += delegate { ToggleSetup(); };
            lblSetupStatus = new Label { AutoSize = true, Margin = new Padding(8, 12, 0, 0), MaximumSize = new Size(500, 0) };
            page.Controls.Add(Card(null, true, Row(btnSetup, lblSetupStatus)));

            lvSetup = new SmoothListView
            {
                View = View.Details, CheckBoxes = true, FullRowSelect = true, HideSelection = false, MultiSelect = true,
                ShowItemToolTips = true, HeaderStyle = ColumnHeaderStyle.Nonclickable,
                BorderStyle = BorderStyle.FixedSingle, Size = new Size(640, 300), Margin = new Padding(0, 2, 0, 4)
            };
            SetupListView(lvSetup);
            lvSetup.Columns.Add("", 200); lvSetup.Columns.Add("", 200); lvSetup.Columns.Add("", 220);
            RegisterProportionalColumns(lvSetup, new[] { 0.34f, 0.30f, 0.36f }, new[] { 140, 120, 140 });
            lvSetup.ItemCheck += delegate(object s, ItemCheckEventArgs e) { if ((setup.IsRunning || checkingWinget) && !setupFilling) e.NewValue = e.CurrentValue; };
            lvSetup.ItemChecked += delegate(object s, ItemCheckedEventArgs e)
            {
                if (setupFilling || e.Item.Index >= setupItems.Count) return;
                setupItems[e.Item.Index].Checked = e.Item.Checked;
                UpdateSetupUi();
            };
            lvSetup.SelectedIndexChanged += delegate { OnSetupSelected(); };
            lvSetup.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Delete && !setup.IsRunning && !checkingWinget) RemoveSetupItems(); };

            Button all = SmallBtn("su_all"); all.Click += delegate { CheckAllSetup(true); };
            Button none = SmallBtn("su_none_btn"); none.Click += delegate { CheckAllSetup(false); };
            Button remove = SmallBtn("seq_remove"); remove.Click += delegate { RemoveSetupItems(); };
            Button save = Btn("su_save", null); save.Click += delegate { SaveSetupList(); };
            Button load = Btn("su_load", null); load.Click += delegate { LoadSetupList(); };
            setupEditors.AddRange(new Control[] { all, none, remove, load });
            page.Controls.Add(Card("su_card_list", lvSetup, Row(all, none, remove, save, load), Muted("su_list_hint")));

            txtSearch = new TextBox { Width = 300, Margin = new Padding(0, 3, 8, 2), BorderStyle = BorderStyle.FixedSingle };
            btnSearch = Btn("su_search", null); btnSearch.Click += delegate { SearchWinget(); };
            txtSearch.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { SearchWinget(); e.SuppressKeyPress = true; } };
            lvSearch = new SmoothListView
            {
                View = View.Details, FullRowSelect = true, HideSelection = false, MultiSelect = true,
                HeaderStyle = ColumnHeaderStyle.Nonclickable, BorderStyle = BorderStyle.FixedSingle,
                Size = new Size(640, 150), Margin = new Padding(0, 2, 0, 4)
            };
            SetupListView(lvSearch);
            lvSearch.Columns.Add("", 250); lvSearch.Columns.Add("", 245); lvSearch.Columns.Add("", 100);
            RegisterProportionalColumns(lvSearch, new[] { 0.42f, 0.40f, 0.18f }, new[] { 150, 140, 76 });
            lvSearch.DoubleClick += delegate { AddWingetFromSearch(); };
            Button addWinget = Btn("su_add_winget", "accent"); addWinget.Click += delegate { AddWingetFromSearch(); };
            Button addFile = Btn("su_add_file", null); addFile.Click += delegate { AddSetupFiles(); };

            txtArgs = new TextBox { Width = 340, Margin = new Padding(0, 3, 8, 2), BorderStyle = BorderStyle.FixedSingle, Enabled = false };
            Button applyArgs = SmallBtn("su_args_apply"); applyArgs.Click += delegate { ApplySetupArgs(); };
            txtArgs.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { ApplySetupArgs(); e.SuppressKeyPress = true; } };
            setupEditors.AddRange(new Control[] { txtSearch, btnSearch, addWinget, addFile, applyArgs });

            page.Controls.Add(Card("su_card_add",
                Row(Lbl("su_search_label"), txtSearch, btnSearch), lvSearch, Row(addWinget, addFile),
                Muted("su_search_hint"), Row(Lbl("su_args"), txtArgs, applyArgs), Muted("su_file_hint")));

            chkUserOnly = Chk("su_user_only"); chkUserOnly.CheckedChanged += delegate { if (!loading) OnUserOnlyChanged(); };
            setupEditors.Add(chkUserOnly);
            page.Controls.Add(Card("aw_card_options", Row(chkUserOnly), Muted("su_user_hint")));

            txtLog = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, WordWrap = false,
                Size = new Size(640, 160), Margin = new Padding(0, 2, 0, 2), BorderStyle = BorderStyle.FixedSingle, Font = Fonts.Mono
            };
            Button clearLog = SmallBtn("seq_clear"); clearLog.Click += delegate { txtLog.Clear(); };
            page.Controls.Add(Card("su_card_log", txtLog, Row(clearLog)));
        }

        private void BuildDropPage()
        {
            FlowLayoutPanel page = NewPage(PageDrop, "nav_drop", "dr_sub");
            page.AllowDrop = true;
            page.DragEnter += delegate(object s, DragEventArgs e) { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            page.DragDrop += OnDropPageFileDrop;

            badgeDrop = new StatusBadge();
            cbDropVisQuick = Combo(250);
            cbDropVisQuick.SelectedIndexChanged += delegate
            {
                if (loading || cbDropVisQuick.SelectedIndex < 0) return;
                loading = true; cbDropVis.SelectedIndex = cbDropVisQuick.SelectedIndex; loading = false;
                ApplyDropSettings(true);
            };
            lblDropStatus = new Label { AutoSize = true, Margin = new Padding(4, 6, 0, 0) };
            pbDrop = new ProgressBar { Height = 8, Width = 640, Style = ProgressBarStyle.Continuous, Visible = false, Margin = new Padding(0, 8, 0, 4) };
            btnDropCancel = SmallBtn("dr_cancel_transfer"); btnDropCancel.Tag = "danger"; btnDropCancel.Visible = false;
            btnDropCancel.Click += delegate { dropServer.CancelCurrentTransfer(); };
            page.Controls.Add(Card(null, true, Row(badgeDrop, Lbl("dr_vis_label"), cbDropVisQuick), Row(lblDropStatus, btnDropCancel), pbDrop, Muted("dr_privacy_note")));

            // Hotspot card
            badgeHotspot = new StatusBadge();
            btnHotspotToggle = Btn("dr_hotspot_start", "accent"); btnHotspotToggle.Click += delegate { ToggleHotspotAsync(); };
            Button btnHotspotWin = Btn("dr_hotspot_settings", null); btnHotspotWin.Click += delegate { DropHotspot.OpenWindowsSettings(); };
            lblHotspotCreds = new Label { AutoSize = true, Margin = new Padding(0, 6, 0, 2), Font = Fonts.Bold };
            picWifiQr = new PictureBox { Size = new Size(164, 164), SizeMode = PictureBoxSizeMode.Zoom, BorderStyle = BorderStyle.FixedSingle, Tag = "qr", Visible = false, Margin = new Padding(0, 6, 16, 4) };
            page.Controls.Add(Card("dr_card_hotspot", Muted("dr_hotspot_desc"), Row(badgeHotspot, btnHotspotToggle, btnHotspotWin),
                Row(picWifiQr, CardInfoColumn(Lbl("dr_hotspot_wifi_qr"), lblHotspotCreds))));

            // Web Drop & QR card
            picWebQr = new PictureBox { Size = new Size(176, 176), SizeMode = PictureBoxSizeMode.Zoom, BorderStyle = BorderStyle.FixedSingle, Tag = "qr", Margin = new Padding(0, 4, 18, 4) };
            cbDropAdapter = Combo(170); cbDropAdapter.SelectedIndexChanged += delegate { if (!loading) UpdateWebDropQr(); };
            lblDropUrl = new Label { AutoSize = true, Font = Fonts.SmallBold, Tag = "accenttext", Margin = new Padding(0, 6, 0, 6), Cursor = Cursors.Hand, MaximumSize = new Size(440, 0) };
            lblDropUrl.Click += delegate { CopyDropUrl(); };
            btnCopyUrl = SmallBtn("dr_copy_url"); btnCopyUrl.Click += delegate { CopyDropUrl(); };
            Button btnRotateKey = SmallBtn("dr_rotate_key"); btnRotateKey.Click += delegate { dropServer.RotateAccessKey(); UpdateWebDropQr(); UpdateDropStatusUi(); };

            SmoothFlowPanel webMeta = new SmoothFlowPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0, 4, 0, 0) };
            webMeta.Controls.Add(Row(Lbl("dr_adapter"), cbDropAdapter));
            webMeta.Controls.Add(lblDropUrl);
            webMeta.Controls.Add(Row(btnCopyUrl, btnRotateKey));

            lvDropShared = new SmoothListView
            {
                View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable,
                BorderStyle = BorderStyle.FixedSingle, Size = new Size(640, 110), Margin = new Padding(0, 4, 0, 4)
            };
            SetupListView(lvDropShared);
            lvDropShared.Columns.Add("", 420); lvDropShared.Columns.Add("", 140);
            RegisterProportionalColumns(lvDropShared, new[] { 0.76f, 0.24f }, new[] { 200, 90 });
            Button btnShareAdd = Btn("dr_share_add", "accent"); btnShareAdd.Click += delegate { AddSharedDropFiles(); };
            Button btnShareClear = SmallBtn("dr_share_clear"); btnShareClear.Click += delegate { ClearSharedDropFiles(); };
            page.Controls.Add(Card("dr_card_web", Muted("dr_web_hint"), Row(picWebQr, webMeta), Lbl("dr_shared_files"), lvDropShared, Row(btnShareAdd, btnShareClear), Muted("dr_drop_hint")));

            // Text / clipboard card
            txtDropText = new TextBox
            {
                Multiline = true, ScrollBars = ScrollBars.Vertical, Size = new Size(640, 74),
                BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 2, 0, 4)
            };
            Button btnShareText = Btn("dr_text_share", "accent"); btnShareText.Click += delegate { dropServer.SetSharedText(txtDropText.Text); AppendDropLog("> Shared text updated"); };
            Button btnPasteText = SmallBtn("dr_text_paste"); btnPasteText.Click += delegate { try { if (Clipboard.ContainsText()) txtDropText.Text = Clipboard.GetText(); } catch { } };
            Button btnSendText = SmallBtn("dr_text_send_peer"); btnSendText.Click += delegate { SendTextToSelectedPeer(); };
            Button btnCopyRecv = SmallBtn("dr_text_copy_last"); btnCopyRecv.Click += delegate { if (!string.IsNullOrEmpty(lastReceivedText)) try { Clipboard.SetText(lastReceivedText); } catch { } };
            page.Controls.Add(Card("dr_card_text", Muted("dr_text_hint"), txtDropText, Row(btnShareText, btnPasteText, btnSendText, btnCopyRecv)));

            // Nearby devices
            lvDropPeers = new SmoothListView
            {
                View = View.Details, FullRowSelect = true, HideSelection = false, MultiSelect = false,
                HeaderStyle = ColumnHeaderStyle.Nonclickable, BorderStyle = BorderStyle.FixedSingle,
                Size = new Size(640, 150), Margin = new Padding(0, 2, 0, 4)
            };
            SetupListView(lvDropPeers);
            lvDropPeers.Columns.Add("", 180); lvDropPeers.Columns.Add("", 160); lvDropPeers.Columns.Add("", 140); lvDropPeers.Columns.Add("", 120);
            RegisterProportionalColumns(lvDropPeers, new[] { 0.30f, 0.28f, 0.22f, 0.20f }, new[] { 120, 110, 100, 90 });
            Button btnScan = SmallBtn("dr_scan"); btnScan.Click += delegate { dropServer.Announce(); AppendDropLog("> Scan requested"); };
            Button btnSendPeer = Btn("dr_send_files", "accent"); btnSendPeer.Click += delegate { SendToSelectedPeer(null); };
            Button btnSendManual = Btn("dr_send_manual", null); btnSendManual.Click += delegate { SendToManualIp(); };
            Button btnTrustPeer = SmallBtn("dr_contact_trust"); btnTrustPeer.Click += delegate { TrustSelectedPeer(); };
            page.Controls.Add(Card("dr_card_nearby", lvDropPeers, Row(btnScan, btnSendPeer, btnSendManual, btnTrustPeer)));

            // Privacy & customization
            txtDropName = new TextBox { Width = 240, BorderStyle = BorderStyle.FixedSingle, MaxLength = 40, Margin = new Padding(0, 3, 8, 2) };
            Button btnApplyName = SmallBtn("dr_apply"); btnApplyName.Click += delegate { ApplyDropSettings(true); };
            cbDropVis = Combo(250);
            cbDropVis.SelectedIndexChanged += delegate
            {
                if (loading || cbDropVis.SelectedIndex < 0) return;
                loading = true; cbDropVisQuick.SelectedIndex = cbDropVis.SelectedIndex; loading = false;
                ApplyDropSettings(true);
            };
            cbDropApprove = Combo(280); cbDropApprove.SelectedIndexChanged += delegate { if (!loading) ApplyDropSettings(false); };
            txtDropPin = new TextBox { Width = 140, BorderStyle = BorderStyle.FixedSingle, MaxLength = 8, UseSystemPasswordChar = true, Margin = new Padding(0, 3, 8, 2) };
            Button btnApplyPin = SmallBtn("dr_apply"); btnApplyPin.Click += delegate { ApplyDropSettings(false); };
            chkDropLan = Chk("dr_lan_discovery"); chkDropLan.CheckedChanged += delegate { if (!loading) ApplyDropSettings(true); };
            txtDropDir = new TextBox { Width = 340, ReadOnly = true, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 3, 8, 2) };
            Button btnBrowseDir = SmallBtn("dr_browse"); btnBrowseDir.Click += delegate { BrowseDropDir(); };
            Button btnOpenDir = SmallBtn("dr_open_folder"); btnOpenDir.Click += delegate { OpenDropDir(); };
            page.Controls.Add(Card("dr_card_privacy",
                Row(Lbl("dr_name"), txtDropName, btnApplyName),
                Row(Lbl("dr_vis_label"), cbDropVis),
                Row(Lbl("dr_approve_label"), cbDropApprove),
                Row(Lbl("dr_pin"), txtDropPin, btnApplyPin), Muted("dr_pin_hint"),
                Row(chkDropLan),
                Row(Lbl("dr_folder"), txtDropDir, btnBrowseDir, btnOpenDir)));

            // Trusted contacts
            lvDropContacts = new SmoothListView
            {
                View = View.Details, FullRowSelect = true, HideSelection = false, HeaderStyle = ColumnHeaderStyle.Nonclickable,
                BorderStyle = BorderStyle.FixedSingle, Size = new Size(640, 140), Margin = new Padding(0, 2, 0, 4)
            };
            SetupListView(lvDropContacts);
            lvDropContacts.Columns.Add("", 260); lvDropContacts.Columns.Add("", 320);
            RegisterProportionalColumns(lvDropContacts, new[] { 0.44f, 0.56f }, new[] { 150, 180 });
            txtDropContactName = new TextBox { Width = 260, BorderStyle = BorderStyle.FixedSingle, MaxLength = 60, Margin = new Padding(0, 3, 8, 2) };
            Button btnAddContact = SmallBtn("dr_contact_add"); btnAddContact.Tag = "accent"; btnAddContact.Click += delegate { AddManualContact(); };
            Button btnRmContact = SmallBtn("dr_contact_remove"); btnRmContact.Click += delegate { RemoveSelectedContacts(); };
            page.Controls.Add(Card("dr_card_contacts", lvDropContacts, Row(Lbl("dr_contact_name"), txtDropContactName, btnAddContact, btnRmContact), Muted("dr_contact_hint")));

            // Activity log
            txtDropLog = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, WordWrap = false,
                Size = new Size(640, 120), Margin = new Padding(0, 2, 0, 2), BorderStyle = BorderStyle.FixedSingle, Font = Fonts.Mono
            };
            if (pendingDropLogs.Count > 0)
            {
                txtDropLog.AppendText(string.Join("\r\n", pendingDropLogs.ToArray()) + "\r\n");
                pendingDropLogs.Clear();
            }
            Button btnClearDropLog = SmallBtn("seq_clear"); btnClearDropLog.Click += delegate { txtDropLog.Clear(); };
            page.Controls.Add(Card("dr_card_activity", txtDropLog, Row(btnClearDropLog)));
        }

        private static SmoothFlowPanel CardInfoColumn(params Control[] controls)
        {
            SmoothFlowPanel p = new SmoothFlowPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0, 14, 0, 0) };
            p.Controls.AddRange(controls);
            return p;
        }

        private void BuildSettingsPage()
        {
            FlowLayoutPanel page = NewPage(PageSettings, "nav_settings", "st_sub");
            cbLang = Combo(180); cbLang.Items.AddRange(Lang.Names);
            cbLang.SelectedIndexChanged += delegate
            {
                if (loading || cbLang.SelectedIndex < 0) return;
                settings.Set("language", Lang.Codes[cbLang.SelectedIndex]);
                Lang.Set(Lang.Codes[cbLang.SelectedIndex]);
            };
            cbTheme = Combo(180); cbTheme.SelectedIndexChanged += delegate { if (!loading) ApplyTheme(cbTheme.SelectedIndex == 0); };
            chkTop = Chk("st_ontop"); chkTop.CheckedChanged += delegate { prefTopMost = chkTop.Checked; TopMost = prefTopMost; };
            chkTray = Chk("st_tray"); chkTray.CheckedChanged += delegate { prefTrayToTray = chkTray.Checked; };
            chkAuto = Chk("st_autostart");
            chkAuto.CheckedChanged += delegate
            {
                if (loading) return;
                try { Installer.SetAutostart(chkAuto.Checked, Installer.IsInstalled ? Installer.InstalledExe : Application.ExecutablePath); }
                catch (Exception ex) { ShowError(ex); }
            };

            cbHkStart = Combo(90); cbHkStart.Items.AddRange(StartHkNames);
            cbHkCapture = Combo(90); cbHkCapture.Items.AddRange(CapHkNames);
            cbHkStart.SelectedIndexChanged += delegate { if (!loading && cbHkStart.SelectedIndex >= 0) { hkStartIdx = cbHkStart.SelectedIndex; ReRegisterHotkeys(); } };
            cbHkCapture.SelectedIndexChanged += delegate { if (!loading && cbHkCapture.SelectedIndex >= 0) { hkCapIdx = cbHkCapture.SelectedIndex; ReRegisterHotkeys(); } };

            Label langLabel = Lbl("st_language"); langLabel.MinimumSize = new Size(76, 0);
            Label themeLabel = Lbl("st_theme"); themeLabel.MinimumSize = new Size(76, 0);
            page.Controls.Add(Card("st_card_general", true,
                Row(langLabel, cbLang), Row(themeLabel, cbTheme),
                Row(Lbl("st_hk_start"), cbHkStart, Lbl("st_hk_capture"), cbHkCapture),
                Row(chkTop), Row(chkTray), Row(chkAuto), Muted("st_hotkeys")));

            chkDesk = Chk("st_desktop");
            btnInstall = Btn(null, "accent"); btnInstall.Click += delegate { DoInstall(); };
            btnUninstall = Btn("st_uninstall", "danger"); btnUninstall.Click += delegate { DoUninstall(); };
            lblInstallState = new Label { AutoSize = true, Tag = "muted", Margin = new Padding(0, 6, 0, 0) };
            Label desc = Muted("st_install_desc"); desc.Margin = new Padding(0, 0, 0, 6);
            page.Controls.Add(Card("st_card_install", desc, Row(chkDesk), Row(btnInstall, btnUninstall), lblInstallState));

            btnElevatedShortcut = Btn("uac_setup_button", "accent"); btnElevatedShortcut.Click += delegate { ElevatedShortcut.Request(); };
            page.Controls.Add(Card("uac_setup_card", Muted("uac_setup_desc"), Row(btnElevatedShortcut)));

            lblAbout = new Label { AutoSize = true, Margin = new Padding(0, 2, 0, 4) };
            lnkGit = new LinkLabel { AutoSize = true, Margin = new Padding(0, 0, 0, 6) };
            lnkGit.LinkClicked += delegate { OpenUrl(AppInfo.RepoUrl); };
            btnCheckUpdate = SmallBtn("st_check_update"); btnCheckUpdate.Click += delegate { CheckForUpdatesAsync(); };
            page.Controls.Add(Card("st_card_about", lblAbout, lnkGit, Row(btnCheckUpdate)));
        }

        // ------------------------------------------------------------------ language & theme

        private void OnLanguageChanged(object sender, EventArgs e)
        {
            bool was = loading;
            loading = true;
            ApplyShellTexts();
            for (int i = 0; i < PageCount; i++) if (pageBuilt[i]) ApplyPageTexts(i, true);
            loading = was;
        }

        private void ApplyShellTexts()
        {
            for (int i = 0; i < navItems.Count; i++) navItems[i].Text = Lang.T(NavKeys[i]);
            if (lblNavFooter != null) lblNavFooter.Text = Lang.T("nav_footer");
            if (trayShow != null) trayShow.Text = Lang.T("tr_show");
            if (trayExit != null) trayExit.Text = Lang.T("tr_exit");
            if (trayClicker != null)
            {
                bool active = clickerState == ClickerState.Waiting || clickerState == ClickerState.Running;
                trayClicker.Text = FormatHotkeyText(active ? "clk_stop" : "clk_start", Lang.T(active ? "clk_stop" : "clk_start"));
            }
        }

        private string FormatHotkeyText(string key, string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            if (key == "clk_start" || key == "clk_stop" || key == "clk_idle" || key == "clk_pick_hint" ||
                key == "seq_hint" || key == "seq_info_empty" || key == "seq_empty" || key == "st_hotkeys")
            {
                return text.Replace("F6", StartHkNames[hkStartIdx]).Replace("F8", CapHkNames[hkCapIdx]);
            }
            return text;
        }

        private void UpdateHotkeyLabels()
        {
            foreach (KeyValuePair<Control, string> kv in texts)
            {
                if (kv.Value == "clk_pick_hint" || kv.Value == "seq_hint" || kv.Value == "st_hotkeys")
                    kv.Key.Text = FormatHotkeyText(kv.Value, Lang.T(kv.Value));
            }
            ApplyShellTexts();
            if (pageBuilt[PageClicker])
            {
                RefreshSequenceList(-1);
                UpdateClickerUi();
            }
        }

        private void ApplyPageTexts(int pageIndex, bool refreshRows)
        {
            foreach (KeyValuePair<Control, string> kv in texts)
                if (pages[pageIndex] != null && IsDescendantOf(kv.Key, pages[pageIndex]))
                    kv.Key.Text = FormatHotkeyText(kv.Value, Lang.T(kv.Value));

            if (pageIndex == PageClicker)
            {
                SetCombo(cbInputMode, "clk_mode_mouse", "clk_mode_key");
                SetCombo(cbButton, "btn_left", "btn_right", "btn_middle");
                SetCombo(cbClickType, "clk_single", "clk_double");
                SetCombo(sqButton, "btn_left", "btn_right", "btn_middle");
                SetCombo(sqType, "clk_single", "clk_double");
                string[] seqCols = { "seq_col_no", "seq_col_x", "seq_col_y", "seq_col_button", "seq_col_type", "seq_col_delay" };
                for (int i = 0; i < seqCols.Length; i++) lvSeq.Columns[i].Text = Lang.T(seqCols[i]);
                if (refreshRows) RefreshSequenceList(-1);
                UpdateSequenceMode();
                UpdateInputModeUi();
                UpdateRate();
                UpdateWindowTargetLabel();
                UpdateClickerUi();
            }
            else if (pageIndex == PageShutdown)
            {
                SetCombo(cbAction, Power.ActionKeys);
                for (int i = 0; i < quickButtons.Count; i++)
                {
                    int m = QuickMinutes[i];
                    quickButtons[i].Text = m < 60 ? m + " " + Lang.T("unit_m") : (m / 60) + " " + Lang.T("unit_h");
                }
                UpdateShutdownView();
            }
            else if (pageIndex == PageAwake) UpdateAwakeView();
            else if (pageIndex == PageReminder)
            {
                lvRm.Columns[0].Text = Lang.T("rm_col_msg");
                lvRm.Columns[1].Text = Lang.T("rm_col_next");
                lvRm.Columns[2].Text = Lang.T("rm_col_repeat");
                RefreshReminderList();
            }
            else if (pageIndex == PageSetup)
            {
                string[] suCols = { "su_col_name", "su_col_source", "su_col_status" };
                for (int i = 0; i < suCols.Length; i++) lvSetup.Columns[i].Text = Lang.T(suCols[i]);
                string[] srCols = { "su_col_name", "su_col_id", "su_col_version" };
                for (int i = 0; i < srCols.Length; i++) lvSearch.Columns[i].Text = Lang.T(srCols[i]);
                if (refreshRows) RefreshSetupList();
            }
            else if (pageIndex == PageDrop)
            {
                SetCombo(cbDropVisQuick, "dr_vis_off", "dr_vis_everyone", "dr_vis_contacts");
                SetCombo(cbDropVis, "dr_vis_off", "dr_vis_everyone", "dr_vis_contacts");
                SetCombo(cbDropApprove, "dr_approve_ask", "dr_approve_contacts", "dr_approve_auto");
                string[] peerCols = { "dr_col_device", "dr_col_model", "dr_col_ip", "dr_col_trust" };
                for (int i = 0; i < peerCols.Length; i++) lvDropPeers.Columns[i].Text = Lang.T(peerCols[i]);
                lvDropShared.Columns[0].Text = Lang.T("dr_shared_files");
                lvDropContacts.Columns[0].Text = Lang.T("dr_contact_name");
                lvDropContacts.Columns[1].Text = Lang.T("dr_col_contact_id");
                RefreshDropContacts();
                RefreshDropShared();
                RefreshDropPeers();
                UpdateDropStatusUi();
                UpdateHotspotUi();
            }
            else if (pageIndex == PageSettings)
            {
                SetCombo(cbTheme, "th_dark", "th_light");
                lblAbout.Text = Lang.F("st_about", AppInfo.Version);
                lnkGit.Text = Lang.T("st_github");
                UpdateInstallView();
            }
            UpdateNavDots();
        }

        private void ApplyTrayTheme()
        {
            if (trayMenu == null || theme == null) return;
            trayMenu.BackColor = theme.Surface;
            trayMenu.ForeColor = theme.Text;
            trayMenu.Renderer = new ToolStripProfessionalRenderer(new ThemeColorTable(theme));
            foreach (ToolStripItem item in trayMenu.Items) item.ForeColor = theme.Text;
        }

        private void ApplyTheme(bool dark)
        {
            Theme old = theme;
            theme = Theme.Get(dark);
            SuspendLayout();
            theme.Apply(this);
            ApplyTrayTheme();
            if (IsHandleCreated) Native.SetDarkTitleBar(Handle, dark);
            if (pageBuilt[PageClicker]) UpdateClickerUi();
            if (pageBuilt[PageAwake]) UpdateAwakeView();
            if (pageBuilt[PageShutdown]) UpdateShutdownView();
            if (pageBuilt[PageDrop]) { UpdateDropStatusUi(); UpdateHotspotUi(); }
            if (warnForm != null && !warnForm.IsDisposed) warnForm.ApplyTheme(theme);
            foreach (ToastForm toast in openToasts.ToArray())
                if (!toast.IsDisposed) toast.ApplyTheme(theme);
            ResumeLayout(true);
            if (old != null) old.Dispose();
            settings.Set("theme", dark ? "dark" : "light");
        }

        private void Repaint(Control c) { if (theme != null && c != null) theme.Apply(c); }

        // ------------------------------------------------------------------ auto clicker

        private void UpdateInputModeUi()
        {
            if (cbInputMode == null) return;
            bool keyMode = cbInputMode.SelectedIndex == 1;
            bool disablePos = keyMode && (rbSequence == null || !rbSequence.Checked);
            cbKey.Enabled = keyMode;
            cbButton.Enabled = !keyMode;
            cbClickType.Enabled = !keyMode;
            if (rbCursor != null) rbCursor.Enabled = !disablePos;
            if (rbFixed != null) rbFixed.Enabled = !disablePos;
            if (rbWindow != null) rbWindow.Enabled = !disablePos;
            if (nX != null) nX.Enabled = !disablePos;
            if (nY != null) nY.Enabled = !disablePos;
            if (btnPick != null) btnPick.Enabled = !disablePos;
            if (btnWindowPick != null) btnWindowPick.Enabled = !disablePos;
        }

        private int IntervalMs()
        {
            return (((int)nH.Value * 60 + (int)nM.Value) * 60 + (int)nS.Value) * 1000 + (int)nMs.Value;
        }

        private void UpdateRate()
        {
            if (lblRate == null) return;
            int interval = IntervalMs();
            if (interval < 1) { lblRate.Text = Lang.T("clk_bad_interval"); return; }
            double rate = 1000.0 / interval;
            string format = rate >= 10 ? "0" : rate >= 1 ? "0.#" : "0.###";
            lblRate.Text = Lang.F("clk_rate", rate.ToString(format, CultureInfo.CurrentCulture));
        }

        private void UpdateWindowTargetLabel()
        {
            if (lblWindowTarget == null) return;
            if (targetWindow != IntPtr.Zero && Native.IsWindow(targetWindow))
                lblWindowTarget.Text = Lang.F("clk_window_selected", string.IsNullOrEmpty(targetWindowTitle) ? "Window" : targetWindowTitle, targetOffsetX, targetOffsetY);
            else
                lblWindowTarget.Text = Lang.T("clk_window_none");
        }

        private void ToggleClicker()
        {
            if (!pageBuilt[PageClicker]) EnsurePageBuilt(PageClicker);
            if (clickerState == ClickerState.Waiting || clickerState == ClickerState.Running || clicker.IsRunning)
            {
                clicker.Stop();
                return;
            }

            bool sequence = rbSequence.Checked;
            bool keyMode = !sequence && cbInputMode.SelectedIndex == 1;
            RepeatMode mode = rbCount.Checked ? RepeatMode.Count : rbDuration.Checked ? RepeatMode.Duration : RepeatMode.Infinite;
            int interval = IntervalMs();
            string error = null;
            if (!sequence && !keyMode && rbWindow.Checked && !Native.IsWindow(targetWindow)) error = "clk_window_invalid";
            else if (sequence)
            {
                long roundMs = 0;
                foreach (ClickStep s in steps) roundMs += s.DelayMs;
                if (steps.Count == 0) error = "seq_empty";
                else if (roundMs < 1 && mode != RepeatMode.Count) error = "seq_zero_delay";
            }
            else if (interval < 1) error = "clk_bad_interval";

            clickerErrorKey = error;
            if (error != null) { SetClickerState(ClickerState.Idle, 0); return; }

            sequenceRun = sequence;
            clickerErrorKey = null;
            ClickerOptions o = new ClickerOptions
            {
                Steps = sequence ? steps : null,
                SendKeyMode = keyMode,
                VirtualKey = AutoKeyVks[Math.Max(0, cbKey.SelectedIndex)],
                UseFixedPosition = rbFixed.Checked,
                UseWindowPosition = rbWindow.Checked && targetWindow != IntPtr.Zero,
                X = (int)nX.Value, Y = (int)nY.Value,
                TargetWindow = targetWindow, WindowOffsetX = targetOffsetX, WindowOffsetY = targetOffsetY,
                Button = (ClickButton)Math.Max(0, cbButton.SelectedIndex),
                DoubleClick = cbClickType.SelectedIndex == 1,
                IntervalMs = interval, JitterMs = (int)nJitter.Value,
                Mode = mode, Count = (int)nCount.Value, DurationSec = (int)nDuration.Value,
                DelaySec = (int)nDelay.Value, OwnWindow = Handle
            };
            SetClickerState(o.DelaySec > 0 ? ClickerState.Waiting : ClickerState.Running, o.DelaySec);
            UpdateNavDots();
            clicker.Start(o);
        }

        private void SetClickerState(ClickerState state, int value) { clickerState = state; clickerValue = value; UpdateClickerUi(); }

        private void UpdateClickerUi()
        {
            if (trayClicker != null)
            {
                bool active0 = clickerState == ClickerState.Waiting || clickerState == ClickerState.Running;
                string key0 = active0 ? "clk_stop" : "clk_start";
                trayClicker.Text = FormatHotkeyText(key0, Lang.T(key0));
            }
            if (btnClicker == null) return;
            bool active = clickerState == ClickerState.Waiting || clickerState == ClickerState.Running;
            string btnKey = active ? "clk_stop" : "clk_start";
            btnClicker.Text = FormatHotkeyText(btnKey, Lang.T(btnKey));
            btnClicker.Tag = active ? "danger" : "accent";
            Repaint(btnClicker);

            badgeClicker.Text = Lang.T(active ? "bdg_active" : clickerErrorKey != null ? "bdg_error" : "bdg_ready");
            badgeClicker.Tone = active ? BadgeTone.Success : clickerErrorKey != null ? BadgeTone.Danger : BadgeTone.Neutral;

            string status;
            switch (clickerState)
            {
                case ClickerState.Waiting: status = Lang.F("clk_waiting", clickerValue); break;
                case ClickerState.Running:
                    int step = clicker.CurrentStep;
                    if (sequenceRun && step >= 0)
                    {
                        status = Lang.F("seq_running", clicker.CurrentRound, step + 1, steps.Count, clickerValue.ToString("N0", CultureInfo.CurrentCulture));
                        MarkActiveStep(step);
                    }
                    else status = Lang.F("clk_running", clickerValue.ToString("N0", CultureInfo.CurrentCulture));
                    break;
                case ClickerState.Done: status = Lang.F("clk_done", clickerValue.ToString("N0", CultureInfo.CurrentCulture)); break;
                default:
                    if (clickerErrorKey != null) status = FormatHotkeyText(clickerErrorKey, Lang.T(clickerErrorKey));
                    else if (failedHotkeys.Count > 0) status = Lang.F("clk_hotkey_fail", string.Join(", ", failedHotkeys.ToArray()));
                    else status = FormatHotkeyText("clk_idle", Lang.T("clk_idle"));
                    break;
            }
            lblClickerStatus.Text = status;
        }

        private void RestorePickButtonText(Button button)
        {
            if (button != null) button.Text = Lang.T(button == btnWindowPick ? "clk_window_pick" : "clk_pick");
        }

        private void StartPick(Button source)
        {
            if (pickButton != null && pickButton != source) RestorePickButtonText(pickButton);
            pickButton = source;
            pickingWindowTarget = source == btnWindowPick;
            pickLeft = 3;
            source.Text = Lang.F("clk_picking", pickLeft);
            pickTimer.Stop(); pickTimer.Start();
        }

        private void OnPickTick(object sender, EventArgs e)
        {
            pickLeft--;
            if (pickLeft > 0) { pickButton.Text = Lang.F("clk_picking", pickLeft); return; }
            pickTimer.Stop();
            RestorePickButtonText(pickButton);
            Native.POINT p;
            if (!Native.GetCursorPos(out p)) return;
            if (pickButton == sqPick) { sqX.Value = Clamp(sqX, p.X); sqY.Value = Clamp(sqY, p.Y); SystemSounds.Asterisk.Play(); }
            else if (pickingWindowTarget) CaptureWindowTarget(p);
            else CaptureCursor();
        }

        private void CaptureWindowTarget(Native.POINT point)
        {
            targetWindow = IntPtr.Zero; targetWindowTitle = "";
            IntPtr root = Native.GetAncestor(Native.WindowFromPoint(point), Native.GA_ROOT);
            Native.RECT rect;
            if (root == IntPtr.Zero || root == Handle || !Native.GetWindowRect(root, out rect))
            {
                clickerErrorKey = "clk_window_invalid"; UpdateWindowTargetLabel(); UpdateClickerUi(); return;
            }
            targetWindow = root; targetWindowTitle = Native.GetWindowTitle(root);
            targetOffsetX = point.X - rect.Left; targetOffsetY = point.Y - rect.Top;
            rbWindow.Checked = true; clickerErrorKey = null;
            SystemSounds.Asterisk.Play(); UpdateWindowTargetLabel(); UpdateClickerUi();
        }

        private void CaptureCursor()
        {
            if (!pageBuilt[PageClicker]) EnsurePageBuilt(PageClicker);
            Native.POINT p;
            if (!Native.GetCursorPos(out p)) return;
            if (rbSequence.Checked) { sqX.Value = Clamp(sqX, p.X); sqY.Value = Clamp(sqY, p.Y); AddStep(); SystemSounds.Asterisk.Play(); return; }
            loading = true; nX.Value = Clamp(nX, p.X); nY.Value = Clamp(nY, p.Y); loading = false;
            rbFixed.Checked = true; SystemSounds.Asterisk.Play();
        }

        // ------------------------------------------------------------------ click sequence

        private void UpdateSequenceMode()
        {
            if (cardSeq == null || cardClick == null) return;
            bool seq = rbSequence.Checked;
            cardSeq.Visible = seq; cardClick.Visible = !seq;
            rbCount.Text = Lang.T(seq ? "seq_rep_rounds" : "clk_rep_count");
            UpdateInputModeUi();
        }

        private ClickStep StepFromEditor()
        {
            return new ClickStep { X = (int)sqX.Value, Y = (int)sqY.Value, Button = (ClickButton)Math.Max(0, sqButton.SelectedIndex), DoubleClick = sqType.SelectedIndex == 1, DelayMs = (int)sqDelay.Value };
        }

        private int SelectedStep() { return lvSeq.SelectedIndices.Count > 0 ? lvSeq.SelectedIndices[0] : -1; }

        private void RefreshSequenceList(int select)
        {
            if (lvSeq == null) return;
            string[] buttons = { Lang.T("btn_left"), Lang.T("btn_right"), Lang.T("btn_middle") };
            if (select < 0) select = SelectedStep();
            lvSeq.BeginUpdate(); lvSeq.Items.Clear();
            long roundMs = 0;
            for (int i = 0; i < steps.Count; i++)
            {
                ClickStep s = steps[i]; roundMs += s.DelayMs;
                lvSeq.Items.Add(new ListViewItem(new[] { (i + 1).ToString(CultureInfo.CurrentCulture), s.X.ToString(CultureInfo.CurrentCulture), s.Y.ToString(CultureInfo.CurrentCulture), buttons[(int)s.Button], Lang.T(s.DoubleClick ? "clk_double" : "clk_single"), s.DelayMs.ToString("N0", CultureInfo.CurrentCulture) + " " + Lang.T("unit_ms") }));
            }
            if (select >= 0 && select < steps.Count) SelectStepRow(select);
            lvSeq.EndUpdate();
            string info = steps.Count == 0 ? FormatHotkeyText("seq_info_empty", Lang.T("seq_info_empty")) : Lang.F("seq_info", steps.Count, FormatDuration(roundMs));
            if (seqFile != null) info += " · " + Path.GetFileName(seqFile);
            lblSeqInfo.Text = info;
        }

        private static string FormatDuration(long ms)
        {
            if (ms < 1000) return ms.ToString(CultureInfo.CurrentCulture) + " " + Lang.T("unit_ms");
            TimeSpan t = TimeSpan.FromMilliseconds(ms);
            return t.TotalMinutes < 1 ? t.TotalSeconds.ToString("0.#", CultureInfo.CurrentCulture) + " " + Lang.T("unit_s") : FormatSpan(t);
        }

        private void OnSequenceSelected()
        {
            int i = SelectedStep();
            if (loading || i < 0 || i >= steps.Count) return;
            ClickStep s = steps[i];
            sqX.Value = Clamp(sqX, s.X); sqY.Value = Clamp(sqY, s.Y);
            sqButton.SelectedIndex = (int)s.Button; sqType.SelectedIndex = s.DoubleClick ? 1 : 0;
            sqDelay.Value = Clamp(sqDelay, s.DelayMs);
        }

        private void MarkActiveStep(int index) { if (lvSeq != null && index >= 0 && index < lvSeq.Items.Count && SelectedStep() != index) SelectStepRow(index); }
        private void SelectStepRow(int index) { bool was = loading; loading = true; lvSeq.Items[index].Selected = true; lvSeq.Items[index].Focused = true; loading = was; lvSeq.EnsureVisible(index); }
        private void AddStep() { steps.Add(StepFromEditor()); RefreshSequenceList(steps.Count - 1); }
        private void UpdateStep() { int i = SelectedStep(); if (i >= 0) { steps[i] = StepFromEditor(); RefreshSequenceList(i); } }
        private void RemoveStep() { int i = SelectedStep(); if (i >= 0) { steps.RemoveAt(i); RefreshSequenceList(Math.Min(i, steps.Count - 1)); } }

        private void MoveStep(int dir)
        {
            int i = SelectedStep(); int j = i + dir;
            if (i < 0 || j < 0 || j >= steps.Count) return;
            ClickStep tmp = steps[i]; steps[i] = steps[j]; steps[j] = tmp; RefreshSequenceList(j);
        }

        private void ClearSteps()
        {
            if (steps.Count == 0 || MessageBox.Show(this, Lang.T("seq_clear_confirm"), AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            steps.Clear(); seqFile = null; RefreshSequenceList(-1);
        }

        private const string SeqFilter = "JSON (*.json)|*.json|*.*|*.*";

        private void SaveSequenceFile()
        {
            if (steps.Count == 0) { MessageBox.Show(this, FormatHotkeyText("seq_empty", Lang.T("seq_empty")), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            string initDir = !string.IsNullOrEmpty(seqFile) ? Path.GetDirectoryName(seqFile) : null;
            using (SaveFileDialog d = new SaveFileDialog { Title = Lang.T("seq_save_title"), Filter = SeqFilter, DefaultExt = "json", AddExtension = true, FileName = seqFile != null ? Path.GetFileName(seqFile) : "clicks.json" })
            {
                if (!string.IsNullOrEmpty(initDir) && Directory.Exists(initDir)) d.InitialDirectory = initDir;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { Sequence.SaveFile(d.FileName, steps); } catch (Exception ex) { ShowError(ex); return; }
                seqFile = d.FileName; RefreshSequenceList(-1);
            }
        }

        private void LoadSequenceFile()
        {
            string initDir = !string.IsNullOrEmpty(seqFile) ? Path.GetDirectoryName(seqFile) : null;
            using (OpenFileDialog d = new OpenFileDialog { Title = Lang.T("seq_load_title"), Filter = SeqFilter })
            {
                if (!string.IsNullOrEmpty(initDir) && Directory.Exists(initDir)) d.InitialDirectory = initDir;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                List<ClickStep> loaded;
                try { loaded = Sequence.LoadFile(d.FileName); }
                catch (Exception ex) { MessageBox.Show(this, Lang.F("seq_load_fail", ex.Message), Lang.T("err"), MessageBoxButtons.OK, MessageBoxIcon.Error); return; }
                steps.Clear(); steps.AddRange(loaded); seqFile = d.FileName;
                rbSequence.Checked = true; RefreshSequenceList(steps.Count > 0 ? 0 : -1); OnSequenceSelected();
            }
        }

        private void UpdateLivePosition()
        {
            if (!Visible || WindowState == FormWindowState.Minimized || pages[PageClicker] == null || !pages[PageClicker].Visible) return;
            Native.POINT p;
            if (Native.GetCursorPos(out p)) lblLivePos.Text = Lang.F("clk_live", p.X, p.Y);
        }

        // ------------------------------------------------------------------ shutdown timer

        private static string FormatSpan(TimeSpan t) { if (t < TimeSpan.Zero) t = TimeSpan.Zero; return string.Format("{0:00}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds); }
        private string ActionName(PowerAction a) { return Lang.T(Power.ActionKeys[(int)a]); }

        private void StartShutdownTimer()
        {
            DateTime due;
            if (rbAt.Checked) { due = DateTime.Today.AddHours((int)atH.Value).AddMinutes((int)atM.Value); if (due <= DateTime.Now) due = due.AddDays(1); }
            else
            {
                TimeSpan span = new TimeSpan((int)sdH.Value, (int)sdM.Value, (int)sdS.Value);
                if (span.TotalSeconds < 1) { MessageBox.Show(this, Lang.T("sd_zero"), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                due = DateTime.Now + span;
            }
            sdDue = due; sdAction = (PowerAction)Math.Max(0, cbAction.SelectedIndex); sdForce = chkForce.Checked; warnShown = false;
            SyncSecondTimer(); UpdateShutdownView(); UpdateNavDots(); SaveSettings();
        }

        private void CancelShutdownTimer() { sdDue = null; CloseWarning(); SyncSecondTimer(); UpdateShutdownView(); UpdateNavDots(); }

        private void FireShutdown()
        {
            PowerAction action = sdAction; bool force = sdForce; sdDue = null; CloseWarning(); SyncSecondTimer(); UpdateShutdownView(); UpdateNavDots(); SaveSettings();
            try { Power.Execute(action, force); } catch (Exception ex) { ShowError(ex); }
        }

        private void UpdateShutdownView()
        {
            if (lblSdBig == null || tray == null) return;
            if (sdDue.HasValue)
            {
                DateTime due = sdDue.Value;
                lblSdBig.Text = FormatSpan(due - DateTime.Now);
                string when = due.ToString(due.Date == DateTime.Today ? "HH:mm:ss" : "dd.MM HH:mm", CultureInfo.CurrentCulture);
                lblSdInfo.Text = Lang.F("sd_scheduled", ActionName(sdAction), when);
                string tip = AppInfo.Name + " · " + lblSdInfo.Text;
                tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
                badgeSd.Text = Lang.T("bdg_armed"); badgeSd.Tone = BadgeTone.Warning;
            }
            else
            {
                lblSdBig.Text = "00:00:00"; lblSdInfo.Text = Lang.T("sd_idle"); tray.Text = AppInfo.Name;
                badgeSd.Text = Lang.T("bdg_idle"); badgeSd.Tone = BadgeTone.Neutral;
            }
            btnSdStart.Visible = !sdDue.HasValue; btnSdCancel.Visible = sdDue.HasValue;
        }

        private void ShowWarning(int secondsLeft)
        {
            if (warnForm == null && !warnShown)
            {
                warnShown = true;
                warnForm = new WarningForm(theme, appIcon);
                warnForm.CancelClicked += delegate { CancelShutdownTimer(); };
                warnForm.NowClicked += delegate { FireShutdown(); };
                warnForm.FormClosed += delegate { warnForm = null; };
                warnForm.ShowState(ActionName(sdAction), secondsLeft);
                warnForm.Show();
                SystemSounds.Exclamation.Play();
            }
            else if (warnForm != null) warnForm.ShowState(ActionName(sdAction), secondsLeft);
        }

        private void CloseWarning() { if (warnForm != null) { WarningForm f = warnForm; warnForm = null; f.Close(); } }

        // ------------------------------------------------------------------ keep awake

        private void StartAwake()
        {
            awake.Enable(chkDisplay.Checked);
            awUntil = rbAwFor.Checked ? DateTime.Now.AddMinutes((int)nAwMin.Value) : (DateTime?)null;
            jiggleTick = 0; SyncSecondTimer(); UpdateAwakeView(); UpdateNavDots();
        }

        private void StopAwake() { awake.Disable(); awUntil = null; SyncSecondTimer(); UpdateAwakeView(); UpdateNavDots(); }

        private void UpdateAwakeView()
        {
            if (lblAwBig == null) return;
            lblAwBig.Text = Lang.T(awake.Active ? "aw_on" : "aw_off");
            lblAwBig.Tag = awake.Active ? "successtext" : null;
            Repaint(lblAwBig);
            badgeAw.Text = Lang.T(awake.Active ? "bdg_on" : "bdg_off");
            badgeAw.Tone = awake.Active ? BadgeTone.Success : BadgeTone.Neutral;
            lblAwInfo.Text = awake.Active ? (awUntil.HasValue ? Lang.F("aw_until", awUntil.Value.ToString("HH:mm", CultureInfo.CurrentCulture)) : Lang.T("aw_forever")) : "";
            btnAwake.Text = Lang.T(awake.Active ? "aw_disable" : "aw_enable");
            btnAwake.Tag = awake.Active ? "danger" : "accent";
            Repaint(btnAwake);
        }

        // ------------------------------------------------------------------ reminders (persistent)

        private void AddReminder()
        {
            string message = txtRm.Text.Trim();
            if (message.Length == 0) message = Lang.T("rm_default");
            reminders.Add(new Reminder { Message = message, Minutes = (int)nRmMin.Value, Repeat = chkRmRepeat.Checked, Sound = chkRmSound.Checked, Next = DateTime.Now.AddMinutes((int)nRmMin.Value) });
            txtRm.Clear();
            ReminderStore.Save(reminders);
            SyncSecondTimer(); RefreshReminderList(); UpdateNavDots();
        }

        private void RemoveSelectedReminders()
        {
            foreach (ListViewItem item in lvRm.SelectedItems) reminders.Remove((Reminder)item.Tag);
            ReminderStore.Save(reminders);
            SyncSecondTimer(); RefreshReminderList(); UpdateNavDots();
        }

        private void CheckReminders()
        {
            DateTime now = DateTime.Now;
            bool changed = false;
            for (int i = reminders.Count - 1; i >= 0; i--)
            {
                Reminder r = reminders[i];
                if (now < r.Next) continue;
                ToastForm toast = new ToastForm(theme, Lang.T("rm_title"), r.Message);
                openToasts.Add(toast);
                toast.FormClosed += delegate { openToasts.Remove(toast); };
                toast.Show();
                if (r.Sound) SystemSounds.Asterisk.Play();
                if (r.Repeat) r.Next = now.AddMinutes(r.Minutes);
                else reminders.RemoveAt(i);
                changed = true;
            }
            if (changed) { ReminderStore.Save(reminders); SyncSecondTimer(); RefreshReminderList(); UpdateNavDots(); }
        }

        private void RefreshReminderList()
        {
            if (lvRm == null) return;
            lvRm.BeginUpdate(); lvRm.Items.Clear();
            foreach (Reminder r in reminders)
            {
                ListViewItem item = new ListViewItem(r.Message);
                item.SubItems.Add(r.Next.ToString("HH:mm:ss", CultureInfo.CurrentCulture));
                item.SubItems.Add(r.Repeat ? Lang.F("rm_every", r.Minutes) : Lang.T("rm_once"));
                item.Tag = r;
                lvRm.Items.Add(item);
            }
            lvRm.EndUpdate();
        }

        // ------------------------------------------------------------------ bulk install

        private string SetupStatusText(SetupItem it)
        {
            if (it.Status == SetupStatus.None) return "";
            string text = Lang.T("su_st_" + it.Status.ToString().ToLowerInvariant());
            return string.IsNullOrEmpty(it.Detail) ? text : text + " · " + it.Detail;
        }

        private void RefreshSetupList()
        {
            if (lvSetup == null) return;
            setupFilling = true; lvSetup.BeginUpdate(); lvSetup.Items.Clear();
            foreach (SetupItem it in setupItems)
            {
                ListViewItem row = new ListViewItem(new[] { it.Name, it.Source, SetupStatusText(it) });
                row.Checked = it.Checked; row.ToolTipText = it.IsFile ? it.FilePath + "  " + it.Args : it.WingetId;
                lvSetup.Items.Add(row);
            }
            lvSetup.EndUpdate(); setupFilling = false; UpdateSetupUi();
        }

        private void UpdateSetupRow(SetupItem it)
        {
            if (lvSetup == null) return;
            int i = setupItems.IndexOf(it);
            if (i >= 0 && i < lvSetup.Items.Count) { lvSetup.Items[i].SubItems[2].Text = SetupStatusText(it); if (it.Status == SetupStatus.Running) lvSetup.EnsureVisible(i); }
        }

        private void UpdateSetupUi()
        {
            if (btnSetup == null || lblSetupStatus == null) return;
            bool running = setup.IsRunning; bool busy = running || checkingWinget;
            btnSetup.Text = Lang.T(checkingWinget ? "su_checking_winget" : running ? "su_stop" : "su_start");
            btnSetup.Enabled = !checkingWinget || running;
            btnSetup.Tag = running ? "danger" : "accent"; Repaint(btnSetup);
            foreach (Control c in setupEditors) c.Enabled = !busy;
            lvSetup.Enabled = !checkingWinget; lvSearch.Enabled = !checkingWinget;
            txtArgs.Enabled = !busy && SelectedSetupFile() != null;

            int checkedCount = 0, total = 0, finished = 0, ok = 0, already = 0, failed = 0;
            SetupItem current = null;
            foreach (SetupItem it in setupItems)
            {
                if (it.Checked) checkedCount++;
                if (it.Status == SetupStatus.None) continue;
                total++;
                if (it.Status == SetupStatus.Running) current = it; else if (it.Status != SetupStatus.Waiting) finished++;
                if (it.Status == SetupStatus.Installed || it.Status == SetupStatus.InstalledRestart) ok++;
                else if (it.Status == SetupStatus.AlreadyInstalled) already++;
                else if (it.Status != SetupStatus.Running && it.Status != SetupStatus.Waiting) failed++;
            }
            if (checkingWinget) lblSetupStatus.Text = Lang.T("su_checking_winget");
            else if (running) { string name = current != null ? current.Name : ""; lblSetupStatus.Text = setup.StopRequested ? Lang.F("su_stopping", name) : Lang.F("su_running", finished + 1, total, name); }
            else if (setupRan && total > 0) lblSetupStatus.Text = Lang.F("su_summary", ok, already, failed);
            else lblSetupStatus.Text = Lang.F("su_idle", checkedCount);
        }

        private void ToggleSetup()
        {
            if (checkingWinget) return;
            if (setup.IsRunning) { setup.Stop(); UpdateSetupUi(); return; }
            List<SetupItem> queue = setupItems.FindAll(delegate(SetupItem it) { return it.Checked; });
            if (queue.Count == 0) { MessageBox.Show(this, Lang.T("su_nothing"), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            if (queue.Exists(delegate(SetupItem it) { return !it.IsFile; }))
            {
                checkingWinget = true; Cursor = Cursors.WaitCursor; UpdateSetupUi();
                ThreadPool.QueueUserWorkItem(delegate
                {
                    bool available = SetupRunner.WingetAvailable();
                    Ui(delegate
                    {
                        checkingWinget = false; Cursor = Cursors.Default; UpdateSetupUi();
                        if (!available)
                        {
                            if (MessageBox.Show(this, Lang.T("su_no_winget"), AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                                OpenUrl("ms-windows-store://pdp/?productid=9NBLGGH4NNS1");
                            return;
                        }
                        StartSetup(queue);
                    });
                });
                return;
            }
            StartSetup(queue);
        }

        private void StartSetup(List<SetupItem> queue)
        {
            foreach (SetupItem it in setupItems) { it.Status = SetupStatus.None; it.Detail = null; }
            setupRan = true;
            AppendSetupLog("=== " + DateTime.Now.ToString("g", CultureInfo.CurrentCulture) + " · " + Lang.F("su_log_start", queue.Count));
            setup.Start(queue, chkUserOnly.Checked); UpdateNavDots(); RefreshSetupList();
        }

        private void AppendSetupLog(string line) { if (txtLog == null) return; if (txtLog.TextLength > 300000) txtLog.Text = txtLog.Text.Substring(150000); txtLog.AppendText(line + "\r\n"); }
        private SetupItem SelectedSetupFile() { if (lvSetup.SelectedIndices.Count != 1) return null; int i = lvSetup.SelectedIndices[0]; return i < setupItems.Count && setupItems[i].IsFile ? setupItems[i] : null; }
        private void OnSetupSelected() { SetupItem it = SelectedSetupFile(); txtArgs.Text = it != null ? it.Args ?? "" : ""; txtArgs.Enabled = it != null && !setup.IsRunning; }
        private void ApplySetupArgs() { SetupItem it = SelectedSetupFile(); if (it == null) return; it.Args = txtArgs.Text.Trim(); lvSetup.Items[setupItems.IndexOf(it)].ToolTipText = it.FilePath + "  " + it.Args; }
        private void CheckAllSetup(bool value) { foreach (SetupItem it in setupItems) it.Checked = value; RefreshSetupList(); }

        private void RemoveSetupItems()
        {
            List<SetupItem> remove = new List<SetupItem>();
            foreach (int i in lvSetup.SelectedIndices) if (i < setupItems.Count) remove.Add(setupItems[i]);
            foreach (SetupItem it in remove) { if (it.Builtin) it.Checked = false; else setupItems.Remove(it); }
            RefreshSetupList();
        }

        private void AddSetupItem(SetupItem item)
        {
            SetupList.Merge(setupItems, new[] { item }); RefreshSetupList();
            int i = setupItems.FindIndex(delegate(SetupItem t) { return item.IsFile ? t.IsFile && string.Equals(t.FilePath, item.FilePath, StringComparison.OrdinalIgnoreCase) : !t.IsFile && string.Equals(t.WingetId, item.WingetId, StringComparison.OrdinalIgnoreCase); });
            if (i >= 0) { lvSetup.SelectedIndices.Clear(); lvSetup.Items[i].Selected = true; lvSetup.EnsureVisible(i); }
        }

        private void SearchWinget()
        {
            string query = txtSearch.Text.Trim();
            if (query.Length < 2 || !btnSearch.Enabled) return;
            btnSearch.Enabled = false; btnSearch.Text = Lang.T("su_searching"); lvSearch.Items.Clear();
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<WingetHit> hits = null; string error = null;
                try { hits = SetupRunner.Search(query); }
                catch (System.ComponentModel.Win32Exception) { error = Lang.T("su_no_winget_short"); }
                catch (InvalidOperationException ex) { error = ex.Message; }
                Ui(delegate
                {
                    btnSearch.Text = Lang.T("su_search"); btnSearch.Enabled = !setup.IsRunning;
                    if (error != null) { MessageBox.Show(this, error, Lang.T("err"), MessageBoxButtons.OK, MessageBoxIcon.Error); return; }
                    lvSearch.BeginUpdate();
                    foreach (WingetHit h in hits) lvSearch.Items.Add(new ListViewItem(new[] { h.Name, h.Id, h.Version }));
                    if (hits.Count == 0) lvSearch.Items.Add(new ListViewItem(new[] { Lang.T("su_no_results"), "", "" }));
                    lvSearch.EndUpdate();
                });
            });
        }

        private void AddWingetFromSearch()
        {
            bool added = false;
            foreach (ListViewItem row in lvSearch.SelectedItems)
            {
                string id = row.SubItems[1].Text;
                if (id.Length == 0) continue;
                AddSetupItem(new SetupItem { Name = row.SubItems[0].Text, WingetId = id, Checked = true }); added = true;
            }
            string typed = txtSearch.Text.Trim();
            if (!added && typed.IndexOf('.') > 0 && typed.IndexOf(' ') < 0)
                AddSetupItem(new SetupItem { Name = typed, WingetId = typed, Checked = true });
        }

        private const string InstallerFilter = "Installers (*.exe;*.msi;*.msix;*.msixbundle;*.appx;*.appxbundle)|*.exe;*.msi;*.msix;*.msixbundle;*.appx;*.appxbundle";

        private void AddSetupFiles()
        {
            using (OpenFileDialog d = new OpenFileDialog { Title = Lang.T("su_add_file_title"), Filter = InstallerFilter, Multiselect = true })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string[] paths = (string[])d.FileNames.Clone(); bool userOnly = chkUserOnly.Checked;
                Cursor = Cursors.WaitCursor;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    List<SetupItem> selectedFiles = new List<SetupItem>();
                    foreach (string path in paths) selectedFiles.Add(SetupCatalog.FromFile(path, userOnly));
                    Ui(delegate
                    {
                        Cursor = Cursors.Default; SetupList.Merge(setupItems, selectedFiles); RefreshSetupList();
                        OnSetupSelected(); lblSetupStatus.Text = Lang.F("su_files_queued", paths.Length);
                    });
                });
            }
        }

        private void OnUserOnlyChanged()
        {
            bool now = chkUserOnly.Checked;
            foreach (SetupItem it in setupItems)
                if (it.IsFile && it.Args == SetupCatalog.DetectArgs(it.FilePath, !now))
                    it.Args = SetupCatalog.DetectArgs(it.FilePath, now);
            OnSetupSelected();
        }

        private void SaveSetupList()
        {
            using (SaveFileDialog d = new SaveFileDialog { Title = Lang.T("su_save_title"), Filter = SeqFilter, DefaultExt = "json", AddExtension = true, FileName = Lang.T("su_default_file") })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { File.WriteAllText(d.FileName, SetupList.ToJson(setupItems, true), new UTF8Encoding(false)); } catch (Exception ex) { ShowError(ex); }
            }
        }

        private void LoadSetupList()
        {
            using (OpenFileDialog d = new OpenFileDialog { Title = Lang.T("su_load_title"), Filter = SeqFilter })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    List<SetupItem> loaded = SetupList.FromJson(File.ReadAllText(d.FileName, Encoding.UTF8));
                    List<string> localPaths = new List<string>();
                    foreach (SetupItem it in loaded) if (it.IsFile) localPaths.Add(it.FilePath + " " + (it.Args ?? ""));
                    if (localPaths.Count > 0)
                    {
                        DialogResult ok = MessageBox.Show(this,
                            Lang.F("su_import_files_warn", localPaths.Count, string.Join("\n", localPaths.ToArray())),
                            AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                        if (ok != DialogResult.Yes) return;
                    }
                    foreach (SetupItem it in setupItems) it.Checked = false;
                    SetupList.Merge(setupItems, loaded);
                }
                catch (Exception ex) { MessageBox.Show(this, Lang.F("seq_load_fail", ex.Message), Lang.T("err"), MessageBoxButtons.OK, MessageBoxIcon.Error); return; }
                RefreshSetupList();
            }
        }

        // ------------------------------------------------------------------ local file drop

        private DropConfig BuildDropConfig()
        {
            string name = txtDropName != null ? txtDropName.Text.Trim() : settings.Get("dr_name", Environment.MachineName);
            if (name.Length == 0) name = Environment.MachineName;
            int vis = cbDropVis != null && cbDropVis.SelectedIndex >= 0 ? cbDropVis.SelectedIndex : settings.GetInt("dr_vis", 1);
            int app = cbDropApprove != null && cbDropApprove.SelectedIndex >= 0 ? cbDropApprove.SelectedIndex : settings.GetInt("dr_approve", 0);
            string pin = txtDropPin != null ? txtDropPin.Text.Trim() : settings.GetSecret("dr_pin", "");
            string dir = txtDropDir != null ? txtDropDir.Text.Trim() : settings.Get("dr_dir", DropUtil.DefaultDownloadDir());
            if (dir.Length == 0) dir = DropUtil.DefaultDownloadDir();
            bool lan = chkDropLan != null ? chkDropLan.Checked : settings.GetBool("dr_lan", true);
            return new DropConfig
            {
                DeviceName = name, Visibility = (DropVisibility)Math.Max(0, Math.Min(2, vis)),
                Approval = (DropApproval)Math.Max(0, Math.Min(2, app)), Pin = pin,
                SaveDir = dir, EnableLanDiscovery = lan, Contacts = new List<DropContact>(dropContacts)
            };
        }

        private void ApplyDropSettings(bool announce)
        {
            DropConfig cfg = BuildDropConfig();
            dropServer.UpdateConfig(cfg);
            if (cfg.Visibility != DropVisibility.Off && !dropServer.IsRunning)
                ThreadPool.QueueUserWorkItem(delegate { StartDropServerAsync(); });
            else if (cfg.Visibility == DropVisibility.Off && dropServer.IsRunning)
                dropServer.Stop();
            else if (announce && dropServer.IsRunning)
                dropServer.Announce();
            UpdateDropStatusUi(); UpdateNavDots(); RefreshDropPeers();
        }

        private void StartDropServerAsync()
        {
            dropStartError = null;
            try
            {
                dropServer.Start(DropServer.DefaultPort);
                Ui(delegate { dropStartError = null; RefreshDropAdapters(); UpdateDropStatusUi(); UpdateNavDots(); AppendDropLog("> " + GetCurrentDropUrl()); });
            }
            catch (Exception ex) { Ui(delegate { dropStartError = Lang.F("dr_err_port", ex.Message); UpdateDropStatusUi(); AppendDropLog("! " + dropStartError); }); }
        }

        private string GetCurrentDropUrl()
        {
            string ip = (cbDropAdapter != null && cbDropAdapter.SelectedItem != null) ? cbDropAdapter.SelectedItem.ToString() : DropServer.GetLanIps()[0];
            int port = dropServer.IsRunning ? dropServer.Port : DropServer.DefaultPort;
            return "http://" + ip + ":" + port + "/?k=" + dropServer.AccessKey;
        }

        private void RefreshDropAdapters()
        {
            if (cbDropAdapter == null) return;
            string prev = cbDropAdapter.SelectedItem as string;
            List<string> ips = DropServer.GetLanIps();
            bool was = loading; loading = true;
            cbDropAdapter.BeginUpdate(); cbDropAdapter.Items.Clear();
            foreach (string ip in ips) cbDropAdapter.Items.Add(ip);
            int idx = prev != null ? ips.IndexOf(prev) : 0;
            cbDropAdapter.SelectedIndex = idx >= 0 ? idx : 0;
            cbDropAdapter.EndUpdate(); loading = was;
            UpdateWebDropQr();
        }

        private void UpdateWebDropQr()
        {
            if (picWebQr == null || lblDropUrl == null) return;
            string url = GetCurrentDropUrl();
            lblDropUrl.Text = url;
            try
            {
                Image old = picWebQr.Image;
                picWebQr.Image = QrCode.Render(url, 176, Color.FromArgb(15, 23, 42), Color.White);
                if (old != null) old.Dispose();
            }
            catch (ArgumentException) { }
        }

        private void UpdateDropStatusUi()
        {
            if (badgeDrop == null || lblDropStatus == null) return;
            DropConfig cfg = BuildDropConfig();
            if (cfg.Visibility == DropVisibility.Off)
            {
                badgeDrop.Text = Lang.T("dr_vis_off"); badgeDrop.Tone = BadgeTone.Neutral;
                lblDropStatus.Text = Lang.T("dr_status_off");
            }
            else if (dropServer.IsRunning)
            {
                badgeDrop.Text = cfg.Visibility == DropVisibility.ContactsOnly ? Lang.T("dr_vis_contacts") : Lang.T("dr_vis_everyone");
                badgeDrop.Tone = cfg.Visibility == DropVisibility.ContactsOnly ? BadgeTone.Warning : BadgeTone.Success;
                if (!dropSending) lblDropStatus.Text = Lang.F("dr_status_ready", GetCurrentDropUrl());
            }
            else if (!string.IsNullOrEmpty(dropStartError))
            {
                badgeDrop.Text = Lang.T("bdg_error"); badgeDrop.Tone = BadgeTone.Danger;
                lblDropStatus.Text = dropStartError;
            }
            else
            {
                badgeDrop.Text = Lang.T("bdg_starting"); badgeDrop.Tone = BadgeTone.Accent; lblDropStatus.Text = "...";
            }
        }

        private void UpdateDropProgress(bool sending, string fileName, int pct)
        {
            if (pbDrop == null) return;
            dropSending = sending && pct < 100;
            bool active = pct < 100;
            pbDrop.Visible = active; btnDropCancel.Visible = active;
            if (active)
            {
                if (pct < 0) pbDrop.Style = ProgressBarStyle.Marquee;
                else { pbDrop.Style = ProgressBarStyle.Continuous; pbDrop.Value = Math.Max(0, Math.Min(100, pct)); }
                lblDropStatus.Text = Lang.F(sending ? "dr_status_sending" : "dr_status_receiving", fileName, pct < 0 ? 0 : pct);
            }
            else { pbDrop.Style = ProgressBarStyle.Continuous; pbDrop.Value = 0; UpdateDropStatusUi(); }
        }

        private void CopyDropUrl()
        {
            try { Clipboard.SetText(GetCurrentDropUrl()); } catch { }
            btnCopyUrl.Text = Lang.T("dr_copied");
            System.Windows.Forms.Timer reset = new System.Windows.Forms.Timer { Interval = 1400 };
            reset.Tick += delegate { reset.Stop(); reset.Dispose(); if (!IsDisposed && btnCopyUrl != null) btnCopyUrl.Text = Lang.T("dr_copy_url"); };
            reset.Start();
        }

        private void RefreshHotspotAsync()
        {
            if (hotspotBusy) return;
            hotspotBusy = true; UpdateHotspotUi();
            ThreadPool.QueueUserWorkItem(delegate
            {
                HotspotStatus st = DropHotspot.Query();
                Ui(delegate { hotspotBusy = false; lastHotspot = st; UpdateHotspotUi(); });
            });
        }

        private void ToggleHotspotAsync()
        {
            if (hotspotBusy) return;
            bool target = !lastHotspot.Active;
            hotspotBusy = true; UpdateHotspotUi();
            ThreadPool.QueueUserWorkItem(delegate
            {
                HotspotStatus st = DropHotspot.SetEnabled(target);
                Ui(delegate
                {
                    hotspotBusy = false; lastHotspot = st;
                    if (!string.IsNullOrEmpty(st.Error)) AppendDropLog("! " + Lang.F("dr_hotspot_err", st.Error));
                    else if (!st.Available) AppendDropLog("! " + Lang.T("dr_hotspot_no_profile"));
                    else AppendDropLog(st.Active ? "> Hotspot ON: " + st.Ssid : "> Hotspot OFF");
                    UpdateHotspotUi(); RefreshDropAdapters();
                    if (st.Active && dropServer.IsRunning) dropServer.Announce();
                });
            });
        }

        private void UpdateHotspotUi()
        {
            if (badgeHotspot == null || btnHotspotToggle == null) return;
            btnHotspotToggle.Enabled = !hotspotBusy;
            if (hotspotBusy) { badgeHotspot.Text = Lang.T("dr_hotspot_busy"); badgeHotspot.Tone = BadgeTone.Accent; btnHotspotToggle.Text = Lang.T("dr_hotspot_busy"); return; }
            if (lastHotspot.Active) { badgeHotspot.Text = Lang.T("dr_hotspot_on"); badgeHotspot.Tone = BadgeTone.Success; btnHotspotToggle.Text = Lang.T("dr_hotspot_stop"); btnHotspotToggle.Tag = "danger"; }
            else { badgeHotspot.Text = Lang.T("dr_hotspot_off"); badgeHotspot.Tone = BadgeTone.Neutral; btnHotspotToggle.Text = Lang.T("dr_hotspot_start"); btnHotspotToggle.Tag = "accent"; }
            Repaint(btnHotspotToggle);

            if (!string.IsNullOrEmpty(lastHotspot.Ssid))
            {
                lblHotspotCreds.Text = Lang.F("dr_hotspot_creds", lastHotspot.Ssid, lastHotspot.Passphrase ?? "");
                try
                {
                    string payload = QrCode.BuildWifiPayload(lastHotspot.Ssid, lastHotspot.Passphrase);
                    Image old = picWifiQr.Image;
                    picWifiQr.Image = QrCode.Render(payload, 164, Color.FromArgb(15, 23, 42), Color.White);
                    if (old != null) old.Dispose();
                    picWifiQr.Visible = true;
                }
                catch (ArgumentException) { picWifiQr.Visible = false; }
            }
            else if (!lastHotspot.Available && string.IsNullOrEmpty(lastHotspot.Error))
            {
                lblHotspotCreds.Text = Lang.T("dr_hotspot_no_profile");
                picWifiQr.Visible = false;
            }
            else
            {
                lblHotspotCreds.Text = lastHotspot.Error ?? "";
                picWifiQr.Visible = false;
            }
        }

        private void AddSharedDropFiles() { using (OpenFileDialog d = new OpenFileDialog { Multiselect = true }) { if (d.ShowDialog(this) == DialogResult.OK) AddSharedPaths(d.FileNames); } }

        private void AddSharedPaths(string[] paths)
        {
            foreach (string path in paths)
            {
                if (!File.Exists(path)) continue;
                FileInfo fi = new FileInfo(path);
                dropSharedFiles.Add(new DropSharedFile { Id = DropUtil.RandomHex(6), FilePath = path, FileName = fi.Name, Size = fi.Length });
            }
            dropServer.SetSharedFiles(dropSharedFiles); RefreshDropShared();
        }

        private void ClearSharedDropFiles() { dropSharedFiles.Clear(); dropServer.SetSharedFiles(dropSharedFiles); RefreshDropShared(); }

        private void RefreshDropShared()
        {
            if (lvDropShared == null) return;
            lvDropShared.BeginUpdate(); lvDropShared.Items.Clear();
            foreach (DropSharedFile f in dropSharedFiles) lvDropShared.Items.Add(new ListViewItem(new[] { f.FileName, DropUtil.FormatBytes(f.Size) }));
            if (dropSharedFiles.Count == 0) lvDropShared.Items.Add(new ListViewItem(new[] { Lang.T("dr_shared_empty"), "" }));
            lvDropShared.EndUpdate();
        }

        private void RefreshDropPeers()
        {
            if (lvDropPeers == null) return;
            dropPeersCache = dropServer.GetPeersSnapshot();
            string prevFp = lvDropPeers.SelectedItems.Count > 0 && lvDropPeers.SelectedItems[0].Tag is DropPeer ? ((DropPeer)lvDropPeers.SelectedItems[0].Tag).Fingerprint : null;
            lvDropPeers.BeginUpdate(); lvDropPeers.Items.Clear();
            foreach (DropPeer p in dropPeersCache)
            {
                bool trusted = IsContactFpMatch(p.Fingerprint);
                ListViewItem row = new ListViewItem(new[] { p.Alias, string.IsNullOrEmpty(p.DeviceModel) ? p.DeviceType : p.DeviceModel, p.Ip + ":" + p.Port, Lang.T(trusted ? "dr_trusted" : "dr_unknown") });
                row.Tag = p;
                if (prevFp != null && string.Equals(prevFp, p.Fingerprint, StringComparison.OrdinalIgnoreCase)) row.Selected = true;
                lvDropPeers.Items.Add(row);
            }
            lvDropPeers.EndUpdate();
        }

        private void OnDropPageFileDrop(object sender, DragEventArgs e)
        {
            string[] paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (paths == null || paths.Length == 0) return;
            if (lvDropPeers.SelectedItems.Count > 0 && lvDropPeers.SelectedItems[0].Tag is DropPeer) SendToSelectedPeer(paths);
            else AddSharedPaths(paths);
        }

        private void SendToSelectedPeer(string[] presetFiles)
        {
            if (lvDropPeers.SelectedItems.Count == 0 || !(lvDropPeers.SelectedItems[0].Tag is DropPeer)) { SendToManualIp(); return; }
            DropPeer peer = (DropPeer)lvDropPeers.SelectedItems[0].Tag;
            string[] files = presetFiles;
            if (files == null) { using (OpenFileDialog d = new OpenFileDialog { Multiselect = true }) { if (d.ShowDialog(this) != DialogResult.OK) return; files = d.FileNames; } }
            StartSendFiles(peer, files, txtDropPin.Text.Trim());
        }

        private void SendTextToSelectedPeer()
        {
            string text = txtDropText.Text;
            if (string.IsNullOrWhiteSpace(text)) return;
            if (lvDropPeers.SelectedItems.Count == 0 || !(lvDropPeers.SelectedItems[0].Tag is DropPeer)) { dropServer.SetSharedText(text); return; }
            DropPeer peer = (DropPeer)lvDropPeers.SelectedItems[0].Tag;
            string pin = txtDropPin.Text.Trim();
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { dropServer.SendText(peer, text, pin); }
                catch (Exception ex) { Ui(delegate { AppendDropLog("! " + ex.Message); }); }
            });
        }

        private void SendToManualIp()
        {
            string target = PromptSimpleInput(Lang.T("dr_send_manual"), Lang.T("dr_manual_prompt"), "");
            if (string.IsNullOrWhiteSpace(target)) return;
            string ip = target.Trim(); int port = DropServer.DefaultPort;
            int colon = ip.LastIndexOf(':');
            if (colon > 0) { int parsed; if (int.TryParse(ip.Substring(colon + 1), out parsed) && parsed > 0 && parsed <= 65535) { port = parsed; ip = ip.Substring(0, colon); } }
            using (OpenFileDialog d = new OpenFileDialog { Multiselect = true })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                DropPeer manual = new DropPeer { Alias = ip, Ip = ip, Port = port, Protocol = "https", AllowHttpFallback = true };
                StartSendFiles(manual, d.FileNames, txtDropPin.Text.Trim());
            }
        }

        private void StartSendFiles(DropPeer peer, string[] files, string pin)
        {
            List<string> list = new List<string>(files);
            UpdateDropProgress(true, Path.GetFileName(files[0]), 0);
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { dropServer.SendFiles(peer, list, pin, delegate(string fname, int pct) { Ui(delegate { UpdateDropProgress(true, fname, pct); }); }); }
                catch (OperationCanceledException) { Ui(delegate { AppendDropLog("! " + Lang.T("dr_cancelled")); UpdateDropProgress(true, "", 100); }); }
                catch (Exception ex) { Ui(delegate { AppendDropLog("! " + ex.Message); UpdateDropProgress(true, "", 100); }); }
            });
        }

        private IncomingDecision PromptIncomingTransfer(IncomingTransferRequest req)
        {
            if (IsDisposed || !IsHandleCreated) return IncomingDecision.Decline;
            IncomingDecision decision = IncomingDecision.Decline;
            object sync = new object();
            bool uiDone = false;
            bool waiterDone = false;
            ManualResetEvent done = new ManualResetEvent(false);
            Ui(delegate
            {
                try
                {
                    using (IncomingTransferDialog dlg = new IncomingTransferDialog(theme, appIcon, req))
                    {
                        SystemSounds.Asterisk.Play();
                        if (!Visible || WindowState == FormWindowState.Minimized) dlg.ShowDialog();
                        else dlg.ShowDialog(this);
                        decision = dlg.Decision;
                    }
                }
                finally
                {
                    bool disposeNow;
                    lock (sync)
                    {
                        uiDone = true;
                        disposeNow = waiterDone;
                        if (!disposeNow) done.Set();
                    }
                    if (disposeNow) done.Dispose();
                }
            });
            done.WaitOne(46000);
            bool disposeAfterWait;
            lock (sync)
            {
                waiterDone = true;
                disposeAfterWait = uiDone;
            }
            if (disposeAfterWait) done.Dispose();
            return decision;
        }

        private void OnDropContactAutoAdded(DropContact contact) { dropContacts.Add(contact); DropContactStore.Save(dropContacts); RefreshDropContacts(); RefreshDropPeers(); }

        private bool IsContactFpMatch(string fp)
        {
            if (string.IsNullOrEmpty(fp)) return false;
            foreach (DropContact c in dropContacts)
                if (!string.IsNullOrEmpty(c.Fingerprint) && string.Equals(c.Fingerprint, fp, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private void TrustSelectedPeer()
        {
            if (lvDropPeers.SelectedItems.Count == 0 || !(lvDropPeers.SelectedItems[0].Tag is DropPeer)) return;
            DropPeer p = (DropPeer)lvDropPeers.SelectedItems[0].Tag;
            if (IsContactFpMatch(p.Fingerprint)) return;
            dropContacts.Add(new DropContact { Name = p.Alias, Fingerprint = p.Fingerprint ?? "", AddedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) });
            DropContactStore.Save(dropContacts); dropServer.UpdateConfig(BuildDropConfig()); RefreshDropContacts(); RefreshDropPeers();
        }

        private void AddManualContact()
        {
            string name = txtDropContactName.Text.Trim();
            if (name.Length == 0) return;
            foreach (DropContact existing in dropContacts)
            {
                if (string.IsNullOrEmpty(existing.Fingerprint) &&
                    string.Equals(existing.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    txtDropContactName.Clear();
                    return;
                }
            }
            dropContacts.Add(new DropContact { Name = name, Fingerprint = "", AddedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) });
            DropContactStore.Save(dropContacts); dropServer.UpdateConfig(BuildDropConfig()); RefreshDropContacts(); txtDropContactName.Clear();
        }

        private void RemoveSelectedContacts()
        {
            bool changed = false;
            foreach (ListViewItem item in lvDropContacts.SelectedItems) { DropContact c = item.Tag as DropContact; if (c != null) { dropContacts.Remove(c); changed = true; } }
            if (changed) { DropContactStore.Save(dropContacts); dropServer.UpdateConfig(BuildDropConfig()); RefreshDropContacts(); RefreshDropPeers(); }
        }

        private void RefreshDropContacts()
        {
            if (lvDropContacts == null) return;
            lvDropContacts.BeginUpdate(); lvDropContacts.Items.Clear();
            foreach (DropContact c in dropContacts)
            {
                string idLabel = string.IsNullOrEmpty(c.Fingerprint) ? c.AddedAt : (c.Fingerprint.Length > 16 ? c.Fingerprint.Substring(0, 16) + "…" : c.Fingerprint);
                ListViewItem row = new ListViewItem(new[] { c.Name, idLabel }); row.Tag = c; lvDropContacts.Items.Add(row);
            }
            lvDropContacts.EndUpdate();
        }

        private void BrowseDropDir() { using (FolderBrowserDialog d = new FolderBrowserDialog { SelectedPath = txtDropDir.Text }) { if (d.ShowDialog(this) == DialogResult.OK) { txtDropDir.Text = d.SelectedPath; ApplyDropSettings(false); } } }
        private void OpenDropDir() { try { string dir = txtDropDir.Text.Trim(); if (dir.Length == 0) dir = DropUtil.DefaultDownloadDir(); Directory.CreateDirectory(dir); Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true }); } catch (Exception ex) { ShowError(ex); } }
        private void AppendDropLog(string line)
        {
            string entry = "[" + DateTime.Now.ToString("HH:mm:ss", CultureInfo.CurrentCulture) + "] " + line;
            if (txtDropLog == null)
            {
                if (pendingDropLogs.Count >= 50) pendingDropLogs.RemoveAt(0);
                pendingDropLogs.Add(entry);
                return;
            }
            if (txtDropLog.TextLength > 120000) txtDropLog.Text = txtDropLog.Text.Substring(60000);
            txtDropLog.AppendText(entry + "\r\n");
        }

        private string PromptSimpleInput(string title, string labelText, string initial)
        {
            using (Form dlg = new Form())
            {
                dlg.Text = title; dlg.FormBorderStyle = FormBorderStyle.FixedDialog; dlg.MaximizeBox = false; dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent; dlg.ClientSize = new Size(400, 148); dlg.Font = Fonts.Body;
                Label l = new Label { Text = labelText, AutoSize = true, Location = new Point(18, 16) };
                TextBox tb = new TextBox { Text = initial ?? "", Location = new Point(18, 44), Size = new Size(364, 28), BorderStyle = BorderStyle.FixedSingle };
                Button ok = new Button { Text = Lang.T("rm_close"), DialogResult = DialogResult.OK, Tag = "accent", Location = new Point(206, 92), Size = new Size(84, 34) };
                Button cancel = new Button { Text = Lang.T("sd_cancel"), DialogResult = DialogResult.Cancel, Location = new Point(298, 92), Size = new Size(84, 34) };
                dlg.Controls.AddRange(new Control[] { l, tb, ok, cancel });
                dlg.AcceptButton = ok; dlg.CancelButton = cancel;
                if (theme != null) theme.Apply(dlg);
                return dlg.ShowDialog(this) == DialogResult.OK ? tb.Text : null;
            }
        }

        // ------------------------------------------------------------------ install & update check

        private void UpdateInstallView()
        {
            if (btnInstall == null) return;
            bool installed = Installer.IsInstalled;
            btnInstall.Text = Lang.T(installed ? "st_reinstall" : "st_install");
            btnUninstall.Visible = installed;
            lblInstallState.Text = installed ? Lang.F("st_installed", Installer.InstallDir) : Lang.T("st_portable");
        }

        private void DoInstall()
        {
            try { Installer.Install(chkDesk.Checked); } catch (Exception ex) { ShowError(ex); return; }
            UpdateInstallView();
            if (Installer.IsRunningInstalled) { MessageBox.Show(this, Lang.T("st_install_done"), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            if (MessageBox.Show(this, Lang.T("st_install_ok"), AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                SaveSettings(); Process.Start(new ProcessStartInfo(Installer.InstalledExe, "--after-install")); ExitApp(true);
            }
        }

        private void DoUninstall()
        {
            if (MessageBox.Show(this, Lang.T("st_uninstall_confirm"), AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            bool runningInstalled = Installer.IsRunningInstalled;
            try { Installer.Uninstall(); } catch (Exception ex) { ShowError(ex); return; }
            loading = true; chkAuto.Checked = false; loading = false;
            if (runningInstalled) { skipSave = true; ExitApp(false); return; }
            UpdateInstallView(); MessageBox.Show(this, Lang.T("st_uninstall_ok"), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void CheckForUpdatesAsync()
        {
            if (btnCheckUpdate == null || !btnCheckUpdate.Enabled) return;
            btnCheckUpdate.Enabled = false;
            btnCheckUpdate.Text = Lang.T("st_update_checking");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string tag = null; string err = null;
                try
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/nedimdmir/Companian/releases/latest");
                    req.UserAgent = "Companian/" + AppInfo.Version;
                    req.Timeout = 8000;
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    {
                        IDictionary<string, object> d = new JavaScriptSerializer().DeserializeObject(sr.ReadToEnd()) as IDictionary<string, object>;
                        if (d != null) tag = DropUtil.Str(d, "tag_name");
                    }
                }
                catch (Exception ex) { err = ex.Message; }
                Ui(delegate
                {
                    if (IsDisposed || btnCheckUpdate == null) return;
                    btnCheckUpdate.Enabled = true; btnCheckUpdate.Text = Lang.T("st_check_update");
                    if (err != null) { MessageBox.Show(this, Lang.F("st_update_err", err), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                    string clean = (tag ?? "").TrimStart('v', 'V');
                    if (string.IsNullOrEmpty(clean) || string.Equals(clean, AppInfo.Version, StringComparison.OrdinalIgnoreCase))
                        MessageBox.Show(this, Lang.F("st_update_latest", AppInfo.Version), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    else if (MessageBox.Show(this, Lang.F("st_update_avail", tag), AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                        OpenUrl(AppInfo.RepoUrl + "/releases/latest");
                });
            });
        }

        // ------------------------------------------------------------------ timers, window, hotkeys & tray

        private void OnSecondTick(object sender, EventArgs e)
        {
            if (sdDue.HasValue)
            {
                int left = (int)Math.Ceiling((sdDue.Value - DateTime.Now).TotalSeconds);
                if (left <= 0) FireShutdown();
                else { if (chkWarn == null || chkWarn.Checked) { if (left <= 60) ShowWarning(left); } UpdateShutdownView(); }
            }
            if (awake.Active)
            {
                if (awUntil.HasValue && DateTime.Now >= awUntil.Value) StopAwake();
                else { awake.Refresh(); if (chkJiggle != null && chkJiggle.Checked && ++jiggleTick >= 60) { jiggleTick = 0; KeepAwake.NudgeMouse(); } }
            }
            CheckReminders();
        }

        protected override void SetVisibleCore(bool value) { if (!allowShow) { value = false; if (!IsHandleCreated) CreateHandle(); } base.SetVisibleCore(value); }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ReRegisterHotkeys();
            if (theme != null) Native.SetDarkTitleBar(Handle, theme.Dark);
        }

        private void ReRegisterHotkeys()
        {
            if (!IsHandleCreated) return;
            Native.UnregisterHotKey(Handle, HotkeyClicker);
            Native.UnregisterHotKey(Handle, HotkeyCapture);
            failedHotkeys.Clear();
            RegisterHotkeyWithFallback(HotkeyClicker, StartHkVks[hkStartIdx], StartHkNames[hkStartIdx]);
            RegisterHotkeyWithFallback(HotkeyCapture, CapHkVks[hkCapIdx], CapHkNames[hkCapIdx]);
            UpdateHotkeyLabels();
        }

        private void RegisterHotkeyWithFallback(int id, uint key, string name)
        {
            if (Native.RegisterHotKey(Handle, id, Native.MOD_NOREPEAT, key)) return;
            if (Native.RegisterHotKey(Handle, id, Native.MOD_NOREPEAT | Native.MOD_CONTROL | Native.MOD_ALT, key)) return;
            failedHotkeys.Add(name + " / Ctrl+Alt+" + name);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            Native.UnregisterHotKey(Handle, HotkeyClicker);
            Native.UnregisterHotKey(Handle, HotkeyCapture);
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id == HotkeyClicker) ToggleClicker();
                else if (id == HotkeyCapture) CaptureCursor();
                return;
            }
            uint msg = unchecked((uint)m.Msg);
            if (msg != 0 && msg == Program.ShowMessage) { ShowFromTray(); return; }
            if (msg != 0 && msg == Program.ExitMessage) { skipSave = true; ExitApp(false); return; }
            base.WndProc(ref m);
        }

        private void ShowFromTray() { allowShow = true; Show(); if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Activate(); Native.SetForegroundWindow(Handle); }
        private void ExitApp(bool ask) { if (ask && !ConfirmExit()) return; exiting = true; Close(); }

        private bool ConfirmExit()
        {
            string key = setup.IsRunning ? "su_exit_confirm" : sdDue.HasValue ? "sd_exit_confirm" : null;
            return key == null || MessageBox.Show(this, Lang.T(key), AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                if (prefTrayToTray)
                {
                    e.Cancel = true; Hide();
                    if (!trayHintShown) { trayHintShown = true; tray.ShowBalloonTip(3000, AppInfo.Name, Lang.T("tr_running"), ToolTipIcon.Info); }
                    return;
                }
                if (!ConfirmExit()) { e.Cancel = true; return; }
            }
            CleanUp();
            base.OnFormClosing(e);
        }

        private void CleanUp()
        {
            if (cleanedUp) return;
            cleanedUp = true;
            Lang.Changed -= OnLanguageChanged;
            clicker.Stop();
            dropServer.Dispose();
            if (awake.Active) awake.Disable();
            secondTimer.Stop(); fastTimer.Stop(); pickTimer.Stop();
            CloseWarning();
            foreach (ToastForm toast in openToasts.ToArray())
                if (!toast.IsDisposed) toast.Close();
            if (!skipSave) SaveSettings();
            if (picWebQr != null && picWebQr.Image != null) picWebQr.Image.Dispose();
            if (picWifiQr != null && picWifiQr.Image != null) picWifiQr.Image.Dispose();
            if (theme != null) { theme.Dispose(); theme = null; }
            tray.Visible = false; tray.Dispose();
        }

        // ------------------------------------------------------------------ per-page settings

        private void LoadClickerSettings()
        {
            Settings s = settings;
            bool fixedPos = s.GetBool("clk_fixed", false);
            bool seqPos = s.GetBool("clk_seq", false);
            rbFixed.Checked = fixedPos && !seqPos; rbCursor.Checked = !fixedPos && !seqPos; rbSequence.Checked = seqPos;
            steps.Clear(); steps.AddRange(Sequence.FromSettings(s.Get("seq_steps", "")));
            string file = s.Get("seq_file", ""); seqFile = file.Length > 0 ? file : null;
            sqButton.SelectedIndex = Math.Max(0, Math.Min(2, s.GetInt("seq_btn", 0)));
            sqType.SelectedIndex = s.GetInt("seq_type", 0) == 1 ? 1 : 0;
            sqDelay.Value = Clamp(sqDelay, s.GetInt("seq_delay", 500));
            nX.Value = Clamp(nX, s.GetInt("clk_x", 0)); nY.Value = Clamp(nY, s.GetInt("clk_y", 0));
            cbInputMode.SelectedIndex = s.GetInt("clk_input", 0) == 1 ? 1 : 0;
            cbKey.SelectedIndex = Math.Max(0, Math.Min(AutoKeyVks.Length - 1, s.GetInt("clk_key", 0)));
            cbButton.SelectedIndex = Math.Max(0, Math.Min(2, s.GetInt("clk_btn", 0)));
            cbClickType.SelectedIndex = s.GetInt("clk_type", 0) == 1 ? 1 : 0;
            nH.Value = Clamp(nH, s.GetInt("clk_h", 0)); nM.Value = Clamp(nM, s.GetInt("clk_m", 0));
            nS.Value = Clamp(nS, s.GetInt("clk_s", 0)); nMs.Value = Clamp(nMs, s.GetInt("clk_ms", 100));
            nJitter.Value = Clamp(nJitter, s.GetInt("clk_jitter", 0));
            int mode = s.GetInt("clk_mode", 2);
            rbCount.Checked = mode == 0; rbDuration.Checked = mode == 1; rbInfinite.Checked = mode != 0 && mode != 1;
            nCount.Value = Clamp(nCount, s.GetInt("clk_count", 100));
            nDuration.Value = Clamp(nDuration, s.GetInt("clk_duration", 60));
            nDelay.Value = Clamp(nDelay, s.GetInt("clk_delay", 2));
        }

        private void LoadShutdownSettings()
        {
            Settings s = settings;
            cbAction.SelectedIndex = Math.Max(0, Math.Min(Power.ActionKeys.Length - 1, s.GetInt("sd_action", 0)));
            bool at = s.GetInt("sd_mode", 0) == 1; rbAt.Checked = at; rbAfter.Checked = !at;
            sdH.Value = Clamp(sdH, s.GetInt("sd_h", 1)); sdM.Value = Clamp(sdM, s.GetInt("sd_m", 0)); sdS.Value = Clamp(sdS, s.GetInt("sd_s", 0));
            atH.Value = Clamp(atH, s.GetInt("sd_at_h", 23)); atM.Value = Clamp(atM, s.GetInt("sd_at_m", 0));
            chkForce.Checked = s.GetBool("sd_force", false); chkWarn.Checked = s.GetBool("sd_warn", true);
        }

        private void LoadAwakeSettings()
        {
            Settings s = settings;
            chkDisplay.Checked = s.GetBool("aw_display", true); chkJiggle.Checked = s.GetBool("aw_jiggle", false);
            bool awFor = s.GetInt("aw_mode", 0) == 1; rbAwFor.Checked = awFor; rbAwForever.Checked = !awFor;
            nAwMin.Value = Clamp(nAwMin, s.GetInt("aw_min", 60));
        }

        private void LoadReminderSettings()
        {
            Settings s = settings;
            nRmMin.Value = Clamp(nRmMin, s.GetInt("rm_min", 30));
            chkRmRepeat.Checked = s.GetBool("rm_repeat", false); chkRmSound.Checked = s.GetBool("rm_sound", true);
        }

        private void LoadSetupSettings()
        {
            chkUserOnly.Checked = settings.GetBool("su_user", true);
            setupItems.Clear(); setupItems.AddRange(SetupCatalog.Create());
            try { SetupList.Merge(setupItems, SetupList.FromJson(settings.Get("su_list", "{\"items\":[]}"))); } catch (FormatException) { }
        }

        private void LoadDropSettings()
        {
            Settings s = settings;
            txtDropName.Text = s.Get("dr_name", Environment.MachineName);
            int vis = Math.Max(0, Math.Min(2, s.GetInt("dr_vis", 1)));
            cbDropVis.SelectedIndex = vis; cbDropVisQuick.SelectedIndex = vis;
            cbDropApprove.SelectedIndex = Math.Max(0, Math.Min(2, s.GetInt("dr_approve", 0)));
            txtDropPin.Text = s.GetSecret("dr_pin", "");
            txtDropDir.Text = s.Get("dr_dir", DropUtil.DefaultDownloadDir());
            chkDropLan.Checked = s.GetBool("dr_lan", true);
        }

        private void LoadGeneralSettings()
        {
            cbLang.SelectedIndex = Lang.Index;
            cbTheme.SelectedIndex = settings.Get("theme", "dark") == "light" ? 1 : 0;
            cbHkStart.SelectedIndex = hkStartIdx; cbHkCapture.SelectedIndex = hkCapIdx;
            chkTop.Checked = prefTopMost; chkTray.Checked = prefTrayToTray;
            chkAuto.Checked = Installer.IsAutostart; chkDesk.Checked = settings.GetBool("desktop", true);
        }

        private void SaveSettings()
        {
            Settings s = settings;
            s.Set("language", Lang.Code);
            s.Set("theme", theme != null && !theme.Dark ? "light" : "dark");
            s.Set("topmost", prefTopMost); s.Set("tray", prefTrayToTray);
            s.Set("hk_start", hkStartIdx); s.Set("hk_capture", hkCapIdx);
            if (pageBuilt[PageSettings]) s.Set("desktop", chkDesk.Checked);

            if (pageBuilt[PageClicker])
            {
                s.Set("clk_fixed", rbFixed.Checked); s.Set("clk_seq", rbSequence.Checked);
                s.Set("seq_steps", Sequence.ToSettings(steps)); s.Set("seq_file", seqFile ?? "");
                s.Set("seq_btn", sqButton.SelectedIndex); s.Set("seq_type", sqType.SelectedIndex); s.Set("seq_delay", sqDelay.Value);
                s.Set("clk_x", nX.Value); s.Set("clk_y", nY.Value);
                s.Set("clk_input", cbInputMode.SelectedIndex); s.Set("clk_key", cbKey.SelectedIndex);
                s.Set("clk_btn", cbButton.SelectedIndex); s.Set("clk_type", cbClickType.SelectedIndex);
                s.Set("clk_h", nH.Value); s.Set("clk_m", nM.Value); s.Set("clk_s", nS.Value); s.Set("clk_ms", nMs.Value);
                s.Set("clk_jitter", nJitter.Value);
                s.Set("clk_mode", rbCount.Checked ? 0 : rbDuration.Checked ? 1 : 2);
                s.Set("clk_count", nCount.Value); s.Set("clk_duration", nDuration.Value); s.Set("clk_delay", nDelay.Value);
            }
            if (pageBuilt[PageShutdown])
            {
                s.Set("sd_action", cbAction.SelectedIndex); s.Set("sd_mode", rbAt.Checked ? 1 : 0);
                s.Set("sd_h", sdH.Value); s.Set("sd_m", sdM.Value); s.Set("sd_s", sdS.Value);
                s.Set("sd_at_h", atH.Value); s.Set("sd_at_m", atM.Value);
                s.Set("sd_force", chkForce.Checked); s.Set("sd_warn", chkWarn.Checked);
            }
            if (pageBuilt[PageAwake])
            {
                s.Set("aw_display", chkDisplay.Checked); s.Set("aw_jiggle", chkJiggle.Checked);
                s.Set("aw_mode", rbAwFor.Checked ? 1 : 0); s.Set("aw_min", nAwMin.Value);
            }
            if (pageBuilt[PageReminder])
            {
                s.Set("rm_min", nRmMin.Value); s.Set("rm_repeat", chkRmRepeat.Checked); s.Set("rm_sound", chkRmSound.Checked);
            }
            if (pageBuilt[PageSetup])
            {
                s.Set("su_user", chkUserOnly.Checked);
                s.Set("su_list", SetupList.ToJson(setupItems, false));
            }
            if (pageBuilt[PageDrop])
            {
                s.Set("dr_name", txtDropName.Text.Trim()); s.Set("dr_vis", cbDropVis.SelectedIndex);
                s.Set("dr_approve", cbDropApprove.SelectedIndex);
                s.SetSecret("dr_pin", txtDropPin.Text.Trim());
                s.Set("dr_dir", txtDropDir.Text.Trim()); s.Set("dr_lan", chkDropLan.Checked);
            }
            DropContactStore.Save(dropContacts);
            ReminderStore.Save(reminders);
            s.Save();
        }

        private void ShowError(Exception ex) { MessageBox.Show(this, ex.Message, Lang.T("err"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
        private static void OpenUrl(string url) { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception) { } }
    }
}
