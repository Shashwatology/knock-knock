using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Collections.Generic;

// In-memory responses only. Never contacts Ollama or a network.
internal sealed class ModelChecks : HttpMessageHandler
{
    int calls;
    string body;
    string expected;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
    {
        calls++;
        if (req.Method == HttpMethod.Get && req.RequestUri.AbsoluteUri == LocalModel.TagsEndpoint)
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
        if (req.Method != HttpMethod.Post || req.RequestUri.AbsoluteUri != LocalModel.Endpoint)
            throw new InvalidOperationException("Unexpected destination");
        var data = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(
            await req.Content.ReadAsStringAsync().ConfigureAwait(false));
        if (data.Count != 4 || (string)data["model"] != LocalModel.Model ||
            (string)data["prompt"] != expected || (bool)data["stream"] || !data.ContainsKey("options"))
            throw new InvalidOperationException("Unexpected payload");
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
    }
    internal static bool Run()
    {
        var handler = new ModelChecks();
        using (var client = new HttpClient(handler)) {
            handler.expected = "What is a queue? \"FIFO\"";
            handler.body = "{\"done\":true,\"response\":\"First in, first out.\"}";
            if (LocalModel.Ask(client, handler.expected, CancellationToken.None).GetAwaiter().GetResult()
                != "First in, first out.") return false;
            handler.expected = "नमस्ते";
            handler.body = "{\"done\":false,\"response\":\"partial\"}";
            try { LocalModel.Ask(client, handler.expected, CancellationToken.None).GetAwaiter().GetResult(); return false; }
            catch (FormatException) {}
            foreach (var invalid in new [] { " ", new string('x', 3001) }) {
                try { LocalModel.Ask(client, invalid, CancellationToken.None).GetAwaiter().GetResult(); return false; }
                catch (ArgumentException) {}
            }
            if (handler.calls != 2) return false;
            handler.body = "{\"models\":[{\"name\":\"gemma3:1b\"}]}";
            if (!LocalModel.CheckAvailability(client, CancellationToken.None).GetAwaiter().GetResult().Contains("Model ready")) return false;
            handler.body = "{\"models\":[{\"name\":\"gemma3:1b-other\"}]}";
            if (!LocalModel.CheckAvailability(client, CancellationToken.None).GetAwaiter().GetResult().Contains("missing")) return false;
        }
        using (var panel = new LocalHelp()) { return panel.Visible == false; }
    }
}
