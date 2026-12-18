using System;
using System.Drawing;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal static class LocalModel
{
    internal const string Endpoint = "http://127.0.0.1:11434/api/generate";
    internal const string Model = "gemma3:1b";

    internal static HttpClient Client()
    {
        return new HttpClient(new HttpClientHandler {
            UseProxy = false, AllowAutoRedirect = false, UseCookies = false
        }) { Timeout = TimeSpan.FromSeconds(75), MaxResponseContentBufferSize = 131072 };
    }

    internal sealed class Answer
    {
        public string response { get; set; }
        public bool done { get; set; }
    }

    internal static async Task<string> Ask(HttpClient client, string text, CancellationToken token)
    {
        if (String.IsNullOrWhiteSpace(text) || text.Length > 3000) throw new ArgumentException();
        var json = new JavaScriptSerializer { MaxJsonLength = 131072, RecursionLimit = 12 };
        var data = new { model = Model, prompt = text, stream = false,
            options = new { num_predict = 384 } };
        using (var payload = new StringContent(json.Serialize(data), Encoding.UTF8, "application/json"))
        using (var result = await client.PostAsync(Endpoint, payload, token).ConfigureAwait(false)) {
            result.EnsureSuccessStatusCode();
            var value = await result.Content.ReadAsStringAsync().ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var parsed = json.Deserialize<Answer>(value);
            if (parsed == null || !parsed.done || String.IsNullOrWhiteSpace(parsed.response))
                throw new FormatException();
            return parsed.response.Trim();
        }
    }
}

internal sealed class LocalHelp : Form
{
    readonly HttpClient client = LocalModel.Client();
    readonly TextBox input = new TextBox { Multiline = true, Height = 90, MaxLength = 3000,
        AccessibleName = "Question", ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
    readonly TextBox output = new TextBox { Multiline = true, ReadOnly = true,
        AccessibleName = "Model answer", ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
    readonly Label status = new Label { Text = "Ready. Only the current question is sent.", Dock = DockStyle.Fill };
    readonly Button ask = Command("&Ask"), cancel = Command("&Cancel"), read = Command("&Read aloud");
    CancellationTokenSource pending;
    dynamic voice;

    static Button Command(string title)
    {
        return new Button { Text = title, AutoSize = true, Height = 36, BackColor = Color.White };
    }

    internal LocalHelp()
    {
        Text = "Knock Knock | Local questions";
        Font = new Font("Segoe UI", 10);
        BackColor = Color.FromArgb(250,249,246);
        MinimumSize = new Size(480, 510);
        ClientSize = new Size(640, 590);
        StartPosition = FormStartPosition.CenterParent;
        var grid = new TableLayoutPanel { ColumnCount = 1, RowCount = 6, Padding = new Padding(14), Dock = DockStyle.Fill };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        foreach (int h in new int[]{ 85, 105, 48, 52, 0, 52 })
            grid.RowStyles.Add(h == 0 ? new RowStyle(SizeType.Percent,100) : new RowStyle(SizeType.Absolute,h));
        var info = new Label { Dock = DockStyle.Fill, Text = "Ask a question  /  Ollama · gemma3:1b\r\nUse a trusted local runtime. Do not enter secrets. Other people can see this window during screen sharing. Verify answers." };
        var clear = Command("C&lear");
        var stop = Command("&Stop voice");
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill };
        var speech = new FlowLayoutPanel { Dock = DockStyle.Fill };
        actions.Controls.AddRange(new Control[] { ask, cancel, clear });
        speech.Controls.AddRange(new Control[] { read, stop });
        grid.Controls.Add(info,0,0); grid.Controls.Add(input,0,1);
        grid.Controls.Add(actions,0,2); grid.Controls.Add(status,0,3);
        grid.Controls.Add(output,0,4); grid.Controls.Add(speech,0,5);
        Controls.Add(grid);
        ask.BackColor = Color.FromArgb(255,207,0);
        read.Enabled = cancel.Enabled = false;
        ask.Click += Send;
        cancel.Click += delegate { CancelRequest(); };
        clear.Click += delegate {
            CancelRequest(); StopVoice(); input.Clear(); output.Clear();
            read.Enabled = false; status.Text = "Cleared this window."; input.Focus();
        };
        read.Click += delegate {
            try {
                if (voice == null) voice = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpVoice", true));
                // Async + purge previous speech + treat model output as plain text.
                voice.Speak(output.Text, 1 | 2 | 16);
            } catch (Exception) { status.Text = "Windows speech unavailable. Use the text answer."; }
        };
        stop.Click += delegate { StopVoice(); };
    }

    void StopVoice()
    {
        if (voice == null) return;
        try { voice.Speak("", 1 | 2 | 16); }
        catch (Exception) { status.Text = "Could not stop speech. Check Windows audio."; }
    }

    void CancelRequest()
    {
        if (pending == null) return;
        pending.Cancel();
        status.Text = "Request cancelled in Knock Knock.";
    }

    async void Send(object sender, EventArgs e)
    {
        if (pending != null || String.IsNullOrWhiteSpace(input.Text)) return;
        StopVoice();
        output.Clear();
        ask.Enabled = read.Enabled = false;
        input.ReadOnly = cancel.Enabled = true;
        status.Text = "Waiting for the local model…";
        var clock = System.Diagnostics.Stopwatch.StartNew();
        using (var request = new CancellationTokenSource()) {
            pending = request;
            try {
                string answer = await LocalModel.Ask(client, input.Text.Trim(), request.Token);
                if (request.IsCancellationRequested || IsDisposed) return;
                output.Text = answer;
                read.Enabled = true;
                status.Text = "Response received in " + clock.Elapsed.TotalSeconds.ToString("0.0") + " seconds.";
            } catch (Exception ex) {
                if (!IsDisposed && !request.IsCancellationRequested)
                    status.Text = ex is OperationCanceledException ? "Timed out. Try a shorter question." :
                        "No usable answer. Check local Ollama and run ollama pull gemma3:1b before retrying.";
            } finally {
                pending = null;
                if (!IsDisposed) {
                    cancel.Enabled = input.ReadOnly = false; ask.Enabled = true;
                }
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed) {
            CancelRequest(); StopVoice(); client.Dispose();
        }
        base.Dispose(disposing);
    }
}
