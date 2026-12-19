using System;
using System.Diagnostics;
using System.Drawing;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

[assembly: AssemblyVersion("0.8.0.0")]
[assembly: AssemblyProduct("Knock Knock")]
[assembly: AssemblyDescription("Attended support companion for Microsoft Quick Assist")]

internal sealed class Support : Form
{
    readonly Font baseFont = new Font("Segoe UI", 10);
    readonly Font headingFont = new Font("Segoe UI", 16, FontStyle.Bold);
    readonly ProfileStore profiles = new ProfileStore(ProfileStore.DefaultPath());
    string signedInUser;
    DateTime? lastLaunchUtc;
    bool signingInOidc;
    AuthState authState = AuthState.Initializing;
    System.Threading.CancellationTokenSource oidcLoginCts;
    Button testOidcSignInBtn, testOidcCancelBtn, testOidcSignOutBtn, testOidcApplyBtn;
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
    readonly ComboBox role = Choices("Assistance role", "Receive Assistance (Get help)", "Provide Assistance (Give help)");
    readonly ComboBox duration = Choices("Reminder duration",
        "10 min", "15 min", "30 min", "1 hour", "2 hours", "6 hours",
        "12 hours", "24 hours", "25 hours", "48 hours", "Custom (minutes)");
    readonly NumericUpDown customMinutes = new NumericUpDown {
        AccessibleName = "Custom duration in minutes", Minimum = 1, Maximum = 10080, Value = 45,
        Width = 110, Visible = false
    };
    readonly Label steps = TextLine("", 78);
    readonly Label qaStatus = TextLine("", 32);
    readonly Label clock = TextLine("Reminder status: Inactive", 72);
    readonly Label network = TextLine("", 32);
    readonly Button start = ActionButton("Start reminder");
    readonly Button pauseReminder = ActionButton("Pause reminder");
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

    static ComboBox Choices(string name, params string[] items)
    {
        var box = new ComboBox { AccessibleName = name, DropDownStyle = ComboBoxStyle.DropDownList, Width = 210 };
        box.Items.AddRange(items);
        box.SelectedIndex = 0;
        return box;
    }

    static Label TextLine(string text, int height)
    {
        return new Label { Text = text, Width = 486, Height = height,
            TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
    }

    static Button ActionButton(string text)
    {
        return new Button { Text = text, Width = 235, Height = 44, FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(255,207,0), ForeColor = Color.Black };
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
            network.Text = NetworkInterface.GetIsNetworkAvailable()
                ? "Network adapter active. Internet reachability unverified."
                : "No active network adapter. Check Wi-Fi or Ethernet.";
        } catch (NetworkInformationException) { network.Text = "Network status unavailable."; }
    }

    readonly Button launch = ActionButton("Review and open");
    readonly Button help = ActionButton("Open local AI");
    readonly Button finish = ActionButton("Resume local AI");
    readonly Label notice = TextLine("Opening Quick Assist requires confirmation every time.", 62);
    readonly Label footer = TextLine("No microphone or camera capture in Knock Knock.", 46);
    bool reviewing;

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
        qaStatus.Text = IsQuickAssistAvailable()
            ? "Quick Assist: Registered on this Windows PC (ms-quick-assist://)."
            : "Quick Assist: Not detected in registry. Install from Microsoft Store or press Ctrl + Windows + Q.";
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

    void ReviewLaunch(Func<bool> confirm, Func<bool> open)
    {
        if (reviewing) return;
        reviewing = true;
        launch.Enabled = false;
        notice.Text = "Awaiting local confirmation…";
        try {
            if (!confirm()) {
                notice.Text = "Cancelled. No external application was launched.";
                return;
            }
            help.Enabled = false;
            finish.Visible = true;
            footer.Text = "Local AI paused in this window. To end sharing, choose Leave in Quick Assist.";
            if (questions != null && !questions.IsDisposed) {
                questions.Close();
                if (!questions.IsDisposed) {
                    notice.Text = "Cancelled: could not close local questions. Quick Assist was not opened.";
                    return;
                }
            }
            questions = null;
            bool launched = open();
            if (launched) lastLaunchUtc = DateTime.UtcNow;
            notice.Text = launched
                ? "External assistance application launched (session status unavailable). Check Quick Assist for approval and click Leave there to disconnect."
                : "Launch failed. Press Ctrl + Windows + Q to open Quick Assist directly, or install it from Microsoft Store. Local AI remains paused until you resume it.";
        } finally {
            reviewing = false;
            launch.Enabled = true;
        }
    }

    void ResumeQuestions(Func<bool> confirm)
    {
        if (reviewing || help.Enabled || !confirm()) return;
        help.Enabled = true;
        finish.Visible = false;
        notice.Text = "Local AI available. Knock Knock cannot verify Quick Assist session status.";
        footer.Text = "No microphone or camera capture in Knock Knock.";
    }

    bool CheckAuthUiRecovery()
    {
        int prevTab = sections.SelectedIndex;
        sections.SelectedIndex = 3;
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

            // Logout during active login attempt cancels token and returns cleanly to SignedOut.
            using (var cts2 = new System.Threading.CancellationTokenSource()) {
                oidcLoginCts = cts2;
                signingInOidc = true;
                testUpdateOidcUi(AuthState.WaitingForBrowser, "Waiting…");
                testOidcSignOutBtn.PerformClick();
                if (!cts2.IsCancellationRequested || authState != AuthState.SignedOut) return false;
                signingInOidc = false;
                oidcLoginCts = null;
            }

            // Active session expiration while app stays open + non-destructive provider editing + confirmed mismatch invalidation.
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

            // Normal typing in issuerBox does not destroy valid cached session before Apply.
            testIssuerBox.Text = "https://typing-in-progress.example.test";
            if (authState != AuthState.Authenticated || OidcClient.LoadSession(oidcSessionPath) == null) return false;

            // Confirming a different provider invalidates incompatible cached session.
            testOidcApplyBtn.PerformClick();
            if (authState != AuthState.SignedOut || OidcClient.LoadSession(oidcSessionPath) != null) return false;

            // Active expiration transitions Authenticated -> Expired and removes cache.
            OidcClient.SaveSession(oidcSessionPath, liveSess);
            activeSession = liveSess;
            testUpdateOidcUi(AuthState.Authenticated, "");
            testCheckAuthExpiry(DateTime.UtcNow.AddMinutes(20));
            if (authState != AuthState.Expired || OidcClient.LoadSession(oidcSessionPath) != null || authTimer.Enabled) return false;

            testUpdateOidcUi(AuthState.SignedOut, "Signed out.");
            return authState == AuthState.SignedOut && testOidcSignInBtn.Enabled && !testOidcCancelBtn.Enabled;
        } finally {
            sections.SelectedIndex = prevTab;
        }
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
    }

    void Tick()
    {
        if (!deadline.HasValue) return;
        var now = DateTime.UtcNow;
        if (now < deadline.Value) {
            if (!reminderPaused) clock.Text = FormatReminderSummary(startedUtc, deadline, now, false, TimeZoneInfo.Local);
            return;
        }
        bool muted = reminderPaused;
        var endedStart = startedUtc;
        var endedDeadline = deadline;
        ResetReminder();
        clock.Text = FormatReminderSummary(endedStart, endedDeadline, now, false, TimeZoneInfo.Local);
        reminderDue = true;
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
    }

    static void OpenPrivacy(string uri)
    {
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) {
            MessageBox.Show("Open Windows Settings > Privacy and security to check permissions.");
        }
    }

    LocalHelp questions;

    readonly TabControl sections = new TabControl { Dock = DockStyle.Fill, Padding = new Point(16,8) };
    readonly Answers answers = new Answers();

    static FlowLayoutPanel Page(TabPage tab)
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, Padding = new Padding(18), BackColor = Color.White };
        tab.Controls.Add(panel);
        panel.Resize += delegate {
            foreach (Control child in panel.Controls) {
                if (child is Label) child.Width = Math.Max(270, panel.ClientSize.Width - 62);
            }
        };
        return panel;
    }

    Label Heading(string title)
    {
        var line = TextLine(title, 50);
        line.Font = headingFont;
        return line;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.F)) {
            sections.SelectedIndex = 1;
            answers.SearchFocus();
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
        MinimumSize = new Size(560, 530);
        ClientSize = new Size(730, 720);
        BackColor = Color.FromArgb(250,249,246);
        ForeColor = Color.FromArgb(22,22,22);
        StartPosition = FormStartPosition.CenterScreen;
        var shell = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, Padding = new Padding(14) };
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute,80));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 1, ColumnCount = 2 };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,222));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        var logo = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, AccessibleName = "Knock Knock" };
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("brand.png"))
        using (var bitmap = Image.FromStream(stream)) {
            logo.Image = new Bitmap(bitmap);
            InitTray((Bitmap)logo.Image);
            if (trayIcon != null) Icon = trayIcon;
        }
        logo.Disposed += delegate { logo.Image.Dispose(); };
        header.Controls.Add(logo,0,0);
        var tag = TextLine("Your computer is just a knock away.",48);
        tag.Dock = DockStyle.Fill;
        tag.TextAlign = ContentAlignment.MiddleRight;
        header.Controls.Add(tag,1,0);
        var library = new TabPage("Quick Answers") { BackColor = Color.White };
        library.Controls.Add(answers);
        var support = new TabPage("Get or give help");
        var tools = new TabPage("Audio & AI");
        var security = new TabPage("Security & Profile");
        sections.AccessibleName = "Main sections";
        sections.TabPages.AddRange(new [] { support, library, tools, security });
        sections.SelectedIndex = 0;
        shell.Controls.Add(header,0,0);
        shell.Controls.Add(sections,0,1);
        footer.Dock = DockStyle.Fill;
        shell.Controls.Add(footer,0,2);
        Controls.Add(shell);
        var panel = Page(support);
        finish.Visible = false;
        finish.BackColor = Color.White;
        finish.Click += delegate {
            ResumeQuestions(delegate {
                return MessageBox.Show(this,
                    "Any active viewer may see your questions. Have you left Quick Assist or verified that sharing is off?",
                    "Resume local AI?", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2) == DialogResult.Yes;
            });
        };
        launch.Click += delegate { ReviewLaunch(ConfirmLaunch, RequestLaunch); };
        role.SelectedIndexChanged += delegate { Instructions(); };
        duration.SelectedIndexChanged += delegate {
            customMinutes.Visible = duration.SelectedIndex == Minutes.Length - 1;
        };
        timer.Tick += delegate { Tick(); };
        pauseReminder.Visible = false;
        pauseReminder.BackColor = Color.White;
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
        var speaker = ActionButton("Play test sound");
        speaker.Click += delegate { System.Media.SystemSounds.Asterisk.Play(); };
        var mic = ActionButton("Mic privacy settings");
        mic.BackColor = Color.White;
        mic.Click += delegate { OpenPrivacy("ms-settings:privacy-microphone"); };
        var sound = Page(tools);
        sound.Controls.AddRange(new Control[] {
            Heading("Check your speakers"),
            TextLine("Play the Windows alert sound on this laptop. If you hear nothing, check the output device, volume and sound scheme.", 72),
            speaker,
            TextLine("For a conversation, agree on a separate voice call. The button below opens Windows Settings only.", 65),
            mic, Heading("Optional local AI"),
            TextLine("Already using Ollama with gemma3:1b? Ask a question and choose whether to hear the answer. For built-in explanations, use Quick Answers.", 88),
            help
        });
        var secPage = Page(security);
        var profileStatus = TextLine("", 44);
        var userBox = new TextBox { Width = 240, MaxLength = 64, AccessibleName = "Operator username" };
        var passBox = new TextBox { Width = 240, MaxLength = 256, UseSystemPasswordChar = true, AccessibleName = "Local passphrase" };
        var signInBtn = ActionButton("Sign in / Register");
        var signOutBtn = ActionButton("Sign out");
        var deleteProfileBtn = ActionButton("Delete local profile");
        signOutBtn.BackColor = Color.White;
        deleteProfileBtn.BackColor = Color.White;
        Action refreshProfile = delegate {
            string saved = profiles.RegisteredUsername();
            if (!String.IsNullOrEmpty(signedInUser)) {
                profileStatus.Text = "Signed in locally as: " + signedInUser + " (does not authorize remote access).";
                signOutBtn.Enabled = true;
            } else if (!String.IsNullOrEmpty(saved)) {
                profileStatus.Text = "Local profile locked (" + saved + "). Enter passphrase to sign in.";
                if (String.IsNullOrEmpty(userBox.Text)) userBox.Text = saved;
                signOutBtn.Enabled = false;
            } else {
                profileStatus.Text = "No local operator profile saved. Registration is optional.";
                signOutBtn.Enabled = false;
            }
            deleteProfileBtn.Enabled = profiles.Exists();
        };
        signInBtn.Click += delegate {
            string u = userBox.Text.Trim();
            string p = passBox.Text;
            passBox.Clear();
            if (profiles.Exists()) {
                if (profiles.Verify(u, p)) {
                    signedInUser = profiles.RegisteredUsername();
                    refreshProfile();
                } else {
                    profileStatus.Text = "Invalid username or passphrase for local profile.";
                }
            } else {
                if (profiles.Register(u, p)) {
                    signedInUser = u;
                    refreshProfile();
                } else {
                    profileStatus.Text = "Enter a username (1-64 chars) and passphrase (at least 8 chars).";
                }
            }
        };
        signOutBtn.Click += delegate {
            signedInUser = null;
            passBox.Clear();
            refreshProfile();
        };
        deleteProfileBtn.Click += delegate {
            if (MessageBox.Show(this, "Delete the local DPAPI-encrypted operator profile from this Windows user account?",
                "Delete local profile", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            profiles.Delete();
            signedInUser = null;
            passBox.Clear();
            refreshProfile();
        };
        refreshProfile();
        secPage.Controls.AddRange(new Control[] {
            Heading("Local operator profile"),
            TextLine("Protected locally with Windows DPAPI + PBKDF2 (100,000 iterations). Never enter your Windows account password. Signing in does NOT grant remote access.", 76),
            profileStatus,
            new Label { Text = "Username", AutoSize = true }, userBox,
            new Label { Text = "Passphrase (8+ characters)", AutoSize = true }, passBox,
            signInBtn, signOutBtn, deleteProfileBtn,
            Heading("OIDC / PKCE sign-in (optional)")
        });
        var oidcStatus = TextLine("", 72);
        var oidcHint = TextLine("", 28);
        var issuerBox = new TextBox { Width = 340, MaxLength = 256, AccessibleName = "OIDC Issuer HTTPS URL" };
        var clientIdBox = new TextBox { Width = 280, MaxLength = 128, AccessibleName = "OIDC public Client ID" };
        var oidcApplyBtn = ActionButton("Apply provider");
        var oidcSignInBtn = ActionButton("Sign in with browser (PKCE)");
        var oidcCancelBtn = ActionButton("Cancel sign-in");
        var oidcSwitchBtn = ActionButton("Switch account");
        var oidcSignOutBtn = ActionButton("Sign out OIDC");
        oidcApplyBtn.BackColor = Color.White;
        oidcCancelBtn.BackColor = Color.White;
        oidcSwitchBtn.BackColor = Color.White;
        oidcSignOutBtn.BackColor = Color.White;
        oidcCancelBtn.Enabled = false;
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
            if (state == AuthState.Authenticated && sess != null) {
                activeSession = sess;
                string name = !String.IsNullOrEmpty(sess.DisplayName) ? sess.DisplayName : sess.Subject;
                string acct = !String.IsNullOrEmpty(sess.Email) ? sess.Email : sess.Subject;
                DateTime expUtc;
                string expText = DateTime.TryParse(sess.ExpiresAtUtc, null, System.Globalization.DateTimeStyles.RoundtripKind, out expUtc)
                    ? expUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") + " local (" + expUtc.ToUniversalTime().ToString("HH:mm:ss") + " UTC)"
                    : sess.ExpiresAtUtc;
                oidcStatus.Text = "State: Authenticated  |  Account: " + name + " (" + acct + ")\r\nProvider: " + sess.Issuer + "\r\nExpires: " + expText + "  (Does not authorize remote access)";
                authTimer.Start();
            } else {
                if (state != AuthState.DiscoveringProvider && state != AuthState.WaitingForBrowser && state != AuthState.ValidatingIdentity) {
                    activeSession = null;
                    authTimer.Stop();
                }
                oidcStatus.Text = "State: " + state + "  ·  " + detail;
            }
            bool busy = state == AuthState.DiscoveringProvider || state == AuthState.WaitingForBrowser || state == AuthState.ValidatingIdentity || state == AuthState.SigningOut;
            oidcSignInBtn.Enabled = !busy;
            oidcSwitchBtn.Enabled = !busy;
            oidcApplyBtn.Enabled = !busy;
            oidcCancelBtn.Enabled = busy;
            oidcSignOutBtn.Enabled = busy || (sess != null && state != AuthState.SignedOut);
        };
        Action<DateTime> checkAuthExpiry = delegate(DateTime nowUtc) {
            if (authState != AuthState.Authenticated) return;
            var sess = activeSession ?? OidcClient.LoadSession(oidcPath);
            if (sess == null || sess.IsExpired(nowUtc)) {
                OidcClient.ClearSession(oidcPath);
                activeSession = null;
                updateOidcUi(AuthState.Expired, "Active OIDC session expired. Reauthenticate to continue.");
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
                updateOidcUi(AuthState.Expired, "Previous session expired and was cleared. Reauthenticate to continue.");
            } else if (resolved == AuthState.SignedOut) {
                if (sess != null) OidcClient.ClearSession(oidcPath);
                activeSession = null;
                updateOidcUi(AuthState.SignedOut, "Configure an HTTPS OIDC Issuer and public Client ID (PKCE, no client secret).");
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
                updateOidcUi(AuthState.Failed, "Missing/invalid configuration: enter an HTTPS Issuer URL and public Client ID.");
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
                updateOidcUi(AuthState.DiscoveringProvider, "Discovering OpenID Connect metadata…");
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
                        updateOidcUi(AuthState.ValidatingIdentity, "Validating RS256 ID token signature and claims…");
                        bool consumed = false;
                        string code = OidcClient.ValidateCallback(rawCode, retState, err, state, ref consumed);
                        var sess = await OidcClient.ExchangeCodeAsync(http, meta, cid, code, redirectUri, verifier, nonce, DateTime.UtcNow, flowCts.Token);
                        OidcClient.SaveSession(oidcPath, sess);
                        activeSession = sess;
                        oidcHint.Text = "";
                        updateOidcUi(AuthState.Authenticated, "");
                    }
                }
            } catch (OidcValidationException ex) {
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
                if (switchAccount && priorSession != null && !priorSession.IsExpired(DateTime.UtcNow)) {
                    activeSession = priorSession;
                    updateOidcUi(AuthState.Authenticated, "");
                    oidcHint.Text = "Account switch cancelled — existing session kept.";
                } else {
                    updateOidcUi(AuthState.Cancelled, "Sign-in cancelled.");
                }
            } catch (Exception ex) {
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
            updateOidcUi(AuthState.SigningOut, "Clearing local OIDC session…");
            if (oidcLoginCts != null) {
                try { oidcLoginCts.Cancel(); }
                catch (ObjectDisposedException) {}
            }
            activeSession = null;
            OidcClient.ClearSession(oidcPath);
            oidcHint.Text = "";
            updateOidcUi(AuthState.SignedOut, "Signed out. Local OIDC session cache cleared.");
        };
        EventHandler onProviderEdit = delegate {
            if (signingInOidc) return;
            bool dirty = OidcClient.NormalizeIssuer(issuerBox.Text) != confirmedIssuer || clientIdBox.Text.Trim() != confirmedClientId;
            oidcHint.Text = dirty ? "Unsaved provider edit — click Apply provider or Sign in to confirm." : "";
        };
        issuerBox.TextChanged += onProviderEdit;
        clientIdBox.TextChanged += onProviderEdit;
        refreshOidc();
        powerHandler = delegate(object s, Microsoft.Win32.PowerModeChangedEventArgs ev) {
            if (ev.Mode == Microsoft.Win32.PowerModes.Resume && IsHandleCreated && !IsDisposed) {
                BeginInvoke((Action)delegate { checkAuthExpiry(DateTime.UtcNow); });
            }
        };
        Microsoft.Win32.SystemEvents.PowerModeChanged += powerHandler;
        testOidcSignInBtn = oidcSignInBtn;
        testOidcCancelBtn = oidcCancelBtn;
        testOidcSignOutBtn = oidcSignOutBtn;
        testOidcApplyBtn = oidcApplyBtn;
        testIssuerBox = issuerBox;
        testClientIdBox = clientIdBox;
        testOidcStatus = oidcStatus;
        testUpdateOidcUi = updateOidcUi;
        testCheckAuthExpiry = checkAuthExpiry;
        secPage.Controls.AddRange(new Control[] {
            TextLine("Connect an external OpenID Connect provider (e.g. Microsoft Entra ID, Google, Keycloak, Auth0) using OAuth 2.0 Authorization Code + PKCE. No client secret is embedded.", 64),
            oidcStatus, oidcHint,
            new Label { Text = "OIDC Issuer (HTTPS)", AutoSize = true }, issuerBox,
            new Label { Text = "Public Client ID", AutoSize = true }, clientIdBox,
            oidcApplyBtn, oidcSignInBtn, oidcCancelBtn, oidcSwitchBtn, oidcSignOutBtn
        });
        panel.Controls.AddRange(new Control[] {
            Heading("Attended support"), network, qaStatus, role, steps, launch,
            notice, finish,
            Heading("Reminder only"), duration, customMinutes, start, pauseReminder, clock,
            TextLine("A reminder cannot grant or end access. Closing Knock Knock cancels the reminder.", 60),
            minimizeToTray
        });
        Activated += delegate { UpdateNetwork(); UpdateQuickAssistStatus(); checkAuthExpiry(DateTime.UtcNow); };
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
        UpdateQuickAssistStatus();
        Instructions();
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
            ? System.IO.Path.Combine(System.IO.Path.GetTempPath(), "kk-ui-oidc-" + Guid.NewGuid().ToString("N") + ".dpapi")
            : null;
        string isolatedProv = selfTest
            ? System.IO.Path.Combine(System.IO.Path.GetTempPath(), "kk-ui-prov-" + Guid.NewGuid().ToString("N") + ".json")
            : null;
        try {
        using (var window = new Support(isolatedCache, isolatedProv)) {
            if (selfTest) {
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
                if (window.sections.SelectedIndex != 0) return 7;
                window.sections.SelectedIndex = 2;
                var msg = new Message();
                if (!window.ProcessCmdKey(ref msg, Keys.Control | Keys.F) || window.sections.SelectedIndex != 1) return 6;
                window.sections.SelectedIndex = 0;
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
                return 0;
            }
            Application.Run(window);
        }
        } finally {
            if (!String.IsNullOrEmpty(isolatedCache) && System.IO.File.Exists(isolatedCache))
                System.IO.File.Delete(isolatedCache);
            if (!String.IsNullOrEmpty(isolatedProv) && System.IO.File.Exists(isolatedProv))
                System.IO.File.Delete(isolatedProv);
        }
        return 0;
    }
}
