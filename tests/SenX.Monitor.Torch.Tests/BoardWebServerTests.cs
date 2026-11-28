using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SenX.Monitor.Services;
using SenX.Monitor.Torch.Web;
using Xunit;

namespace SenX.Monitor.Torch.Tests;

public class BoardWebServerTests
{
    // A new one each run, the same length and alphabet as the board's own.
    private static readonly string Secret = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
    private const int Port = 51234;
    private static readonly string PortText = Port.ToString(CultureInfo.InvariantCulture);

    [Fact]
    public void Parse_reads_the_request_line_and_the_host_and_ignores_the_body()
    {
        const string head = "GET /a/b?c=1 HTTP/1.1\r\nUser-Agent: x\r\nhost:  127.0.0.1:5 \r\n\r\nHost: evil.example";

        Assert.True(BoardWebServer.Parse(head, out string method, out string target, out string host));
        Assert.Equal("GET", method);
        Assert.Equal("/a/b?c=1", target);
        Assert.Equal("127.0.0.1:5", host);
    }

    [Fact]
    public void Parse_turns_down_what_isnt_a_request()
    {
        Assert.False(BoardWebServer.Parse("GET /\r\n\r\n", out _, out _, out _));
        Assert.False(BoardWebServer.Parse("GET / HTTP/1.1 extra\r\n\r\n", out _, out _, out _));

        // No blank line yet, so the headers haven't all arrived.
        Assert.False(BoardWebServer.Parse("GET / HTTP/1.1\r\nHost: x", out _, out _, out _));
    }

    [Fact]
    public void The_head_ends_at_the_first_blank_line()
    {
        byte[] bytes = Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\nHost: x\r\n\r\n");

        Assert.True(BoardWebServer.EndsHead(bytes, bytes.Length));
        Assert.False(BoardWebServer.EndsHead(bytes, bytes.Length - 1));
        Assert.False(BoardWebServer.EndsHead(bytes, 3));
    }

    [Fact]
    public void Only_GET_for_this_computers_address_under_the_secret_is_answered()
    {
        string page = "/" + Secret + "/board";

        Assert.Null(BoardWebServer.Refusal("GET", page, "127.0.0.1:" + PortText, Port, Secret));
        Assert.Null(BoardWebServer.Refusal("GET", page, "localhost:" + PortText, Port, Secret));

        Assert.Equal("405 Method Not Allowed", BoardWebServer.Refusal("POST", page, "127.0.0.1:" + PortText, Port, Secret));

        // A page that points a name it owns at 127.0.0.1 sends its own name, and another port is another server.
        Assert.Equal("403 Forbidden", BoardWebServer.Refusal("GET", page, "evil.example:" + PortText, Port, Secret));
        Assert.Equal("403 Forbidden", BoardWebServer.Refusal("GET", page, "127.0.0.1:" + (Port + 1).ToString(CultureInfo.InvariantCulture), Port, Secret));
        Assert.Equal("403 Forbidden", BoardWebServer.Refusal("GET", page, string.Empty, Port, Secret));
    }

    [Fact]
    public void A_wrong_or_partial_secret_finds_nothing()
    {
        string host = "127.0.0.1:" + PortText;
        string wrong = Other(Secret[0]) + Secret.Substring(1);
        string lastWrong = Secret.Substring(0, Secret.Length - 1) + Other(Secret[Secret.Length - 1]);

        Assert.Equal("404 Not Found", BoardWebServer.Refusal("GET", "/" + wrong + "/board", host, Port, Secret));
        Assert.Equal("404 Not Found", BoardWebServer.Refusal("GET", "/" + lastWrong + "/board", host, Port, Secret));
        Assert.Equal("404 Not Found", BoardWebServer.Refusal("GET", "/" + Secret, host, Port, Secret));
        Assert.Equal("404 Not Found", BoardWebServer.Refusal("GET", "/" + Secret + "x/board", host, Port, Secret));
        Assert.Equal("404 Not Found", BoardWebServer.Refusal("GET", "/board", host, Port, Secret));
        Assert.Equal("404 Not Found", BoardWebServer.Refusal("GET", "x" + Secret + "/board", host, Port, Secret));
    }

    [Fact]
    public void Query_values_are_unescaped_and_a_repeated_name_keeps_the_last()
    {
        Dictionary<string, string> values = BoardWebServer.Query("server=a%20b+c&minutes=5&flag&=x&minutes=60");

        Assert.Equal("a b c", values["server"]);
        Assert.Equal("60", values["minutes"]);
        Assert.False(values.ContainsKey("flag"));
        Assert.Equal(2, values.Count);
    }

    [Fact]
    public async Task A_real_request_is_turned_away_by_host_and_secret_and_can_never_be_framed()
    {
        using var folder = new TempFolder();
        using var services = new MonitorServices(new NoServers(), folder.Path);
        // The board belongs to the services, which stop it. Its address is http://127.0.0.1:port/secret/page.
        var address = new Uri(services.BoardAddress());
        ushort port = (ushort)address.Port;
        string portText = address.Port.ToString(CultureInfo.InvariantCulture);
        string secret = address.Segments[1].TrimEnd('/');

        string wrongHost = await AskAsync(port, "/" + secret + "/" + BoardPage.PageRoute, "evil.example:" + portText);
        string wrongSecret = await AskAsync(port, "/" + Secret + "/" + BoardPage.PageRoute, "127.0.0.1:" + portText);
        string page = await AskAsync(port, "/" + secret + "/" + BoardPage.PageRoute, "localhost:" + portText);

        Assert.StartsWith("HTTP/1.1 403 Forbidden\r\n", wrongHost, StringComparison.Ordinal);
        Assert.StartsWith("HTTP/1.1 404 Not Found\r\n", wrongSecret, StringComparison.Ordinal);
        Assert.StartsWith("HTTP/1.1 200 OK\r\n", page, StringComparison.Ordinal);

        foreach (string answer in new[] { wrongHost, wrongSecret, page })
        {
            Assert.Contains("\r\nX-Frame-Options: DENY\r\n", answer, StringComparison.Ordinal);
            Assert.Contains("\r\nContent-Security-Policy: " + BoardPage.ContentSecurityPolicy + "\r\n", answer, StringComparison.Ordinal);
            Assert.Contains("frame-ancestors 'none'", BoardPage.ContentSecurityPolicy, StringComparison.Ordinal);
            Assert.Contains("\r\nReferrer-Policy: no-referrer\r\n", answer, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Connections_that_say_nothing_cant_keep_a_real_request_waiting()
    {
        using var folder = new TempFolder();
        using var services = new MonitorServices(new NoServers(), folder.Path);
        var address = new Uri(services.BoardAddress());
        ushort port = (ushort)address.Port;
        string secret = address.Segments[1].TrimEnd('/');
        var silent = new List<TcpClient>();

        try
        {
            // More silent connections than the server has loops to take them.
            for (int index = 0; index < 12; index++)
            {
                var client = new TcpClient();
                silent.Add(client);
                await client.ConnectAsync("127.0.0.1", port);
            }

            Task<string> asked = AskAsync(port, "/" + secret + "/" + BoardPage.PageRoute, "127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture));
            Task finished = await Task.WhenAny(asked, Task.Delay(TimeSpan.FromSeconds(1), services.ApplicationStopping));

            // The silent ones time out after seconds, so an answer inside one second was not waiting behind them.
            Assert.Same(asked, finished);
            Assert.StartsWith("HTTP/1.1 200 OK\r\n", await asked, StringComparison.Ordinal);
        }
        finally
        {
            foreach (TcpClient client in silent)
                client.Dispose();
        }
    }

    [Fact]
    public async Task Disposing_the_services_stops_their_work()
    {
        using var folder = new TempFolder();
        CancellationToken stopping;
        ushort port;
        var services = new MonitorServices(new NoServers(), folder.Path);

        using (services)
        {
            port = (ushort)new Uri(services.BoardAddress()).Port;
            stopping = services.ApplicationStopping;
            Assert.False(stopping.IsCancellationRequested);
        }

        Assert.True(stopping.IsCancellationRequested);

        // The board's web server has stopped listening, and none starts again.
        using (var client = new TcpClient())
            await Assert.ThrowsAnyAsync<SocketException>(() => client.ConnectAsync("127.0.0.1", port));

        Assert.Throws<ObjectDisposedException>(() => services.BoardAddress());
    }

    // A character of the secret's alphabet that isn't this one.
    private static string Other(char character) => character == '0' ? "1" : "0";

    private static async Task<string> AskAsync(ushort port, string target, string host)
    {
        using var client = new TcpClient();
        await client.ConnectAsync("127.0.0.1", port);

        using NetworkStream stream = client.GetStream();
        byte[] request = Encoding.ASCII.GetBytes("GET " + target + " HTTP/1.1\r\nHost: " + host + "\r\n\r\n");
        await stream.WriteAsync(request, 0, request.Length);

        // The server closes every connection after one answer.
        using var reader = new StreamReader(stream, Encoding.UTF8);
        Task<string> read = reader.ReadToEndAsync();

        if (await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(20))) != read)
            throw new TimeoutException("The board didn't answer.");

        return await read;
    }
}
