using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal sealed class DiagnosticsSnapshot
{
    public string generatedUtc { get; set; }
    public string product { get; set; }
    public string version { get; set; }
    public string clrVersion { get; set; }
    public string buildMode { get; set; }
    public string osVersion { get; set; }
    public string osArchitecture { get; set; }
    public string displayInfo { get; set; }
    public bool quickAssistRegistered { get; set; }
    public bool networkAdapterActive { get; set; }
    public bool localProfileConfigured { get; set; }
    public bool oidcProviderConfigured { get; set; }
    public string authState { get; set; }
    public string lastErrorCategory { get; set; }
    public double workingSetMB { get; set; }
    public double privateMemoryMB { get; set; }
    public int handleCount { get; set; }
    public int threadCount { get; set; }
    public string authenticodeStatus { get; set; }
    public string selfTestStatus { get; set; }
}

internal static class LocalDiagnostics
{
    internal static string DetectAuthenticodeStatus(string exePath)
    {
        try {
            if (String.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return "Unknown";
            X509Certificate cert = X509Certificate.CreateFromSignedFile(exePath);
            cert.Dispose();
            return "Signed (certificate present; trust chain not checked here)";
        } catch (System.Security.Cryptography.CryptographicException) {
            return "Unsigned (preview build)";
        } catch (Exception) {
            return "Unavailable";
        }
    }

    internal static string SafeErrorCategory(string rawCategory)
    {
        if (String.IsNullOrWhiteSpace(rawCategory)) return "None";
        string clean = OidcClient.RedactSecrets(rawCategory).Trim();
        // Strip potential email addresses or long free-text payloads.
        clean = System.Text.RegularExpressions.Regex.Replace(clean, @"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", "[REDACTED_EMAIL]");
        if (clean.Length > 80) clean = clean.Substring(0, 80);
        return clean;
    }

    internal static string DisplaySummary()
    {
        try {
            Rectangle bounds = Screen.PrimaryScreen.Bounds;
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) {
                int pct = (int)Math.Round(g.DpiX / 96.0 * 100.0);
                return bounds.Width + "x" + bounds.Height + " (" + pct + "% DPI scaling)";
            }
        } catch (Exception) {
            return "Unavailable";
        }
    }

    internal static string DetectOsVersion()
    {
        try {
            using (var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")) {
                if (key != null) {
                    string buildStr = Convert.ToString(key.GetValue("CurrentBuild", "")).Trim();
                    string ubr = Convert.ToString(key.GetValue("UBR", "")).Trim();
                    string displayVer = Convert.ToString(key.GetValue("DisplayVersion", "")).Trim();
                    int buildNum;
                    string family = (Int32.TryParse(buildStr, out buildNum) && buildNum >= 22000) ? "Windows 11" : "Windows 10/older";
                    if (!String.IsNullOrEmpty(buildStr))
                        return family + (String.IsNullOrEmpty(displayVer) ? "" : " " + displayVer) +
                            " (Build " + buildStr + (String.IsNullOrEmpty(ubr) ? "" : "." + ubr) + ")";
                }
            }
        } catch (Exception) {}
        return Environment.OSVersion.VersionString;
    }

    internal static DiagnosticsSnapshot Collect(
        bool quickAssistRegistered,
        bool localProfileConfigured,
        bool oidcProviderConfigured,
        AuthState authState,
        string lastErrorCategory,
        string selfTestStatus)
    {
        string exePath = "";
        string version = "0.8.0.0";
        try {
            Assembly asm = Assembly.GetExecutingAssembly();
            exePath = asm.Location;
            version = asm.GetName().Version.ToString();
        } catch (Exception) {}

        bool netActive = false;
        try { netActive = NetworkInterface.GetIsNetworkAvailable(); }
        catch (Exception) {}

        double wsMB = 0;
        double privMB = 0;
        int handles = 0;
        int threads = 0;
        try {
            using (var proc = Process.GetCurrentProcess()) {
                wsMB = Math.Round(proc.WorkingSet64 / (1024.0 * 1024.0), 2);
                privMB = Math.Round(proc.PrivateMemorySize64 / (1024.0 * 1024.0), 2);
                handles = proc.HandleCount;
                threads = proc.Threads.Count;
            }
        } catch (Exception) {}

        return new DiagnosticsSnapshot {
            generatedUtc = DateTime.UtcNow.ToString("o"),
            product = "Knock Knock",
            version = version,
            clrVersion = Environment.Version.ToString(),
            buildMode = Environment.Is64BitProcess ? "64-bit process (AnyCPU)" : "32-bit process (AnyCPU)",
            osVersion = DetectOsVersion(),
            osArchitecture = Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit",
            displayInfo = DisplaySummary(),
            quickAssistRegistered = quickAssistRegistered,
            networkAdapterActive = netActive,
            localProfileConfigured = localProfileConfigured,
            oidcProviderConfigured = oidcProviderConfigured,
            authState = authState.ToString(),
            lastErrorCategory = SafeErrorCategory(lastErrorCategory),
            workingSetMB = wsMB,
            privateMemoryMB = privMB,
            handleCount = handles,
            threadCount = threads,
            authenticodeStatus = DetectAuthenticodeStatus(exePath),
            selfTestStatus = String.IsNullOrWhiteSpace(selfTestStatus) ? "Not run in this GUI session" : selfTestStatus
        };
    }

    internal static string FormatTextReport(DiagnosticsSnapshot s)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Knock Knock — Sanitized Local Diagnostics Report");
        sb.AppendLine("Generated (UTC):        " + s.generatedUtc);
        sb.AppendLine("Product / Version:      " + s.product + " " + s.version);
        sb.AppendLine("Build / Runtime:        " + s.buildMode + " | CLR " + s.clrVersion);
        sb.AppendLine("Code Signing:           " + s.authenticodeStatus);
        sb.AppendLine("Operating System:       " + s.osVersion + " (" + s.osArchitecture + ")");
        sb.AppendLine("Primary Display:        " + s.displayInfo);
        sb.AppendLine("Quick Assist Registry:  " + (s.quickAssistRegistered ? "Detected (ms-quick-assist://)" : "Not detected"));
        sb.AppendLine("Network Adapter:        " + (s.networkAdapterActive ? "Active (Internet reachability unverified)" : "No active adapter"));
        sb.AppendLine("Local Profile Saved:    " + (s.localProfileConfigured ? "Yes (DPAPI protected)" : "No"));
        sb.AppendLine("OIDC Provider Config:   " + (s.oidcProviderConfigured ? "Configured (details omitted)" : "Not configured"));
        sb.AppendLine("Authentication State:   " + s.authState);
        sb.AppendLine("Last Error Category:    " + s.lastErrorCategory);
        sb.AppendLine("Memory (Working Set):   " + s.workingSetMB.ToString("0.00") + " MB");
        sb.AppendLine("Memory (Private):       " + s.privateMemoryMB.ToString("0.00") + " MB");
        sb.AppendLine("Handles / Threads:      " + s.handleCount + " / " + s.threadCount);
        sb.AppendLine("Self-Test Status:       " + s.selfTestStatus);
        sb.AppendLine();
        sb.AppendLine("Privacy notice: No passwords, tokens, emails, IP addresses, or files are included.");
        sb.AppendLine("Reports are never uploaded automatically.");
        return sb.ToString();
    }

    internal static string FormatJsonReport(DiagnosticsSnapshot s)
    {
        var json = new JavaScriptSerializer { MaxJsonLength = 65536, RecursionLimit = 4 };
        return json.Serialize(s);
    }

    internal static bool Check()
    {
        var snap = Collect(true, false, true, AuthState.SignedOut, "Bearer eyJ.secret.val user@example.com access_token=xyz123", "Passed (CLI)");
        if (snap == null || snap.product != "Knock Knock") return false;
        if (snap.workingSetMB <= 0 || snap.handleCount <= 0 || snap.threadCount <= 0) return false;
        string txt = FormatTextReport(snap);
        string js = FormatJsonReport(snap);
        if (!txt.Contains("Sanitized Local Diagnostics Report") || !txt.Contains("Quick Assist Registry:")) return false;
        if (txt.Contains("eyJ.secret.val") || txt.Contains("xyz123") || txt.Contains("user@example.com")) return false;
        if (js.Contains("eyJ.secret.val") || js.Contains("xyz123") || js.Contains("user@example.com")) return false;
        if (SafeErrorCategory("") != "None") return false;
        return true;
    }
}
