using System.Globalization;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace DevTools.Execution.Tests;

/// <summary>Talks to pydevd as the VS Code Python debugger does.</summary>
internal sealed class DapClient(int port) : IDisposable
{
    private readonly TcpClient _tcp = new("127.0.0.1", port) { ReceiveTimeout = 20_000 };
    private int _seq;

    public void Attach(string scriptPath, int line)
    {
        Send("initialize", new { adapterID = "debugpy", linesStartAt1 = true, pathFormat = "path" });
        WaitFor("response", "initialize");
        Send("attach", new { });
        WaitFor("event", "initialized");
        Send("setBreakpoints", new { source = new { path = scriptPath }, breakpoints = new[] { new { line } } });
        WaitFor("response", "setBreakpoints");
        Send("configurationDone", new { });
        WaitFor("response", "configurationDone");
    }

    public void WaitForStop() => WaitFor("event", "stopped");

    public void Disconnect()
    {
        Send("disconnect", new { terminateDebuggee = false });
        WaitFor("response", "disconnect");
    }

    public void Dispose() => _tcp.Dispose();

    private void Send(string command, object arguments)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(new { seq = ++_seq, type = "request", command, arguments });
        var header = Encoding.ASCII.GetBytes($"Content-Length: {body.Length}\r\n\r\n");
        _tcp.GetStream().Write(header, 0, header.Length);
        _tcp.GetStream().Write(body, 0, body.Length);
    }

    private void WaitFor(string type, string name)
    {
        while (true)
        {
            using var message = JsonDocument.Parse(ReadMessage());
            var root = message.RootElement;
            if (root.GetProperty("type").GetString() == type &&
                root.GetProperty(type == "event" ? "event" : "command").GetString() == name)
                return;
        }
    }

    private byte[] ReadMessage()
    {
        var header = new StringBuilder();
        while (!header.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
            header.Append((char)ReadBytes(1)[0]);

        return ReadBytes(int.Parse(header.ToString().Split(':')[1].Trim(), CultureInfo.InvariantCulture));
    }

    private byte[] ReadBytes(int count)
    {
        var bytes = new byte[count];
        for (var done = 0; done < count;)
        {
            var read = _tcp.GetStream().Read(bytes, done, count - done);
            if (read == 0)
                throw new EndOfStreamException("pydevd closed the connection.");
            done += read;
        }

        return bytes;
    }
}
