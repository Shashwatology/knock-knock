using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

[assembly: AssemblyVersion("0.8.0.0")]
[assembly: AssemblyProduct("Knock Knock")]
[assembly: AssemblyDescription("Attended support companion for Microsoft Quick Assist")]

internal sealed class Support : Form
{
    static readonly Color BrandYellow = Color.FromArgb(255, 207, 0);
    static readonly Color BrandInk = Color.FromArgb(22, 22, 22);
    static readonly Color BrandPaper = Color.FromArgb(250, 249, 246);
    static readonly Color NavHover = Color.FromArgb(42, 42, 42);
    static readonly Color MutedInk = Color.FromArgb(88, 88, 88);

    readonly Font baseFont = new Font("Segoe UI", 9.75f);
    readonly Font boldFont = new Font("Segoe UI", 9.75f, FontStyle.Bold);
    readonly Font headingFont = new Font("Segoe UI", 15, FontStyle.Bold);
    readonly Font subHeadingFont = new Font("Segoe UI", 11.5f, FontStyle.Bold);
    readonly Font smallFont = new Font("Segoe UI", 8.75f);
    readonly Font monoFont = new Font("Consolas", 9.25f);

    readonly ProfileStore profiles = new ProfileStore(ProfileStore.DefaultPath());
    string signedInUser;
    DateTime? lastLaunchUtc;
    bool signingInOidc;
    AuthState authState = AuthState.Initializing;
    string lastErrorCategory = "None";
    string selfTestStatus = "Not run in this GUI session";
    System.Threading.CancellationTokenSource oidcLoginCts;

    Button testOidcSignInBtn, testOidcCancelBtn, testOidcSignOutBtn, testOidcApplyBtn, testAdvancedToggleBtn;
    Panel testAdvancedPanel;
    TextBox testIssuerBox, testClientIdBox;
    Label testOidcStatus;
    Action<AuthState, string> testUpdateOidcUi;
    Action<DateTime> testCheckAuthExpiry;

    string oidcSessionPath = OidcClient.DefaultSessionPath();
    string oidcProviderPath = OidcClient.DefaultProviderPath();
    readonly Timer authTimer = new Timer { Interval = 1000 };
    OidcSession activeSession;
    string confirmedIssuer = "";
    string confirmedClientId = "";
    Microsoft.Win32.PowerModeChangedEventHandler powerHandler;

    internal static readonly int[] Minutes = { 10, 15, 30, 60, 120, 360, 720, 1440, 1500, 2880, 0 };

    // Navigation pages: 0=Home, 1=Receive, 2=Provide, 3=Quick Answers, 4=Account, 5=Diagnostics, 6=Settings, 7=About
    readonly Panel contentHost = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
    readonly Control[] navPages = new Control[8];
    readonly Button[] navButtons = new Button[8];
    int activeNavIndex;

    readonly ComboBox role = Choices("Assistance role", "Receive Assistance (Get help)", "Provide Assistance (Give help)");
    readonly ComboBox duration = Choices("Reminder duration",
        "10 min", "15 min", "30 min", "1 hour", "2 hours", "6 hours",
        "12 hours", "24 hours", "25 hours", "48 hours", "Custom (minutes)");
    readonly NumericUpDown customMinutes = new NumericUpDown {
        AccessibleName = "Custom duration in minutes", Minimum = 1, Maximum = 10080, Value = 45,
        Width = 120, Visible = false
    };

    readonly Label steps = WrapLabel("", 500);
    readonly Label qaStatus = WrapLabel("", 500);
    readonly Label homeQaStatus = WrapLabel("", 500);
    readonly Label homeNetStatus = WrapLabel("", 500);
    readonly Label homeAcctStatus = WrapLabel("", 500);
    readonly Label homeReminderStatus = WrapLabel("", 500);
    readonly Label clock = WrapLabel("Reminder status: Inactive", 500);
    readonly Label network = WrapLabel("", 500);
    readonly Label notice = WrapLabel("Opening Quick Assist requires confirmation every time.", 500);
    readonly Label provideNotice = WrapLabel("Opening Quick Assist requires confirmation every time.", 500);
    readonly Label footer = new Label {
        Text = "Quick Assist handles remote sharing  ·  No mic/camera capture in Knock Knock.",
        Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, ForeColor = MutedInk
    };

    readonly Button start = PrimaryButton("Start reminder");
    readonly Button pauseReminder = SecondaryButton("Pause reminder");
    readonly Button launch = PrimaryButton("Review and open Quick Assist");
    readonly Button launchProvide = PrimaryButton("Review and open Quick Assist");
    readonly Button help = PrimaryButton("Open local AI");
    readonly Button finish = SecondaryButton("Resume local AI");
    readonly Button finishProvide = SecondaryButton("Resume local AI");
    readonly CheckBox minimizeToTray = new CheckBox {
        Text = "Minimize to system tray", AutoSize = true, AccessibleName = "Minimize to system tray"
    };

    readonly Timer timer = new Timer { Interval = 1000 };
    readonly NotifyIcon tray = new NotifyIcon();
    Icon trayIcon;
    DateTime? startedUtc;
    DateTime? deadline;
    bool reminderPaused;
    bool reminderDue;
    bool trayNotified;
    bool reviewing;
    LocalHelp questions;
    readonly Answers answers = new Answers();
    TextBox diagnosticsBox;

    static ComboBox Choices(string name, params string[] items)
    {
        var box = new ComboBox { AccessibleName = name, DropDownStyle = ComboBoxStyle.DropDownList, Width = 240 };
        box.Items.AddRange(items);
        box.SelectedIndex = 0;
        return box;
    }

    static Label WrapLabel(string text, int maxWidth)
    {
        return new Label {
            Text = text,
            AutoSize = true,
            MaximumSize = new Size(Math.Max(220, maxWidth), 0),
            Margin = new Padding(0, 3, 0, 8),
            UseMnemonic = false
        };
    }

    static Button PrimaryButton(string text)
    {
        var btn = new Button {
            Text = text, AutoSize = true, MinimumSize = new Size(190, 38),
            Padding = new Padding(12, 4, 12, 4), Margin = new Padding(0, 4, 8, 6),
            FlatStyle = FlatStyle.Flat, BackColor = BrandYellow, ForeColor = BrandInk,
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderColor = Color.FromArgb(224, 180, 0);
        return btn;
    }

    static Button SecondaryButton(string text)
    {
        var btn = new Button {
            Text = text, AutoSize = true, MinimumSize = new Size(150, 36),
            Padding = new Padding(10, 4, 10, 4), Margin = new Padding(0, 4, 8, 6),
            FlatStyle = FlatStyle.Flat, BackColor = Color.White, ForeColor = BrandInk,
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderColor = Color.FromArgb(200, 200, 200);
        return btn;
    }

    static FlowLayoutPanel CreatePage()
    {
        var panel = new FlowLayoutPanel {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, Padding = new Padding(22, 18, 22, 18),
            BackColor = Color.White, Visible = false
        };
        panel.Resize += delegate {
            int maxW = Math.Max(240, panel.ClientSize.Width - 52);
            foreach (Control child in panel.Controls) {
                if (child is Label) child.MaximumSize = new Size(maxW, 0);
                else if (child is Panel && child.Tag as string == "fullwidth") {
                    child.MinimumSize = new Size(maxW, 0);
                    child.Width = maxW;
                }
            }
        };
        return panel;
    }

    Label Heading(string title)
    {
        var line = WrapLabel(title, 520);
        line.Font = headingFont;
        line.ForeColor = BrandInk;
        line.Margin = new Padding(0, 2, 0, 10);
        return line;
    }

    Label SubHeading(string title)
    {
        var line = WrapLabel(title, 520);
        line.Font = subHeadingFont;
        line.ForeColor = BrandInk;
        line.Margin = new Padding(0, 12, 0, 4);
        return line;
    }

    static Panel CardPanel(Color bg, int width)
    {
        var p = new Panel {
            BackColor = bg, Width = width, MinimumSize = new Size(width, 0),
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(14), Margin = new Padding(0, 4, 0, 10),
            BorderStyle = BorderStyle.FixedSingle, Tag = "fullwidth"
        };
        return p;
    }

    internal static string Remaining(DateTime end, DateTime now)
    {
        if (end <= now) return "Reminder due";
        var left = TimeSpan.FromSeconds(Math.Ceiling((end - now).TotalSeconds));
        return String.Format("{0:00}:{1:00}:{2:00} left", (int)left.TotalHours, left.Minutes, left.Seconds);
    }

    internal static string TimeZoneLabel(TimeZoneInfo tz, DateTime utc)
    {
        var offset = tz.GetUtcOffset(utc);
        string sign = offset < TimeSpan.Zero ? "-" : "+";
        var abs = offset.Duration();
        return String.Format("{0} (UTC{1}{2:00}:{3:00})", tz.IsDaylightSavingTime(utc) ? tz.DaylightName : tz.StandardName, sign, (int)abs.TotalHours, abs.Minutes);
    }

    internal static string FormatReminderSummary(DateTime? startUtc, DateTime? endUtc, DateTime nowUtc, bool paused, TimeZoneInfo tz)
    {
        string tzText = TimeZoneLabel(tz, nowUtc);
        if (!endUtc.HasValue)
            return "Reminder status: Inactive\r\nTimezone: " + tzText;
        DateTime startLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(startUtc ?? endUtc.Value, DateTimeKind.Utc), tz);
        DateTime endLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(endUtc.Value, DateTimeKind.Utc), tz);
        bool expired = endUtc.Value <= nowUtc;
        string state = expired ? "Due (expired)" : (paused ? "Paused" : "Active");
        string rem = expired ? "Reminder due" : paused ? "Alert muted, end time unchanged" : Remaining(endUtc.Value, nowUtc);
        return String.Format("Reminder status: {0}  ·  {1}\r\nStart: {2:yyyy-MM-dd HH:mm:ss}  |  End: {3:yyyy-MM-dd HH:mm:ss}\r\nTimezone: {4}",
            state, rem, startLocal, endLocal, tzText);
    }

    int SelectedMinutes()
    {
        int idx = duration.SelectedIndex;
        if (idx >= 0 && idx < Minutes.Length && Minutes[idx] > 0) return Minutes[idx];
        return (int)customMinutes.Value;
    }

    void Instructions()
    {
        steps.Text = role.SelectedIndex == 0
            ? "1) Get a code from a helper you trust and enter it only in Quick Assist.\r\n2) Screen sharing and keyboard/mouse control require separate approvals.\r\n3) Audio/Mic: Knock Knock never captures mic or camera. Click Leave in Quick Assist to disconnect."
            : "1) In Quick Assist, choose Help someone and sign in.\r\n2) Share the code directly with the owner and wait for explicit screen-sharing approval.\r\n3) Request keyboard/mouse control only if needed. Either person can end the session anytime.";
    }

    internal static bool IsDuplicateLaunchWindow(DateTime? lastUtc, DateTime nowUtc)
    {
        return lastUtc.HasValue && (nowUtc - lastUtc.Value).TotalSeconds < 15;
    }

    void UpdateNetwork()
    {
        try {
            bool active = NetworkInterface.GetIsNetworkAvailable();
            string msg = active
                ? "Network adapter active. Internet reachability unverified."
                : "No active network adapter. Check Wi-Fi or Ethernet.";
            network.Text = msg;
            homeNetStatus.Text = "Network: " + msg;
        } catch (NetworkInformationException) {
            network.Text = "Network status unavailable.";
            homeNetStatus.Text = "Network: Status unavailable.";
        }
    }

    internal static bool IsQuickAssistAvailable()
    {
        try {
            using (var key = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey("ms-quick-assist")) {
                return key != null;
            }
        } catch (Exception) { return false; }
    }

    void UpdateQuickAssistStatus()
    {
        bool ok = IsQuickAssistAvailable();
        qaStatus.Text = ok
            ? "Quick Assist: Registered on this Windows PC (ms-quick-assist://)."
            : "Quick Assist: Not detected in registry. Install from Microsoft Store or press Ctrl + Windows + Q.";
        homeQaStatus.Text = qaStatus.Text;
    }

    void NavigateTo(int index)
    {
        if (index < 0 || index >= navPages.Length) return;
        activeNavIndex = index;
        for (int i = 0; i < navPages.Length; i++) {
            if (navPages[i] != null) navPages[i].Visible = (i == index);
            if (navButtons[i] != null) {
                bool active = (i == index);
                navButtons[i].BackColor = active ? BrandYellow : BrandInk;
                navButtons[i].ForeColor = active ? BrandInk : Color.FromArgb(238, 238, 234);
                navButtons[i].Font = active ? boldFont : baseFont;
            }
        }
        if (index == 1) { role.SelectedIndex = 0; Instructions(); }
        else if (index == 2) { role.SelectedIndex = 1; Instructions(); }
        else if (index == 3) { answers.SearchFocus(); }
        else if (index == 5) { RefreshDiagnostics(); }
        UpdateHomeSummary();
    }

    void UpdateHomeSummary()
    {
        homeReminderStatus.Text = deadline.HasValue
            ? (reminderPaused ? "Reminder: Paused  ·  " : "Reminder: Active  ·  ") + Remaining(deadline.Value, DateTime.UtcNow)
            : (reminderDue ? "Reminder: Due (expired)" : "Reminder: Inactive");
        string acct = !String.IsNullOrEmpty(signedInUser) ? ("Local profile: " + signedInUser)
            : (authState == AuthState.Authenticated && activeSession != null)
                ? ("Provider account: " + (String.IsNullOrEmpty(activeSession.DisplayName) ? activeSession.Subject : activeSession.DisplayName))
                : ("Account: " + authState);
        homeAcctStatus.Text = acct + " (does not authorize remote access)";
    }

    void RefreshDiagnostics()
    {
        if (diagnosticsBox == null) return;
        bool oidcConfigured = OidcClient.IsValidHttpsUrl(confirmedIssuer) && !String.IsNullOrWhiteSpace(confirmedClientId);
        var snap = LocalDiagnostics.Collect(
            IsQuickAssistAvailable(),
            profiles.Exists(),
            oidcConfigured,
            authState,
            lastErrorCategory,
            selfTestStatus);
        diagnosticsBox.Text = LocalDiagnostics.FormatTextReport(snap);
    }

    bool ConfirmLaunch()
    {
        bool dup = IsDuplicateLaunchWindow(lastLaunchUtc, DateTime.UtcNow);
        using (var review = new SupportReview(role.Text, IsQuickAssistAvailable(), dup)) {
            return review.ShowDialog(this) == DialogResult.OK;
        }
    }

    static bool RequestLaunch()
    {
        try {
            Process.Start(new ProcessStartInfo("ms-quick-assist://") { UseShellExecute = true });
            return true;
        } catch (System.ComponentModel.Win32Exception) { return false; }
          catch (InvalidOperationException) { return false; }
    }

    void SetNoticeText(string msg)
    {
        notice.Text = msg;
        provideNotice.Text = msg;
    }

    void ReviewLaunch(Func<bool> confirm, Func<bool> open)
    {
        if (reviewing) return;
        reviewing = true;
        launch.Enabled = false;
        launchProvide.Enabled = false;
        SetNoticeText("Awaiting local confirmation…");
        try {
            if (!confirm()) {
                SetNoticeText("Cancelled. No external application was launched.");
                return;
            }
            help.Enabled = false;
            finish.Visible = true;
            finishProvide.Visible = true;
            footer.Text = "Local AI paused in this window. To end sharing, choose Leave in Quick Assist.";
            if (questions != null && !questions.IsDisposed) {
                questions.Close();
                if (!questions.IsDisposed) {
                    lastErrorCategory = "LocalAI:CloseBlocked";
                    SetNoticeText("Cancelled: could not close local questions. Quick Assist was not opened.");
                    return;
                }
            }
            questions = null;
            bool launched = open();
            if (launched) {
                lastLaunchUtc = DateTime.UtcNow;
                lastErrorCategory = "None";
                SetNoticeText("External assistance application launched (session status unavailable). Check Quick Assist for approval and click Leave there to disconnect.");
            } else {
                lastErrorCategory = "QuickAssist:LaunchFailed";
                SetNoticeText("Launch failed. Press Ctrl + Windows + Q to open Quick Assist directly, or install it from Microsoft Store. Local AI remains paused until you resume it.");
            }
        } finally {
            reviewing = false;
            launch.Enabled = true;
            launchProvide.Enabled = true;
        }
    }

    void ResumeQuestions(Func<bool> confirm)
    {
        if (reviewing || help.Enabled || !confirm()) return;
        help.Enabled = true;
        finish.Visible = false;
        finishProvide.Visible = false;
        SetNoticeText("Local AI available. Knock Knock cannot verify Quick Assist session status.");
        footer.Text = "Quick Assist handles remote sharing  ·  No mic/camera capture in Knock Knock.";
    }

    bool CheckAuthUiRecovery()
    {
        int prevNav = activeNavIndex;
        NavigateTo(4);
        Application.DoEvents();
        try {
            if (authState != AuthState.SignedOut || !testOidcSignInBtn.Enabled || testOidcCancelBtn.Enabled) return false;
            using (var cts1 = new System.Threading.CancellationTokenSource()) {
                oidcLoginCts = cts1;
                signingInOidc = true;
                testUpdateOidcUi(AuthState.WaitingForBrowser, "Waiting…");
                if (testOidcSignInBtn.Enabled || !testOidcCancelBtn.Enabled || !testOidcSignOutBtn.Enabled) return false;
                testOidcSignInBtn.PerformClick();
                if (authState != AuthState.WaitingForBrowser) return false;
                testOidcCancelBtn.PerformClick();
                if (!cts1.IsCancellationRequested) return false;
                signingInOidc = false;
                oidcLoginCts = null;
            }
            testUpdateOidcUi(AuthState.Cancelled, "Sign-in cancelled.");
            if (authState != AuthState.Cancelled || !testOidcSignInBtn.Enabled || testOidcCancelBtn.Enabled) return false;

            using (var cts2 = new System.Threading.CancellationTokenSource()) {
                oidcLoginCts = cts2;
                signingInOidc = true;
                testUpdateOidcUi(AuthState.WaitingForBrowser, "Waiting…");
                testOidcSignOutBtn.PerformClick();
                if (!cts2.IsCancellationRequested || authState != AuthState.SignedOut) return false;
                signingInOidc = false;
                oidcLoginCts = null;
            }

            var liveSess = new OidcSession {
                Issuer = "https://idp.example.test",
                ClientId = "kk-client",
                Subject = "sub-live",
                DisplayName = "Asha",
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(10).ToString("o")
            };
            confirmedIssuer = "https://idp.example.test";
            confirmedClientId = "kk-client";
            testIssuerBox.Text = confirmedIssuer;
            testClientIdBox.Text = confirmedClientId;
            OidcClient.SaveSession(oidcSessionPath, liveSess);
            activeSession = liveSess;
            testUpdateOidcUi(AuthState.Authenticated, "");
            if (authState != AuthState.Authenticated || !authTimer.Enabled) return false;

            testIssuerBox.Text = "https://typing-in-progress.example.test";
            if (authState != AuthState.Authenticated || OidcClient.LoadSession(oidcSessionPath) == null) return false;

            if (!testAdvancedPanel.Visible) testAdvancedToggleBtn.PerformClick();
            Application.DoEvents();
            testOidcApplyBtn.PerformClick();
            if (authState != AuthState.SignedOut || OidcClient.LoadSession(oidcSessionPath) != null) return false;

            OidcClient.SaveSession(oidcSessionPath, liveSess);
            activeSession = liveSess;
            testUpdateOidcUi(AuthState.Authenticated, "");
            testCheckAuthExpiry(DateTime.UtcNow.AddMinutes(20));
            if (authState != AuthState.Expired || OidcClient.LoadSession(oidcSessionPath) != null || authTimer.Enabled) return false;

            testUpdateOidcUi(AuthState.SignedOut, "Signed out.");
            return authState == AuthState.SignedOut && testOidcSignInBtn.Enabled && !testOidcCancelBtn.Enabled;
        } finally {
            if (testAdvancedPanel.Visible) testAdvancedToggleBtn.PerformClick();
            NavigateTo(prevNav);
        }
    }

    bool CheckNavigationAndAdvancedToggle()
    {
        NavigateTo(0);
        if (activeNavIndex != 0 || !navPages[0].Visible) return false;
        NavigateTo(2);
        if (activeNavIndex != 2 || role.SelectedIndex != 1 || !steps.Text.Contains("Help someone")) return false;
        NavigateTo(1);
        if (activeNavIndex != 1 || role.SelectedIndex != 0) return false;
        NavigateTo(4);
        if (testAdvancedPanel == null || testAdvancedToggleBtn == null) return false;
        bool initial = testAdvancedPanel.Visible;
        testAdvancedToggleBtn.PerformClick();
        if (testAdvancedPanel.Visible == initial) return false;
        testAdvancedToggleBtn.PerformClick();
        if (testAdvancedPanel.Visible != initial) return false;
        NavigateTo(5);
        if (diagnosticsBox == null || !diagnosticsBox.Text.Contains("Sanitized Local Diagnostics Report")) return false;
        NavigateTo(0);
        return true;
    }

    bool CheckHandoff()
    {
        int launches = 0;
        Func<bool> open = delegate { launches++; return true; };
        Func<bool> yes = delegate { return true; };
        Func<bool> no = delegate { return false; };
        var panel = new LocalHelp();
        panel.Show(this);
        questions = panel;
        ReviewLaunch(no, open);
        if (launches != 0 || panel.IsDisposed || !help.Enabled) return false;
        bool protectedBeforeLaunch = false;
        ReviewLaunch(yes, delegate {
            protectedBeforeLaunch = panel.IsDisposed && !help.Enabled;
            ReviewLaunch(yes, open);
            return open();
        });
        if (!protectedBeforeLaunch || launches != 1 || help.Enabled) return false;
        ReviewLaunch(no, open);
        ResumeQuestions(no);
        if (launches != 1 || help.Enabled) return false;
        ResumeQuestions(yes);
        if (!help.Enabled) return false;
        ReviewLaunch(yes, no);
        if (help.Enabled || !notice.Text.Contains("failed")) return false;
        ResumeQuestions(yes);
        return help.Enabled && launch.Enabled;
    }

    void ResetReminder()
    {
        reminderDue = false;
        startedUtc = null;
        deadline = null;
        reminderPaused = false;
        timer.Stop();
        duration.Enabled = true;
        customMinutes.Enabled = true;
        start.Text = "Start reminder";
        pauseReminder.Visible = false;
        pauseReminder.Text = "Pause reminder";
        clock.Text = FormatReminderSummary(null, null, DateTime.UtcNow, false, TimeZoneInfo.Local);
        UpdateHomeSummary();
    }

    void Tick()
    {
        if (!deadline.HasValue) return;
        var now = DateTime.UtcNow;
        if (now < deadline.Value) {
            if (!reminderPaused) clock.Text = FormatReminderSummary(startedUtc, deadline, now, false, TimeZoneInfo.Local);
            UpdateHomeSummary();
            return;
        }
        bool muted = reminderPaused;
        var endedStart = startedUtc;
        var endedDeadline = deadline;
        ResetReminder();
        clock.Text = FormatReminderSummary(endedStart, endedDeadline, now, false, TimeZoneInfo.Local);
        reminderDue = true;
        UpdateHomeSummary();
        if (muted) return;
        if (!Visible) RestoreFromTray();
        MessageBox.Show(this, "Time is up. Select Leave in Quick Assist to end sharing. This reminder cannot disconnect anyone.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    void TogglePauseReminder()
    {
        if (!deadline.HasValue) return;
        var now = DateTime.UtcNow;
        if (now >= deadline.Value) { Tick(); return; }
        reminderPaused = !reminderPaused;
        if (reminderPaused) {
            pauseReminder.Text = "Resume reminder";
        } else {
            timer.Start();
            pauseReminder.Text = "Pause reminder";
        }
        clock.Text = FormatReminderSummary(startedUtc, deadline, now, reminderPaused, TimeZoneInfo.Local);
        UpdateHomeSummary();
    }

    static void OpenUri(string uri, string fallbackMessage)
    {
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) {
            MessageBox.Show(fallbackMessage, "Knock Knock", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.F)) {
            NavigateTo(3);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    internal Support(string customOidcPath = null, string customProviderPath = null)
    {
        if (!String.IsNullOrEmpty(customOidcPath)) oidcSessionPath = customOidcPath;
        if (!String.IsNullOrEmpty(customProviderPath)) oidcProviderPath = customProviderPath;

        Text = "Knock Knock  |  Windows preview";
        Font = baseFont;
        AutoScaleMode = AutoScaleMode.Font;
        MinimumSize = new Size(760, 560);
        ClientSize = new Size(920, 680);
        BackColor = BrandPaper;
        ForeColor = BrandInk;
        StartPosition = FormStartPosition.CenterScreen;

        var shell = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 2 };
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 196));
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));

        // Header spanning both columns
        var header = new TableLayoutPanel {
            Dock = DockStyle.Fill, RowCount = 1, ColumnCount = 2,
            BackColor = BrandPaper, Padding = new Padding(12, 8, 16, 6)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 192));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var logo = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, AccessibleName = "Knock Knock" };
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("brand.png"))
        using (var bitmap = Image.FromStream(stream)) {
            logo.Image = new Bitmap(bitmap);
            InitTray((Bitmap)logo.Image);
            if (trayIcon != null) Icon = trayIcon;
        }
        logo.Disposed += delegate { logo.Image.Dispose(); };
        var tag = new Label {
            Text = "Your computer is just a knock away.  ·  Attended support companion (v0.8.0-preview.1)",
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleRight,
            UseMnemonic = false, ForeColor = MutedInk, Font = smallFont
        };
        header.Controls.Add(logo, 0, 0);
        header.Controls.Add(tag, 1, 0);
        shell.Controls.Add(header, 0, 0);
        shell.SetColumnSpan(header, 2);

        // Left navigation rail
        var rail = new FlowLayoutPanel {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            BackColor = BrandInk, Padding = new Padding(8, 12, 8, 12), AutoScroll = true,
            AccessibleName = "Main navigation"
        };
        string[] navTitles = {
            "Home",
            "Receive Assistance",
            "Provide Assistance",
            "Quick Answers",
            "Account",
            "Diagnostics",
            "Settings",
            "About"
        };
        for (int i = 0; i < navTitles.Length; i++) {
            int idx = i;
            var btn = new Button {
                Text = navTitles[i], Width = 176, Height = 40,
                FlatStyle = FlatStyle.Flat, TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 0, 6, 0), Margin = new Padding(0, 0, 0, 4),
                BackColor = BrandInk, ForeColor = Color.FromArgb(238, 238, 234),
                Cursor = Cursors.Hand, AccessibleName = navTitles[i]
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.FlatAppearance.MouseOverBackColor = NavHover;
            btn.Click += delegate { NavigateTo(idx); };
            navButtons[i] = btn;
            rail.Controls.Add(btn);
        }
        shell.Controls.Add(rail, 0, 1);
        shell.SetRowSpan(rail, 2);

        // Main content area
        shell.Controls.Add(contentHost, 1, 1);

        var footerBar = new Panel { Dock = DockStyle.Fill, BackColor = BrandPaper, Padding = new Padding(14, 0, 10, 0) };
        footerBar.Controls.Add(footer);
        shell.Controls.Add(footerBar, 1, 2);
        Controls.Add(shell);

        // Wire shared events
        finish.Visible = false;
        finishProvide.Visible = false;
        Action onResumeClick = delegate {
            ResumeQuestions(delegate {
                return MessageBox.Show(this,
                    "Any active viewer may see your questions. Have you left Quick Assist or verified that sharing is off?",
                    "Resume local AI?", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2) == DialogResult.Yes;
            });
        };
        finish.Click += delegate { onResumeClick(); };
        finishProvide.Click += delegate { onResumeClick(); };

        launch.Click += delegate { role.SelectedIndex = 0; Instructions(); ReviewLaunch(ConfirmLaunch, RequestLaunch); };
        launchProvide.Click += delegate { role.SelectedIndex = 1; Instructions(); ReviewLaunch(ConfirmLaunch, RequestLaunch); };
        role.SelectedIndexChanged += delegate { Instructions(); };
        duration.SelectedIndexChanged += delegate {
            customMinutes.Visible = duration.SelectedIndex == Minutes.Length - 1;
        };
        timer.Tick += delegate { Tick(); };
        pauseReminder.Visible = false;
        pauseReminder.Click += delegate { TogglePauseReminder(); };
        start.Click += delegate {
            if (deadline.HasValue) { ResetReminder(); return; }
            var now = DateTime.UtcNow;
            reminderDue = false;
            startedUtc = now;
            deadline = now.AddMinutes(SelectedMinutes());
            reminderPaused = false;
            duration.Enabled = false;
            customMinutes.Enabled = false;
            start.Text = "Cancel reminder";
            pauseReminder.Text = "Pause reminder";
            pauseReminder.Visible = true;
            timer.Start();
            Tick();
        };
        help.Click += delegate {
            if (reviewing || !help.Enabled) return;
            if (questions == null || questions.IsDisposed) {
                questions = new LocalHelp();
                questions.Show(this);
            } else {
                questions.WindowState = FormWindowState.Normal;
                questions.Activate();
            }
        };

        // --- PAGE 0: HOME ---
        var homePage = CreatePage();
        var homeCtas = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 6, 0, 8), Tag = "fullwidth" };
        var goReceive = PrimaryButton("Receive Assistance");
        var goProvide = SecondaryButton("Provide Assistance");
        var goAnswers = SecondaryButton("Quick Answers");
        var goDiag = SecondaryButton("Diagnostics");
        goReceive.MinimumSize = new Size(158, 38);
        goProvide.MinimumSize = new Size(148, 38);
        goAnswers.MinimumSize = new Size(134, 38);
        goDiag.MinimumSize = new Size(118, 38);
        goReceive.Click += delegate { NavigateTo(1); };
        goProvide.Click += delegate { NavigateTo(2); };
        goAnswers.Click += delegate { NavigateTo(3); };
        goDiag.Click += delegate { NavigateTo(5); };
        homeCtas.Controls.AddRange(new Control[] { goReceive, goProvide, goAnswers, goDiag });

        var statusCard = CardPanel(BrandPaper, 620);
        var statusFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true };
        var statusTitle = WrapLabel("Current system status", 560);
        statusTitle.Font = boldFont;
        statusFlow.Controls.AddRange(new Control[] { statusTitle, homeQaStatus, homeNetStatus, homeAcctStatus, homeReminderStatus });
        statusCard.Controls.Add(statusFlow);

        homePage.Controls.AddRange(new Control[] {
            Heading("Attended support companion"),
            WrapLabel("Knock Knock prepares your session, explains every permission clearly, and opens Microsoft Quick Assist only after you confirm. It does not perform unattended access or enforce remote session expiry.", 600),
            homeCtas,
            statusCard,
            SubHeading("How sharing stays under your control"),
            WrapLabel("• Screen sharing and keyboard/mouse control require separate approvals inside Quick Assist.\r\n• Signing in on the Account page identifies you locally only — it never grants remote access.\r\n• Click Leave inside Quick Assist to disconnect anytime. Reminders cannot end a session.", 600)
        });
        navPages[0] = homePage;
        contentHost.Controls.Add(homePage);

        // --- PAGE 1: RECEIVE ASSISTANCE ---
        var receivePage = CreatePage();
        var remRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 4, 0, 4) };
        remRow.Controls.AddRange(new Control[] { duration, customMinutes });
        var remBtns = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 2, 0, 4) };
        remBtns.Controls.AddRange(new Control[] { start, pauseReminder });
        receivePage.Controls.AddRange(new Control[] {
            Heading("Receive Assistance"),
            network,
            qaStatus,
            WrapLabel("You are asking someone you trust to help with this PC.", 600),
            steps,
            launch,
            notice,
            finish,
            SubHeading("Optional local reminder"),
            WrapLabel("A reminder only alerts you locally; it cannot disconnect Quick Assist. Closing Knock Knock cancels the reminder.", 600),
            remRow,
            remBtns,
            clock,
            SubHeading("Connection troubleshooting"),
            WrapLabel("If Quick Assist fails to launch, press Ctrl + Windows + Q or install Microsoft Quick Assist from the Microsoft Store. Ask the helper to confirm their network allows Quick Assist.", 600)
        });
        navPages[1] = receivePage;
        contentHost.Controls.Add(receivePage);

        // --- PAGE 2: PROVIDE ASSISTANCE ---
        var providePage = CreatePage();
        providePage.Controls.AddRange(new Control[] {
            Heading("Provide Assistance"),
            WrapLabel("You are helping another person with their explicit consent.", 600),
            WrapLabel("1) In Quick Assist, choose Help someone and sign in with your Microsoft account.\r\n2) Share the temporary 6-digit code directly with the receiving person.\r\n3) Wait for them to approve screen sharing before viewing.\r\n4) Request keyboard/mouse control only if genuinely needed — they can decline or press Leave anytime.", 600),
            launchProvide,
            provideNotice,
            finishProvide,
            SubHeading("Recovery & safety tips"),
            WrapLabel("• Never ask for someone's Windows password or OIDC tokens.\r\n• If the connection drops, do not expect Knock Knock to reconnect automatically.\r\n• Press Ctrl + Windows + Q to open Quick Assist directly if the protocol launch fails.", 600)
        });
        navPages[2] = providePage;
        contentHost.Controls.Add(providePage);

        // --- PAGE 3: QUICK ANSWERS ---
        answers.Dock = DockStyle.Fill;
        answers.Visible = false;
        navPages[3] = answers;
        contentHost.Controls.Add(answers);

        // --- PAGE 4: ACCOUNT (PLAIN-LANGUAGE + COLLAPSIBLE ADVANCED SETTINGS) ---
        var accountPage = CreatePage();
        var acctNotice = WrapLabel("Optional: signing in identifies you on this PC only. It never authorizes remote access to another computer.", 600);
        acctNotice.ForeColor = MutedInk;

        var oidcStatus = WrapLabel("", 600);
        var oidcHint = WrapLabel("", 600);
        oidcHint.ForeColor = MutedInk;
        var issuerBox = new TextBox { Width = 380, MaxLength = 256, AccessibleName = "OIDC Issuer HTTPS URL" };
        var clientIdBox = new TextBox { Width = 320, MaxLength = 128, AccessibleName = "OIDC public Client ID" };
        var oidcApplyBtn = SecondaryButton("Apply provider");
        var oidcSignInBtn = PrimaryButton("Sign in with browser");
        var oidcCancelBtn = SecondaryButton("Cancel sign-in");
        var oidcSwitchBtn = SecondaryButton("Switch account");
        var oidcSignOutBtn = SecondaryButton("Sign out");
        oidcSignInBtn.MinimumSize = new Size(165, 36);
        oidcCancelBtn.MinimumSize = new Size(118, 36);
        oidcSwitchBtn.MinimumSize = new Size(124, 36);
        oidcSignOutBtn.MinimumSize = new Size(92, 36);
        oidcCancelBtn.Enabled = false;

        var advancedToggleBtn = SecondaryButton("Show advanced provider settings");
        var advancedPanel = new FlowLayoutPanel {
            FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true,
            Visible = false, BackColor = BrandPaper, Padding = new Padding(12),
            Margin = new Padding(0, 6, 0, 10), BorderStyle = BorderStyle.FixedSingle
        };
        advancedPanel.Controls.AddRange(new Control[] {
            WrapLabel("For administrators or testers: configure an HTTPS OpenID Connect provider (Microsoft Entra ID, Google Identity, Keycloak, or Auth0) using Authorization Code + PKCE. No client secret is embedded.", 560),
            new Label { Text = "Provider Issuer URL (HTTPS)", AutoSize = true, Margin = new Padding(0, 6, 0, 2) }, issuerBox,
            new Label { Text = "Public Client ID", AutoSize = true, Margin = new Padding(0, 6, 0, 2) }, clientIdBox,
            oidcApplyBtn
        });
        advancedToggleBtn.Click += delegate {
            advancedPanel.Visible = !advancedPanel.Visible;
            advancedToggleBtn.Text = advancedPanel.Visible ? "Hide advanced provider settings" : "Show advanced provider settings";
        };

        string oidcPath = oidcSessionPath;
        var savedProv = OidcClient.LoadProviderConfig(oidcProviderPath);
        if (savedProv != null) {
            confirmedIssuer = savedProv.Issuer ?? "";
            confirmedClientId = savedProv.ClientId ?? "";
            issuerBox.Text = confirmedIssuer;
            clientIdBox.Text = confirmedClientId;
        }

        Action<AuthState, string> updateOidcUi = delegate(AuthState state, string detail) {
            authState = state;
            var sess = activeSession ?? OidcClient.LoadSession(oidcPath);
            bool hasProv = OidcClient.IsValidHttpsUrl(confirmedIssuer) && !String.IsNullOrWhiteSpace(confirmedClientId);
            if (state == AuthState.Authenticated && sess != null) {
                activeSession = sess;
                string name = !String.IsNullOrEmpty(sess.DisplayName) ? sess.DisplayName : sess.Subject;
                string acct = !String.IsNullOrEmpty(sess.Email) ? sess.Email : sess.Subject;
                DateTime expUtc;
                string expText = DateTime.TryParse(sess.ExpiresAtUtc, null, System.Globalization.DateTimeStyles.RoundtripKind, out expUtc)
                    ? expUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") + " local (" + expUtc.ToUniversalTime().ToString("HH:mm:ss") + " UTC)"
                    : sess.ExpiresAtUtc;
                oidcStatus.Text = "Signed in as " + name + " (" + acct + ")\r\nStatus: Authenticated  ·  Expires: " + expText;
                oidcSignInBtn.Text = "Reauthenticate";
                authTimer.Start();
            } else {
                if (state != AuthState.DiscoveringProvider && state != AuthState.WaitingForBrowser && state != AuthState.ValidatingIdentity) {
                    activeSession = null;
                    authTimer.Stop();
                }
                string friendly = state == AuthState.Expired ? "Session expired — please sign in again."
                    : state == AuthState.SignedOut ? (hasProv ? "Signed out. Ready to continue with your configured provider." : "Signed out. Configure a provider under Advanced settings if needed.")
                    : detail;
                oidcStatus.Text = "Status: " + state + "  ·  " + friendly;
                oidcSignInBtn.Text = hasProv ? "Continue with configured provider" : "Sign in with browser";
            }
            bool busy = state == AuthState.DiscoveringProvider || state == AuthState.WaitingForBrowser || state == AuthState.ValidatingIdentity || state == AuthState.SigningOut;
            oidcSignInBtn.Enabled = !busy;
            oidcSwitchBtn.Enabled = !busy;
            oidcApplyBtn.Enabled = !busy;
            oidcCancelBtn.Enabled = busy;
            oidcSignOutBtn.Enabled = busy || (sess != null && state != AuthState.SignedOut);
            UpdateHomeSummary();
        };

        Action<DateTime> checkAuthExpiry = delegate(DateTime nowUtc) {
            if (authState != AuthState.Authenticated) return;
            var sess = activeSession ?? OidcClient.LoadSession(oidcPath);
            if (sess == null || sess.IsExpired(nowUtc)) {
                OidcClient.ClearSession(oidcPath);
                activeSession = null;
                lastErrorCategory = "Oidc:SessionExpired";
                updateOidcUi(AuthState.Expired, "Active session expired. Sign in again to continue.");
            }
        };
        authTimer.Tick += delegate { checkAuthExpiry(DateTime.UtcNow); };

        Action refreshOidc = delegate {
            authState = AuthState.Initializing;
            var sess = OidcClient.LoadSession(oidcPath);
            var resolved = OidcClient.ResolveRestoredState(sess, confirmedIssuer, confirmedClientId, DateTime.UtcNow);
            if (resolved == AuthState.Expired) {
                OidcClient.ClearSession(oidcPath);
                activeSession = null;
                updateOidcUi(AuthState.Expired, "Previous session expired and was cleared.");
            } else if (resolved == AuthState.SignedOut) {
                if (sess != null) OidcClient.ClearSession(oidcPath);
                activeSession = null;
                updateOidcUi(AuthState.SignedOut, "Signed out.");
            } else {
                activeSession = sess;
                updateOidcUi(AuthState.Authenticated, "");
            }
        };

        Action applyProvider = delegate {
            if (signingInOidc) return;
            confirmedIssuer = OidcClient.NormalizeIssuer(issuerBox.Text);
            confirmedClientId = clientIdBox.Text.Trim();
            OidcClient.SaveProviderConfig(oidcProviderPath, confirmedIssuer, confirmedClientId);
            oidcHint.Text = "Provider configuration saved.";
            refreshOidc();
        };
        oidcApplyBtn.Click += delegate { applyProvider(); };

        Func<bool, System.Threading.Tasks.Task> startOidcFlow = async delegate(bool switchAccount) {
            if (signingInOidc) return;
            string issuer = OidcClient.NormalizeIssuer(issuerBox.Text);
            string cid = clientIdBox.Text.Trim();
            if (!OidcClient.IsValidHttpsUrl(issuer) || String.IsNullOrWhiteSpace(cid)) {
                advancedPanel.Visible = true;
                advancedToggleBtn.Text = "Hide advanced provider settings";
                lastErrorCategory = "Oidc:InvalidConfiguration";
                updateOidcUi(AuthState.Failed, "Enter an HTTPS provider address and Client ID in Advanced settings first.");
                return;
            }
            if (issuer != confirmedIssuer || cid != confirmedClientId) {
                confirmedIssuer = issuer;
                confirmedClientId = cid;
                OidcClient.SaveProviderConfig(oidcProviderPath, confirmedIssuer, confirmedClientId);
            }
            var priorSession = activeSession ?? OidcClient.LoadSession(oidcPath);
            if (priorSession != null && (OidcClient.NormalizeIssuer(priorSession.Issuer) != issuer || priorSession.ClientId != cid || priorSession.IsExpired(DateTime.UtcNow))) {
                OidcClient.ClearSession(oidcPath);
                priorSession = null;
                activeSession = null;
            }
            signingInOidc = true;
            var flowCts = new System.Threading.CancellationTokenSource();
            oidcLoginCts = flowCts;
            try {
                updateOidcUi(AuthState.DiscoveringProvider, "Connecting to identity provider…");
                using (var http = OidcClient.CreateHttpClient()) {
                    var meta = await OidcClient.DiscoverAsync(http, issuer, flowCts.Token);
                    using (var listener = new System.Net.HttpListener()) {
                        int port;
                        var sock = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
                        try {
                            sock.Start();
                            port = ((System.Net.IPEndPoint)sock.LocalEndpoint).Port;
                        } finally { sock.Stop(); }
                        string redirectUri = "http://127.0.0.1:" + port + "/callback/";
                        listener.Prefixes.Add(redirectUri);
                        listener.Start();
                        string state = OidcClient.RandomToken(24);
                        string nonce = OidcClient.RandomToken(24);
                        string verifier = OidcClient.RandomToken(32);
                        string challenge = OidcClient.ComputeCodeChallenge(verifier);
                        string authUrl = OidcClient.BuildAuthorizationUrl(meta.AuthorizationEndpoint, cid, redirectUri, state, nonce, challenge, switchAccount);
                        updateOidcUi(AuthState.WaitingForBrowser, "Waiting up to 120s for browser sign-in…");
                        Process.Start(new ProcessStartInfo(authUrl) { UseShellExecute = true });
                        var ctx = await OidcClient.WaitForCallbackAsync(listener, flowCts.Token, 120000);
                        string rawCode = ctx.Request.QueryString["code"];
                        string retState = ctx.Request.QueryString["state"];
                        string err = ctx.Request.QueryString["error"];
                        byte[] html = System.Text.Encoding.UTF8.GetBytes("<html><body><h3>Knock Knock</h3><p>Sign-in response received. You may close this tab.</p></body></html>");
                        ctx.Response.ContentLength64 = html.Length;
                        await ctx.Response.OutputStream.WriteAsync(html, 0, html.Length);
                        ctx.Response.Close();
                        updateOidcUi(AuthState.ValidatingIdentity, "Verifying identity token…");
                        bool consumed = false;
                        string code = OidcClient.ValidateCallback(rawCode, retState, err, state, ref consumed);
                        var sess = await OidcClient.ExchangeCodeAsync(http, meta, cid, code, redirectUri, verifier, nonce, DateTime.UtcNow, flowCts.Token);
                        OidcClient.SaveSession(oidcPath, sess);
                        activeSession = sess;
                        lastErrorCategory = "None";
                        oidcHint.Text = "";
                        updateOidcUi(AuthState.Authenticated, "");
                    }
                }
            } catch (OidcValidationException ex) {
                lastErrorCategory = "Oidc:" + ex.Reason;
                if (switchAccount && priorSession != null && !priorSession.IsExpired(DateTime.UtcNow)) {
                    activeSession = priorSession;
                    updateOidcUi(AuthState.Authenticated, "");
                    oidcHint.Text = "Account switch did not complete (" + ex.Reason + ") — existing session kept.";
                } else {
                    if (priorSession != null && priorSession.IsExpired(DateTime.UtcNow)) OidcClient.ClearSession(oidcPath);
                    AuthState next = ex.Reason == OidcFailureReason.Cancelled ? AuthState.Cancelled
                        : (ex.Reason == OidcFailureReason.TokenExpired ? AuthState.Expired : AuthState.Failed);
                    updateOidcUi(next, OidcClient.RedactSecrets(ex.Message));
                }
            } catch (OperationCanceledException) {
                lastErrorCategory = "Oidc:Cancelled";
                if (switchAccount && priorSession != null && !priorSession.IsExpired(DateTime.UtcNow)) {
                    activeSession = priorSession;
                    updateOidcUi(AuthState.Authenticated, "");
                    oidcHint.Text = "Account switch cancelled — existing session kept.";
                } else {
                    updateOidcUi(AuthState.Cancelled, "Sign-in cancelled.");
                }
            } catch (Exception ex) {
                lastErrorCategory = "Oidc:" + ex.GetType().Name;
                if (switchAccount && priorSession != null && !priorSession.IsExpired(DateTime.UtcNow)) {
                    activeSession = priorSession;
                    updateOidcUi(AuthState.Authenticated, "");
                    oidcHint.Text = "Account switch failed — existing session kept.";
                } else {
                    updateOidcUi(AuthState.Failed, OidcClient.RedactSecrets(ex.Message));
                }
            } finally {
                signingInOidc = false;
                if (oidcLoginCts == flowCts) oidcLoginCts = null;
                flowCts.Dispose();
            }
        };
        oidcSignInBtn.Click += async delegate { await startOidcFlow(false); };
        oidcSwitchBtn.Click += async delegate { await startOidcFlow(true); };
        oidcCancelBtn.Click += delegate {
            if (oidcLoginCts != null) {
                try { oidcLoginCts.Cancel(); }
                catch (ObjectDisposedException) {}
            }
        };
        oidcSignOutBtn.Click += delegate {
            updateOidcUi(AuthState.SigningOut, "Clearing local session…");
            if (oidcLoginCts != null) {
                try { oidcLoginCts.Cancel(); }
                catch (ObjectDisposedException) {}
            }
            activeSession = null;
            OidcClient.ClearSession(oidcPath);
            oidcHint.Text = "";
            updateOidcUi(AuthState.SignedOut, "Signed out. Local session cache cleared.");
        };
        EventHandler onProviderEdit = delegate {
            if (signingInOidc) return;
            bool dirty = OidcClient.NormalizeIssuer(issuerBox.Text) != confirmedIssuer || clientIdBox.Text.Trim() != confirmedClientId;
            oidcHint.Text = dirty ? "Unsaved provider edit — click Apply provider or Sign in to confirm." : "";
        };
        issuerBox.TextChanged += onProviderEdit;
        clientIdBox.TextChanged += onProviderEdit;

        var oidcBtnRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 4, 0, 4), Tag = "fullwidth" };
        oidcBtnRow.Controls.AddRange(new Control[] { oidcSignInBtn, oidcCancelBtn, oidcSwitchBtn, oidcSignOutBtn });

        // Local operator profile
        var profileStatus = WrapLabel("", 600);
        var userBox = new TextBox { Width = 260, MaxLength = 64, AccessibleName = "Operator username" };
        var passBox = new TextBox { Width = 260, MaxLength = 256, UseSystemPasswordChar = true, AccessibleName = "Local passphrase" };
        var signInBtn = PrimaryButton("Create local profile");
        var signOutBtn = SecondaryButton("Sign out");
        var deleteProfileBtn = SecondaryButton("Delete local profile");
        Action refreshProfile = delegate {
            string saved = profiles.RegisteredUsername();
            if (!String.IsNullOrEmpty(signedInUser)) {
                profileStatus.Text = "Signed in locally as: " + signedInUser + " (does not authorize remote access).";
                signInBtn.Text = "Unlock local profile";
                signOutBtn.Enabled = true;
            } else if (!String.IsNullOrEmpty(saved)) {
                profileStatus.Text = "Local profile locked (" + saved + "). Enter your passphrase to unlock.";
                signInBtn.Text = "Unlock local profile";
                if (String.IsNullOrEmpty(userBox.Text)) userBox.Text = saved;
                signOutBtn.Enabled = false;
            } else {
                profileStatus.Text = "No local operator profile saved. Registration is optional.";
                signInBtn.Text = "Create local profile";
                signOutBtn.Enabled = false;
            }
            deleteProfileBtn.Enabled = profiles.Exists();
            UpdateHomeSummary();
        };
        signInBtn.Click += delegate {
            string u = userBox.Text.Trim();
            string p = passBox.Text;
            passBox.Clear();
            if (profiles.Exists()) {
                if (profiles.Verify(u, p)) {
                    signedInUser = profiles.RegisteredUsername();
                    lastErrorCategory = "None";
                    refreshProfile();
                } else {
                    lastErrorCategory = "LocalProfile:InvalidCredentials";
                    profileStatus.Text = "Invalid username or passphrase for local profile.";
                }
            } else {
                if (profiles.Register(u, p)) {
                    signedInUser = u;
                    lastErrorCategory = "None";
                    refreshProfile();
                } else {
                    lastErrorCategory = "LocalProfile:ValidationFailed";
                    profileStatus.Text = "Enter a username (1-64 chars) and passphrase (at least 8 chars).";
                }
            }
        };
        signOutBtn.Click += delegate { signedInUser = null; passBox.Clear(); refreshProfile(); };
        deleteProfileBtn.Click += delegate {
            if (MessageBox.Show(this, "Delete the local DPAPI-encrypted operator profile from this Windows user account?",
                "Delete local profile", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            profiles.Delete();
            signedInUser = null;
            passBox.Clear();
            refreshProfile();
        };
        var localBtnRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 4, 0, 8), Tag = "fullwidth" };
        localBtnRow.Controls.AddRange(new Control[] { signInBtn, signOutBtn, deleteProfileBtn });

        refreshOidc();
        refreshProfile();

        accountPage.Controls.AddRange(new Control[] {
            Heading("Account"),
            acctNotice,
            SubHeading("Identity provider sign-in"),
            oidcStatus,
            oidcHint,
            oidcBtnRow,
            advancedToggleBtn,
            advancedPanel,
            SubHeading("Local offline profile"),
            WrapLabel("Protected with Windows DPAPI + PBKDF2 (100,000 iterations, atomic save). Never enter your Windows password.", 600),
            profileStatus,
            new Label { Text = "Username", AutoSize = true, Margin = new Padding(0, 4, 0, 2) }, userBox,
            new Label { Text = "Passphrase (8+ characters)", AutoSize = true, Margin = new Padding(0, 4, 0, 2) }, passBox,
            localBtnRow
        });
        navPages[4] = accountPage;
        contentHost.Controls.Add(accountPage);

        // --- PAGE 5: DIAGNOSTICS ---
        var diagPage = CreatePage();
        diagnosticsBox = new TextBox {
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            Width = 620, Height = 340, BackColor = BrandPaper,
            Font = monoFont, AccessibleName = "Sanitized diagnostics report", Tag = "fullwidth"
        };
        var runDiagBtn = PrimaryButton("Run Diagnostics");
        var copyDiagBtn = SecondaryButton("Copy Sanitized Report");
        var exportDiagBtn = SecondaryButton("Export Report");
        var diagStatus = WrapLabel("Ready. Reports are generated locally and never uploaded automatically.", 600);
        diagStatus.ForeColor = MutedInk;
        runDiagBtn.Click += delegate {
            RefreshDiagnostics();
            diagStatus.Text = "Diagnostics updated at " + DateTime.Now.ToString("HH:mm:ss") + " local time.";
        };
        copyDiagBtn.Click += delegate {
            if (String.IsNullOrEmpty(diagnosticsBox.Text)) RefreshDiagnostics();
            try {
                Clipboard.SetText(diagnosticsBox.Text);
                diagStatus.Text = "Sanitized report copied to clipboard.";
            } catch (ExternalException) {
                diagStatus.Text = "Clipboard unavailable. Select text and press Ctrl+C.";
            }
        };
        exportDiagBtn.Click += delegate {
            using (var sfd = new SaveFileDialog {
                Title = "Export sanitized diagnostics report",
                Filter = "Text report (*.txt)|*.txt|JSON report (*.json)|*.json",
                FileName = "knock-knock-diagnostics.txt"
            }) {
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                bool oidcConfigured = OidcClient.IsValidHttpsUrl(confirmedIssuer) && !String.IsNullOrWhiteSpace(confirmedClientId);
                var snap = LocalDiagnostics.Collect(IsQuickAssistAvailable(), profiles.Exists(), oidcConfigured, authState, lastErrorCategory, selfTestStatus);
                string body = sfd.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                    ? LocalDiagnostics.FormatJsonReport(snap)
                    : LocalDiagnostics.FormatTextReport(snap);
                File.WriteAllText(sfd.FileName, body, System.Text.Encoding.UTF8);
                diagStatus.Text = "Exported sanitized report to: " + Path.GetFileName(sfd.FileName);
            }
        };
        var diagBtns = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 4, 0, 6) };
        diagBtns.Controls.AddRange(new Control[] { runDiagBtn, copyDiagBtn, exportDiagBtn });
        diagPage.Controls.AddRange(new Control[] {
            Heading("Local Diagnostics"),
            WrapLabel("Inspect application health, OS compatibility, Quick Assist availability, memory usage, and auth state. Passwords, tokens, emails, and IP addresses are excluded.", 600),
            diagBtns,
            diagStatus,
            diagnosticsBox
        });
        navPages[5] = diagPage;
        contentHost.Controls.Add(diagPage);

        // --- PAGE 6: SETTINGS (TRAY + AUDIO + OPTIONAL LOCAL AI) ---
        var settingsPage = CreatePage();
        var speaker = PrimaryButton("Play test sound");
        speaker.Click += delegate { System.Media.SystemSounds.Asterisk.Play(); };
        var mic = SecondaryButton("Mic privacy settings");
        mic.Click += delegate { OpenUri("ms-settings:privacy-microphone", "Open Windows Settings > Privacy and security to check permissions."); };
        var soundBtns = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 4, 0, 6) };
        soundBtns.Controls.AddRange(new Control[] { speaker, mic });
        settingsPage.Controls.AddRange(new Control[] {
            Heading("Settings"),
            SubHeading("Window behavior"),
            minimizeToTray,
            WrapLabel("When enabled, minimizing Knock Knock moves it to the Windows system tray. Double-click the tray icon to restore.", 600),
            SubHeading("Audio checks"),
            WrapLabel("Play a local Windows alert sound or open microphone privacy settings. Knock Knock never captures microphone or camera audio.", 600),
            soundBtns,
            SubHeading("Optional local AI (Ollama)"),
            WrapLabel("Already running Ollama with gemma3:1b on 127.0.0.1:11434? Open the single-turn local question window. For zero-setup offline answers, use Quick Answers (Ctrl+F).", 600),
            help
        });
        navPages[6] = settingsPage;
        contentHost.Controls.Add(settingsPage);

        // --- PAGE 7: ABOUT ---
        var aboutPage = CreatePage();
        var repoBtn = SecondaryButton("Open GitHub repository");
        repoBtn.Click += delegate { OpenUri("https://github.com/Shashwatology/knock-knock", "Visit https://github.com/Shashwatology/knock-knock in your browser."); };
        aboutPage.Controls.AddRange(new Control[] {
            Heading("About Knock Knock"),
            WrapLabel("Knock Knock v0.8.0-preview.1  ·  Unsigned Windows preview\r\nYour computer is just a knock away.", 600),
            SubHeading("Important boundaries"),
            WrapLabel("• Remote screen sharing and keyboard/mouse control are currently delegated to Microsoft Quick Assist.\r\n• Independent remote desktop transport and enforced session expiry remain open under Issue #13.\r\n• Local reminders cannot disconnect Quick Assist.\r\n• Authentication identifies the local operator only and never authorizes remote device access.", 600),
            SubHeading("Open-source status"),
            WrapLabel("Repository: https://github.com/Shashwatology/knock-knock\r\nLicense: Pending maintainer selection (see CONTRIBUTING.md).", 600),
            repoBtn
        });
        navPages[7] = aboutPage;
        contentHost.Controls.Add(aboutPage);

        powerHandler = delegate(object s, Microsoft.Win32.PowerModeChangedEventArgs ev) {
            if (ev.Mode == Microsoft.Win32.PowerModes.Resume && IsHandleCreated && !IsDisposed) {
                BeginInvoke((Action)delegate { checkAuthExpiry(DateTime.UtcNow); });
            }
        };
        Microsoft.Win32.SystemEvents.PowerModeChanged += powerHandler;

        // Wire self-test handles
        testOidcSignInBtn = oidcSignInBtn;
        testOidcCancelBtn = oidcCancelBtn;
        testOidcSignOutBtn = oidcSignOutBtn;
        testOidcApplyBtn = oidcApplyBtn;
        testAdvancedToggleBtn = advancedToggleBtn;
        testAdvancedPanel = advancedPanel;
        testIssuerBox = issuerBox;
        testClientIdBox = clientIdBox;
        testOidcStatus = oidcStatus;
        testUpdateOidcUi = updateOidcUi;
        testCheckAuthExpiry = checkAuthExpiry;

        Activated += delegate { UpdateNetwork(); UpdateQuickAssistStatus(); checkAuthExpiry(DateTime.UtcNow); UpdateHomeSummary(); };
        Resize += delegate {
            if (minimizeToTray.Checked && WindowState == FormWindowState.Minimized) {
                Hide();
                ShowInTaskbar = false;
                if (!trayNotified) {
                    trayNotified = true;
                    tray.ShowBalloonTip(2500, "Knock Knock", "Running in the system tray. Double-click the icon to reopen.", ToolTipIcon.Info);
                }
            }
        };
        FormClosing += delegate(object sender, FormClosingEventArgs e) {
            if (deadline.HasValue && e.CloseReason == CloseReason.UserClosing)
                e.Cancel = MessageBox.Show(this, "Cancel this reminder and exit? Quick Assist will stay open.", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes;
            if (!e.Cancel && oidcLoginCts != null) {
                try { oidcLoginCts.Cancel(); }
                catch (ObjectDisposedException) {}
            }
        };

        clock.Text = FormatReminderSummary(null, null, DateTime.UtcNow, false, TimeZoneInfo.Local);
        UpdateNetwork();
        UpdateQuickAssistStatus();
        Instructions();
        NavigateTo(0);
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    static extern bool DestroyIcon(IntPtr handle);

    void InitTray(Bitmap source)
    {
        try {
            using (var small = new Bitmap(source, new Size(32, 32))) {
                IntPtr hIcon = small.GetHicon();
                try {
                    using (var temp = Icon.FromHandle(hIcon)) trayIcon = (Icon)temp.Clone();
                } finally { DestroyIcon(hIcon); }
            }
        } catch (Exception) { trayIcon = null; }
        tray.Icon = trayIcon ?? SystemIcons.Application;
        tray.Text = "Knock Knock — Attended support companion";
        var menu = new ContextMenuStrip();
        var openItem = new ToolStripMenuItem("Open Knock Knock");
        var statusItem = new ToolStripMenuItem("Reminder: Inactive") { Enabled = false };
        var exitItem = new ToolStripMenuItem("Exit");
        openItem.Click += delegate { RestoreFromTray(); };
        exitItem.Click += delegate { RestoreFromTray(); Close(); };
        menu.Opening += delegate {
            statusItem.Text = deadline.HasValue
                ? (reminderPaused ? "Reminder: Paused" : "Reminder: " + Remaining(deadline.Value, DateTime.UtcNow))
                : (reminderDue ? "Reminder: Due" : "Reminder: Inactive");
        };
        menu.Items.AddRange(new ToolStripItem[] { openItem, statusItem, new ToolStripSeparator(), exitItem });
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += delegate { RestoreFromTray(); };
        minimizeToTray.CheckedChanged += delegate { tray.Visible = minimizeToTray.Checked; };
    }

    void RestoreFromTray()
    {
        Show();
        ShowInTaskbar = true;
        WindowState = FormWindowState.Normal;
        Activate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) {
            if (powerHandler != null) {
                Microsoft.Win32.SystemEvents.PowerModeChanged -= powerHandler;
                powerHandler = null;
            }
            authTimer.Dispose();
            timer.Dispose();
            tray.Visible = false;
            if (tray.ContextMenuStrip != null) tray.ContextMenuStrip.Dispose();
            tray.Dispose();
            Icon = null;
            if (trayIcon != null) trayIcon.Dispose();
            headingFont.Dispose();
            subHeadingFont.Dispose();
            boldFont.Dispose();
            smallFont.Dispose();
            monoFont.Dispose();
            baseFont.Dispose();
        }
        base.Dispose(disposing);
    }

    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool selfTest = args.Length >= 1 && args[0] == "--self-test";
        string reportPath = null;
        if (selfTest && args.Length > 1) {
            if (args.Length != 3 || args[1] != "--test-report" || String.IsNullOrWhiteSpace(args[2]))
                return 18;
            reportPath = args[2];
        }
        string isolatedCache = selfTest
            ? Path.Combine(Path.GetTempPath(), "kk-ui-oidc-" + Guid.NewGuid().ToString("N") + ".dpapi")
            : null;
        string isolatedProv = selfTest
            ? Path.Combine(Path.GetTempPath(), "kk-ui-prov-" + Guid.NewGuid().ToString("N") + ".json")
            : null;
        try {
        using (var window = new Support(isolatedCache, isolatedProv)) {
            if (selfTest) {
                window.selfTestStatus = "Running self-test";
                var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                string[] expected = { "00:10", "00:15", "00:30", "01:00", "02:00", "06:00", "12:00", "24:00", "25:00", "48:00" };
                if (window.duration.Items.Count != expected.Length + 1 || Minutes.Length != expected.Length + 1) return 1;
                for (int i = 0; i < expected.Length; i++) {
                    var end = now.AddMinutes(Minutes[i]);
                    if (Remaining(end, now) != expected[i] + ":00 left" ||
                        Remaining(end, end.AddMilliseconds(-1)) != "00:00:01 left" ||
                        Remaining(end, end) != "Reminder due" ||
                        Remaining(end, end.AddHours(1)) != "Reminder due") return 2;
                }
                window.duration.SelectedIndex = Minutes.Length - 1;
                window.customMinutes.Value = 45;
                if (window.SelectedMinutes() != 45) return 9;
                string inactiveSummary = FormatReminderSummary(null, null, now, false, TimeZoneInfo.Utc);
                string activeSummary = FormatReminderSummary(now, now.AddMinutes(30), now, false, TimeZoneInfo.Utc);
                string pausedSummary = FormatReminderSummary(now, now.AddMinutes(30), now, true, TimeZoneInfo.Utc);
                string expiredSummary = FormatReminderSummary(now, now.AddMinutes(30), now.AddMinutes(30), false, TimeZoneInfo.Utc);
                if (!inactiveSummary.Contains("Inactive") || !inactiveSummary.Contains("UTC") ||
                    !activeSummary.Contains("Active") || !activeSummary.Contains("00:30:00 left") ||
                    !pausedSummary.Contains("Paused") || !expiredSummary.Contains("Due (expired)")) return 10;
                window.role.SelectedIndex = 1;
                if (!window.steps.Text.Contains("Help someone")) return 3;
                window.UpdateNetwork();
                if (!ModelChecks.Run()) return 4;
                window.Show();
                Application.DoEvents();
                if (!Answers.Check()) return 5;
                if (window.activeNavIndex != 0) return 7;
                window.NavigateTo(2);
                var msg = new Message();
                if (!window.ProcessCmdKey(ref msg, Keys.Control | Keys.F) || window.activeNavIndex != 3) return 6;
                window.NavigateTo(1);
                if (!window.CheckHandoff()) return 8;
                var t0 = DateTime.UtcNow;
                window.startedUtc = t0;
                window.deadline = t0.AddMinutes(10);
                window.TogglePauseReminder();
                if (!window.reminderPaused || !window.clock.Text.Contains("Paused")) return 11;
                window.TogglePauseReminder();
                if (window.reminderPaused || !window.clock.Text.Contains("Active")) return 11;
                window.TogglePauseReminder();
                if (!window.timer.Enabled || window.deadline != t0.AddMinutes(10)) return 12;
                window.deadline = DateTime.UtcNow.AddSeconds(-1);
                window.Tick();
                var afterExpiry = window.deadline;
                if (!window.reminderDue || afterExpiry.HasValue || window.timer.Enabled ||
                    !window.clock.Text.Contains("Due (expired)") || window.tray.Visible) return 12;
                window.ResetReminder();
                if (!ProfileStore.Check()) return 13;
                var launchTime = DateTime.UtcNow;
                if (!IsDuplicateLaunchWindow(launchTime, launchTime.AddSeconds(5)) ||
                    IsDuplicateLaunchWindow(launchTime, launchTime.AddSeconds(20))) return 14;
                if (!AuthTests.RunAll(reportPath)) return 15;
                using (var review = new SupportReview("Receive Assistance", false, true)) {
                    if (review.CancelButton == null || !review.Controls[0].Controls[1].Text.Contains("WARNING")) return 16;
                }
                if (!window.CheckAuthUiRecovery()) return 17;
                if (!LocalDiagnostics.Check()) return 19;
                if (!window.CheckNavigationAndAdvancedToggle()) return 20;
                return 0;
            }
            Application.Run(window);
        }
        } finally {
            if (!String.IsNullOrEmpty(isolatedCache) && File.Exists(isolatedCache))
                File.Delete(isolatedCache);
            if (!String.IsNullOrEmpty(isolatedProv) && File.Exists(isolatedProv))
                File.Delete(isolatedProv);
        }
        return 0;
    }
}
