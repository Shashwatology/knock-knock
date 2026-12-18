using System;
using System.Diagnostics;
using System.Drawing;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyVersion("0.3.0.0")]
[assembly: AssemblyProduct("Knock Knock")]
[assembly: AssemblyDescription("Attended support companion for Microsoft Quick Assist")]

internal sealed class Support : Form
{
    internal static readonly int[] Minutes = { 10, 15, 60, 120, 1440, 2880 };
    readonly ComboBox role = Choices("Your role", "Get help", "Give help");
    readonly ComboBox duration = Choices("Reminder duration", "10 min", "15 min", "1 hour", "2 hours", "24 hours", "48 hours");
    readonly Label steps = TextLine("", 78);
    readonly Label clock = TextLine("No reminder set", 34);
    readonly Label network = TextLine("", 32);
    readonly Button start = ActionButton("Start reminder");
    readonly Timer timer = new Timer { Interval = 1000 };
    DateTime? deadline;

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

    void Instructions()
    {
        steps.Text = role.SelectedIndex == 0
            ? "Get a code from a helper you trust. Enter it only in Quick Assist. Check the helper before allowing screen sharing. Keyboard and mouse control require separate approval."
            : "In Quick Assist, choose Help someone and sign in. Give the code directly to the owner. Wait for approval. Request control only if needed.";
    }

    void UpdateNetwork()
    {
        try {
            network.Text = NetworkInterface.GetIsNetworkAvailable()
                ? "Network adapter active. Internet reachability unverified."
                : "No active network adapter. Check Wi-Fi or Ethernet.";
        } catch (NetworkInformationException) { network.Text = "Network status unavailable."; }
    }

    void OpenAssistant(object sender, EventArgs args)
    {
        try {
            Process.Start(new ProcessStartInfo("ms-quick-assist://") { UseShellExecute = true });
        } catch (Exception ex) {
            if (!(ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException)) throw;
            MessageBox.Show(this, "Open Quick Assist from Start or press Ctrl + Windows + Q. If missing, use the Microsoft Store or contact your administrator.", Text);
        }
    }

    void ResetReminder()
    {
        deadline = null;
        timer.Stop();
        duration.Enabled = true;
        start.Text = "Start reminder";
        clock.Text = "No reminder set";
    }

    void Tick()
    {
        if (!deadline.HasValue) return;
        var now = DateTime.UtcNow;
        clock.Text = Remaining(deadline.Value, now);
        if (now < deadline.Value) return;
        ResetReminder();
        clock.Text = "Reminder due. Check Quick Assist.";
        MessageBox.Show(this, "Time is up. Select Leave in Quick Assist to end sharing. This reminder cannot disconnect anyone.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    static void OpenPrivacy(string uri)
    {
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) {
            MessageBox.Show("Open Windows Settings > Privacy and security to check permissions.");
        }
    }

    LocalHelp questions;

    internal Support()
    {
        Text = "Knock Knock | Attended support";
        Font = new Font("Segoe UI", 10);
        AutoScaleMode = AutoScaleMode.Font;
        AutoScroll = true;
        ClientSize = new Size(556, 754);
        BackColor = Color.FromArgb(250,249,246);
        ForeColor = Color.FromArgb(22,22,22);
        StartPosition = FormStartPosition.CenterScreen;
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, Padding = new Padding(20) };
        Controls.Add(panel);
        var title = TextLine("knock knock.", 60);
        title.Font = new Font("Segoe UI", 24, FontStyle.Bold);
        var launch = ActionButton("Open Quick Assist");
        launch.Click += OpenAssistant;
        role.SelectedIndexChanged += delegate { Instructions(); };
        timer.Tick += delegate { Tick(); };
        start.Click += delegate {
            if (deadline.HasValue) { ResetReminder(); return; }
            deadline = DateTime.UtcNow.AddMinutes(Minutes[duration.SelectedIndex]);
            duration.Enabled = false;
            start.Text = "Cancel reminder";
            timer.Start();
            Tick();
        };
        var help = ActionButton("Local questions");
        help.Click += delegate {
            if (questions == null || questions.IsDisposed) {
                questions = new LocalHelp();
                questions.Show(this);
            } else {
                questions.WindowState = FormWindowState.Normal;
                questions.Activate();
            }
        };
        var privacy = new FlowLayoutPanel { Width = 490, Height = 54 };
        var mic = ActionButton("Mic privacy settings");
        var camera = ActionButton("Camera privacy settings");
        mic.Click += delegate { OpenPrivacy("ms-settings:privacy-microphone"); };
        camera.Click += delegate { OpenPrivacy("ms-settings:privacy-webcam"); };
        privacy.Controls.AddRange(new Control[] { mic, camera });
        panel.Controls.AddRange(new Control[] { title, network, TextLine("1   Choose your role", 32), role, steps, launch,
            TextLine("Shortcut: Ctrl + Windows + Q. To stop sharing, choose Leave in Quick Assist.", 54),
            TextLine("2   Optional reminder", 32), duration, start, clock,
            TextLine("A reminder does not grant or end access. Closing Knock Knock cancels the reminder only. No connection codes are collected here.", 76), help, privacy });
        Activated += delegate { UpdateNetwork(); };
        FormClosing += delegate(object sender, FormClosingEventArgs e) {
            if (deadline.HasValue && e.CloseReason == CloseReason.UserClosing)
                e.Cancel = MessageBox.Show(this, "Cancel this reminder and exit? Quick Assist will stay open.", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes;
        };
        Instructions();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) timer.Dispose();
        base.Dispose(disposing);
    }

    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using (var window = new Support()) {
            if (args.Length == 1 && args[0] == "--self-test") {
                var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                string[] expected = { "00:10", "00:15", "01:00", "02:00", "24:00", "48:00" };
                if (window.duration.Items.Count != expected.Length || Minutes.Length != expected.Length) return 1;
                for (int i = 0; i < expected.Length; i++) {
                    var end = now.AddMinutes(Minutes[i]);
                    if (Remaining(end, now) != expected[i] + ":00 left" ||
                        Remaining(end, end.AddMilliseconds(-1)) != "00:00:01 left" ||
                        Remaining(end, end) != "Reminder due" ||
                        Remaining(end, end.AddHours(1)) != "Reminder due") return 2;
                }
                window.role.SelectedIndex = 1;
                if (!window.steps.Text.Contains("Help someone")) return 3;
                window.UpdateNetwork();
                if (!ModelChecks.Run()) return 4;
                return 0;
            }
            Application.Run(window);
        }
        return 0;
    }
}
