#nullable enable
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using SenX.Monitor.Services;

namespace SenX.Monitor.Torch.Web;

/// <summary>
/// A very small web server inside the plugin, so Torch gets the same full boards as Quasar without
/// Node.js, WPF charts or anything else to install. It starts when an admin first opens a board and only
/// listens on this computer. A random part of every address keeps out anything that doesn't have the link,
/// and all it does is read what's been collected. It's a plain socket rather than HttpListener because that needs a
/// URL reservation or admin rights, and http.sys isn't there under Proton.
/// </summary>
internal sealed class BoardWebServer : IDisposable
{
    // A browser opens a few connections at once, and some of them sit idle in case they're wanted.
    private const int Connections = 4;

    // Each connection is answered on its own, so a few that say nothing can't keep the rest waiting. How many at once is
    // bounded, so a program that opens a great many can only fill this much, and the rest are closed unanswered.
    private const int MostAnswering = 64;

    // Building a board takes CPU in the game's process, so only a few are built at once, and one that has to wait for a
    // place for longer than a refresh is worth is turned away. A browser that reads slowly is cut off after a while.
    private const int MostBuilding = 4;
    private const int BuildWaitMs = 10000;
    private const int MostStreamingMs = 120000;
    private const int MostRequestBytes = 8192;
    private const int ReadTimeoutMs = 2000;
    private const int RequestDeadlineMs = 5000;
    private const int AcceptRetryMs = 200;
    private const int WriteTimeoutMs = 15000;
    private const int WriteBuffer = 16384;
    private const int SecretBytes = 16;
    private const int MostFaultsLogged = 5;
    private const string FilesRoute = "files/";

    private static readonly UTF8Encoding s_utf8 = new(false);

    private readonly SemaphoreSlim _building = new(MostBuilding, MostBuilding);

    private static readonly JsonSerializer s_json = JsonSerializer.Create(new JsonSerializerSettings
    {
        ContractResolver = new CamelCasePropertyNamesContractResolver(),
        NullValueHandling = NullValueHandling.Ignore,
    });

    private static readonly byte[] s_headerEnd = Encoding.ASCII.GetBytes("\r\n\r\n");

    private readonly MonitorServices _services;
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly string _secret = NewSecret();
    private readonly string _page = BoardPage.Html(FilesRoute);
    private readonly int _port;

    // Kept apart from the source, which Dispose disposes, so a loop still finishing reads a cancelled token, not an error.
    private readonly CancellationTokenSource _stop = new();
    private readonly CancellationToken _stopping;
    private int _faults;
    private int _answering;

    public BoardWebServer(MonitorServices services)
    {
        _services = services;
        _stopping = _stop.Token;
        _listener.Start();
        _port = ((IPEndPoint)_listener.LocalEndpoint).Port;

        // Nobody waits for these: each loop catches and logs whatever goes wrong in it, and ends when the server stops.
        for (int loop = 0; loop < Connections; loop++)
            _ = Task.Run(ServeAsync, _stopping);
    }

    /// <summary>The board's address, which only works until the server restarts.</summary>
    public string Address => FormattableString.Invariant($"http://127.0.0.1:{_port}/{_secret}/{BoardPage.PageRoute}");

    /// <summary>The port it listens on, on this computer only. A port has no sign, so its digits read the same in every language.</summary>
    public ushort Port => checked((ushort)_port);

    /// <summary>The random part every address starts with.</summary>
    public string Secret => _secret;

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
        _stop.Dispose();
        _building.Dispose();
    }

    private static string NewSecret()
    {
        var bytes = new byte[SecretBytes];

        using (var random = RandomNumberGenerator.Create())
            random.GetBytes(bytes);

        return string.Concat(bytes.Select(value => value.ToString("x2", CultureInfo.InvariantCulture)));
    }

    // One of the loops that take connections, each answering one at a time. Nothing may escape it, because nobody waits for it.
    private async Task ServeAsync()
    {
        try
        {
            while (!_stopping.IsCancellationRequested)
            {
                TcpClient? client = await AcceptAsync().ConfigureAwait(false);

                if (client == null)
                {
                    if (await WaitOrStopAsync(AcceptRetryMs).ConfigureAwait(false))
                        return;

                    continue;
                }

                // Nobody waits for this: the answer catches and logs whatever goes wrong in it, and the count always comes
                // back. A connection over the limit is closed at once, unanswered.
                _ = Task.Run(async () =>
                {
                    using (client)
                    {
                        if (Interlocked.Increment(ref _answering) > MostAnswering)
                        {
                            Interlocked.Decrement(ref _answering);
                            return;
                        }

                        try
                        {
                            await AnswerAsync(client).ConfigureAwait(false);
                        }
                        finally
                        {
                            Interlocked.Decrement(ref _answering);
                        }
                    }
                }, CancellationToken.None);
            }
        }
        catch (Exception exception)
        {
            MonitorLogSink.Error(nameof(BoardWebServer), "A Monitor board connection loop stopped.", exception);
        }
    }

    // The next connection, or null when taking one failed.
    private async Task<TcpClient?> AcceptAsync()
    {
        try
        {
            return await _listener.AcceptTcpClientAsync().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is SocketException or ObjectDisposedException or InvalidOperationException)
        {
            // Stopping does this. So can a connection dropping as it's accepted, and that's no reason to lose a loop.
            return null;
        }
    }

    // Waits a while before trying again, or less if the server stops meanwhile. True when it's stopping.
    private async Task<bool> WaitOrStopAsync(int milliseconds)
    {
        try
        {
            await Task.Delay(milliseconds, _stopping).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Stopping ends the wait early, and the answer below says so.
        }

        return _stopping.IsCancellationRequested;
    }

    private async Task AnswerAsync(TcpClient client)
    {
        try
        {
            client.NoDelay = true;
            client.ReceiveTimeout = ReadTimeoutMs;
            client.SendTimeout = WriteTimeoutMs;

            // Waits on a socket don't time out by themselves, so a connection that takes too long is closed, which ends them.
            using var deadline = new CancellationTokenSource();

            using (deadline.Token.Register(client.Close))
                await AnswerAsync(client.GetStream(), deadline).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or OperationCanceledException)
        {
            // The browser went away, or an idle connection timed out and was closed. Nothing was wrong.
        }
        catch (Exception exception)
        {
            if (Interlocked.Increment(ref _faults) <= MostFaultsLogged)
                MonitorLogSink.Warning(nameof(BoardWebServer), "A Monitor board request failed.", exception);
        }
    }

    private async Task AnswerAsync(NetworkStream stream, CancellationTokenSource deadline)
    {
        string? head = await ReadHeadAsync(stream, deadline).ConfigureAwait(false);

        if (head == null)
            return;

        deadline.CancelAfter(WriteTimeoutMs);

        string? refused = Parse(head, out string method, out string target, out string host)
            ? Refusal(method, target, host, _port, _secret)
            : "400 Bad Request";

        if (refused != null)
        {
            await PlainAsync(stream, refused).ConfigureAwait(false);
            return;
        }

        int query = target.IndexOf('?');
        string path = (query < 0 ? target : target.Substring(0, query)).Substring(_secret.Length + 2);

        if (path == BoardPage.PageRoute)
        {
            await SendAsync(stream, s_utf8.GetBytes(_page), "text/html; charset=utf-8").ConfigureAwait(false);
            return;
        }

        if (path == BoardPage.DataRoute)
        {
            await SendBoardAsync(stream, query < 0 ? string.Empty : target.Substring(query + 1), deadline).ConfigureAwait(false);
            return;
        }

        if (path.StartsWith(FilesRoute, StringComparison.Ordinal) && await BoardFiles.FindAsync(path.Substring(FilesRoute.Length)).ConfigureAwait(false) is { } file)
        {
            await SendAsync(stream, file.Bytes, file.Type).ConfigureAwait(false);
            return;
        }

        await PlainAsync(stream, "404 Not Found").ConfigureAwait(false);
    }

    private static async Task<string?> ReadHeadAsync(NetworkStream stream, CancellationTokenSource deadline)
    {
        var buffer = new byte[MostRequestBytes];
        int length = 0;
        long ends = Stopwatch.GetTimestamp() + (RequestDeadlineMs * Stopwatch.Frequency / 1000L);

        while (length < buffer.Length)
        {
            // The read timeout starts over with every byte, so a client trickling them in could keep a connection for hours.
            if (Stopwatch.GetTimestamp() > ends)
                return null;

            deadline.CancelAfter(ReadTimeoutMs);
            int read = await stream.ReadAsync(buffer, length, buffer.Length - length, deadline.Token).ConfigureAwait(false);

            if (read == 0)
                return null;

            length += read;

            if (EndsHead(buffer, length))
                return Encoding.ASCII.GetString(buffer, 0, length);
        }

        return null;
    }

    /// <summary>True once the request's headers have all arrived, which is at the first blank line.</summary>
    internal static bool EndsHead(byte[] buffer, int length)
    {
        for (int at = 0; at <= length - s_headerEnd.Length; at++)
        {
            if (buffer[at] == s_headerEnd[0] && buffer[at + 1] == s_headerEnd[1] && buffer[at + 2] == s_headerEnd[2] && buffer[at + 3] == s_headerEnd[3])
                return true;
        }

        return false;
    }

    /// <summary>Reads the method, the target and the Host header from a request's headers. False when the first line isn't a request.</summary>
    internal static bool Parse(string head, out string method, out string target, out string host)
    {
        method = string.Empty;
        target = string.Empty;
        host = string.Empty;

        // Only the headers count, and whatever follows the blank line isn't one.
        int end = head.IndexOf("\r\n\r\n", StringComparison.Ordinal);

        if (end < 0)
            return false;

        string[] lines = head.Substring(0, end).Split(["\r\n"], StringSplitOptions.None);
        string[] request = lines[0].Split(' ');

        if (request.Length != 3)
            return false;

        method = request[0];
        target = request[1];

        foreach (string line in lines)
        {
            if (host.Length == 0 && line.StartsWith("Host:", StringComparison.OrdinalIgnoreCase))
                host = line.Substring("Host:".Length).Trim();
        }

        return true;
    }

    /// <summary>
    /// Why a request is turned away, as the status it gets, or null when it may be answered. Only GET is answered, only
    /// for this computer's own address, and only under the secret.
    /// </summary>
    internal static string? Refusal(string method, string target, string host, int port, string secret)
    {
        if (method != "GET")
            return "405 Method Not Allowed";

        // A web page can point a name it owns at 127.0.0.1, and this is what stops that reaching here.
        if (host != FormattableString.Invariant($"127.0.0.1:{port}") && host != FormattableString.Invariant($"localhost:{port}"))
            return "403 Forbidden";

        return StartsWithSecret(target, secret) ? null : "404 Not Found";
    }

    /// <summary>
    /// True when the target starts with "/secret/". Every character of the secret is looked at whatever the others are,
    /// so how long a wrong guess takes to be turned away says nothing about how much of it was right.
    /// </summary>
    internal static bool StartsWithSecret(string target, string secret)
    {
        if (target.Length < secret.Length + 2 || target[0] != '/' || target[secret.Length + 1] != '/')
            return false;

        int differ = 0;

        for (int at = 0; at < secret.Length; at++)
            differ |= target[at + 1] ^ secret[at];

        return differ == 0;
    }

    private async Task SendBoardAsync(NetworkStream stream, string query, CancellationTokenSource deadline)
    {
        Dictionary<string, string> values = Query(query);

        // A long range can take a while to build, and the browser is waiting for it, so only the writes have a deadline.
        deadline.CancelAfter(Timeout.Infinite);

        if (!await _building.WaitAsync(BuildWaitMs, _stopping).ConfigureAwait(false))
        {
            await PlainAsync(stream, "429 Too Many Requests").ConfigureAwait(false);
            return;
        }

        try
        {
            await BuildAndSendAsync(stream, values, deadline).ConfigureAwait(false);
        }
        finally
        {
            _building.Release();
        }
    }

    private async Task BuildAndSendAsync(NetworkStream stream, Dictionary<string, string> values, CancellationTokenSource deadline)
    {
        BoardRequest.Answer<BoardResponse> answer = BelowNormal(() => BoardRequest.Build(
            _services.Boards,
            _services.Store,
            _services.Collector,
            _services.Settings,
            values.GetValueOrDefault("server"),
            Whole(values, "minutes"),
            Long(values, "from"),
            Long(values, "to")));

        deadline.CancelAfter(WriteTimeoutMs);

        if (answer.Value is not { } board)
        {
            await PlainAsync(stream, answer.Status == 404 ? "404 Not Found" : "429 Too Many Requests").ConfigureAwait(false);
            return;
        }

        await WriteHeaderAsync(stream, "200 OK", "application/json; charset=utf-8", null).ConfigureAwait(false);

        // Written straight to the connection, so a big board never becomes one big string in the game's process. These
        // writes block, so the socket's own send timeout covers each one, and the deadline would only cut off a slow but
        // working browser part way through. The whole of it is bounded, so one that reads without end gives its place up.
        deadline.CancelAfter(MostStreamingMs);

        BelowNormal(() =>
        {
            using var writer = new StreamWriter(stream, s_utf8, WriteBuffer, leaveOpen: true);
            using var json = new JsonTextWriter(writer) { CloseOutput = false };
            s_json.Serialize(json, board);
            return true;
        });
    }

    // Building and writing a board takes CPU in the game's process, so it runs below normal priority, as it always has.
    private static T BelowNormal<T>(Func<T> work)
    {
        Thread thread = Thread.CurrentThread;
        ThreadPriority before = thread.Priority;
        thread.Priority = ThreadPriority.BelowNormal;

        try
        {
            return work();
        }
        finally
        {
            thread.Priority = before;
        }
    }

    /// <summary>The names and values after the question mark. A name given twice keeps its last value.</summary>
    internal static Dictionary<string, string> Query(string query)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (string pair in query.Split('&'))
        {
            int at = pair.IndexOf('=');

            if (at > 0)
                values[pair.Substring(0, at)] = Uri.UnescapeDataString(pair.Substring(at + 1).Replace('+', ' '));
        }

        return values;
    }

    private static int? Whole(Dictionary<string, string> values, string name) =>
        values.TryGetValue(name, out string? text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : null;

    private static long? Long(Dictionary<string, string> values, string name) =>
        values.TryGetValue(name, out string? text) && long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long value) ? value : null;

    private static async Task PlainAsync(NetworkStream stream, string status)
    {
        byte[] body = Encoding.ASCII.GetBytes(status);
        await WriteHeaderAsync(stream, status, "text/plain", body.Length).ConfigureAwait(false);
        await stream.WriteAsync(body, 0, body.Length).ConfigureAwait(false);
    }

    private static async Task SendAsync(NetworkStream stream, byte[] body, string type)
    {
        await WriteHeaderAsync(stream, "200 OK", type, body.Length).ConfigureAwait(false);
        await stream.WriteAsync(body, 0, body.Length).ConfigureAwait(false);
    }

    private static Task WriteHeaderAsync(NetworkStream stream, string status, string type, int? length)
    {
        var text = new StringBuilder();

        text.Append("HTTP/1.1 ").Append(status).Append("\r\n");
        text.Append("Content-Type: ").Append(type).Append("\r\n");

        if (length.HasValue)
            text.Append("Content-Length: ").Append(length.Value.ToString(CultureInfo.InvariantCulture)).Append("\r\n");

        // The address holds the secret, so it isn't handed on to anywhere else, and no other page may show this one inside its own.
        text.Append("Cache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff\r\n");
        text.Append("X-Frame-Options: DENY\r\nContent-Security-Policy: ").Append(BoardPage.ContentSecurityPolicy).Append("\r\nConnection: close\r\n\r\n");

        byte[] bytes = Encoding.ASCII.GetBytes(text.ToString());
        return stream.WriteAsync(bytes, 0, bytes.Length);
    }
}

/// <summary>The board's files, built into the plugin so there's nothing else to ship. Only these names can be asked for.</summary>
internal static class BoardFiles
{
    private static readonly Dictionary<string, string> s_types = new(StringComparer.Ordinal)
    {
        ["board.js"] = "text/javascript; charset=utf-8",
        ["board.css"] = "text/css; charset=utf-8",
        ["lib/uplot/uPlot.iife.min.js"] = "text/javascript; charset=utf-8",
        ["lib/uplot/uPlot.min.css"] = "text/css; charset=utf-8",
    };

    private static readonly Dictionary<string, (byte[] Bytes, string Type)> s_loaded = new(StringComparer.Ordinal);

    public static async Task<(byte[] Bytes, string Type)?> FindAsync(string name)
    {
        if (!s_types.TryGetValue(name, out string? type))
            return null;

        lock (s_loaded)
        {
            if (s_loaded.TryGetValue(name, out (byte[] Bytes, string Type) loaded))
                return loaded;
        }

        // Two requests at once may both read it, which costs a little and gives the same bytes.
        (byte[] Bytes, string Type) file = (await ReadAsync(name).ConfigureAwait(false), type);

        lock (s_loaded)
            s_loaded[name] = file;

        return file;
    }

    private static async Task<byte[]> ReadAsync(string name)
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("MonitorBoard/" + name)
            ?? throw new InvalidOperationException("The plugin is missing " + name + ".");

        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy).ConfigureAwait(false);
        return copy.ToArray();
    }
}
