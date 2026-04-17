using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace K2;

/// <summary>OpenClaw Gateway WebSocket client.</summary>
public sealed class GatewayClient : IAsyncDisposable
{
    private ClientWebSocket? _ws;
    private int _reqId;
    private readonly ConcurrentDictionary<string, TaskCompletionSource<JsonNode?>> _pending = new();
    private readonly ConcurrentDictionary<string, string> _responseBuffer = new();
    private CancellationTokenSource? _cts;
    private Task? _eventTask;

    public event Action<string, string>? OnAgentText;   // (sessionKey, text)
    public event Action<string, string>? OnAgentDone;    // (sessionKey, fullText)
    public event Action<string, string, string>? OnToolCall; // (sessionKey, toolName, input)
    public event Action<string>? OnLog;
    public event Action? OnDisconnected;
    public bool IsConnected => _ws?.State == WebSocketState.Open;

    public async Task ConnectAsync()
    {
        // Try each known gateway host until one succeeds
        var hosts = Config.GatewayHosts.ToList();
        // Ensure current GatewayUri is first
        if (!hosts.Contains(Config.GatewayUri))
            hosts.Insert(0, Config.GatewayUri);
        else
        {
            hosts.Remove(Config.GatewayUri);
            hosts.Insert(0, Config.GatewayUri);
        }

        Exception? lastEx = null;
        foreach (var host in hosts)
        {
            try
            {
                Config.GatewayUri = host;
                await DoConnectAsync(Config.AuthToken);
                return; // success
            }
            catch (Exception ex)
            {
                lastEx = ex;
                OnLog?.Invoke($"Failed to connect to {host}: {ex.Message}");
            }
        }
        throw lastEx ?? new InvalidOperationException("No gateway hosts configured");
    }

    private async Task DoConnectAsync(string authToken)
    {
        _ws = new ClientWebSocket();
        _ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(30);
        await _ws.ConnectAsync(new Uri(Config.GatewayUri), CancellationToken.None);

        var challengeJson = await ReceiveMessageAsync();
        var challenge = JsonNode.Parse(challengeJson)!;
        if (challenge["type"]?.GetValue<string>() != "event" ||
            challenge["event"]?.GetValue<string>() != "connect.challenge")
            throw new InvalidOperationException($"Expected connect.challenge, got: {challengeJson}");

        var nonce = challenge["payload"]!["nonce"]!.GetValue<string>();

        var connectParams = DeviceIdentity.BuildConnectParams(nonce, authToken);
        var connectReq = new Dictionary<string, object>
        {
            ["type"] = "req",
            ["id"] = NextId(),
            ["method"] = "connect",
            ["params"] = connectParams
        };
        await SendJsonAsync(connectReq);

        var helloJson = await ReceiveMessageAsync();
        var hello = JsonNode.Parse(helloJson)!;

        if (hello["type"]?.GetValue<string>() == "res" && hello["ok"]?.GetValue<bool>() == true)
        {
            var payload = hello["payload"];
            var authResp = payload?["auth"];
            var dt = authResp?["deviceToken"]?.GetValue<string>();
            if (dt != null) DeviceIdentity.SaveDeviceToken(dt);

            var protocol = payload?["protocol"]?.ToString() ?? "?";
            var role = authResp?["role"]?.ToString() ?? "?";
            OnLog?.Invoke($"Connected (protocol {protocol}, role={role})");
        }
        else
        {
            var error = hello["error"]?.ToJsonString() ?? helloJson;
            throw new InvalidOperationException($"Gateway connect failed: {error}");
        }

        _cts = new CancellationTokenSource();
        _eventTask = Task.Run(() => EventLoopAsync(_cts.Token));
    }

    public async Task DisconnectAsync()
    {
        _cts?.Cancel();
        if (_ws?.State == WebSocketState.Open)
        {
            try { await _ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None); }
            catch { }
        }
        _ws?.Dispose();
        _ws = null;
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync();
        _cts?.Dispose();
    }

    private string NextId() => $"k2-{Interlocked.Increment(ref _reqId)}";

    private async Task SendJsonAsync(object payload)
    {
        var json = JsonSerializer.Serialize(payload);
        var bytes = Encoding.UTF8.GetBytes(json);
        await _ws!.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None);
    }

    private async Task<string> ReceiveMessageAsync()
    {
        var buffer = new byte[64 * 1024];
        using var ms = new MemoryStream();
        WebSocketReceiveResult result;
        do
        {
            result = await _ws!.ReceiveAsync(buffer, CancellationToken.None);
            ms.Write(buffer, 0, result.Count);
        } while (!result.EndOfMessage);
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    public async Task<JsonNode?> RpcAsync(string method, Dictionary<string, object>? parameters = null, int timeoutMs = 60_000)
    {
        var reqId = NextId();
        var tcs = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[reqId] = tcs;

        var msg = new Dictionary<string, object> { ["type"] = "req", ["id"] = reqId, ["method"] = method };
        if (parameters != null) msg["params"] = parameters;
        await SendJsonAsync(msg);

        using var cts = new CancellationTokenSource(timeoutMs);
        await using var reg = cts.Token.Register(() => tcs.TrySetCanceled());
        try { return await tcs.Task; }
        finally { _pending.TryRemove(reqId, out _); }
    }

    public async Task SubscribeSessionAsync(string sessionKey)
    {
        await RpcAsync("sessions.messages.subscribe", new() { ["key"] = sessionKey });
    }

    public async Task<JsonNode?> SendTextAsync(string text, string? sessionKey = null)
    {
        var sk = sessionKey ?? Config.SessionKey;
        _responseBuffer[sk] = "";
        return await RpcAsync("chat.send", new()
        {
            ["sessionKey"] = sk,
            ["message"] = text,
            ["idempotencyKey"] = Guid.NewGuid().ToString()
        });
    }

    public async Task<JsonNode?> FetchThreadAsync(string? sessionKey = null)
    {
        var sk = sessionKey ?? Config.SessionKey;
        return await RpcAsync("chat.history", new() { ["sessionKey"] = sk }, 15_000);
    }

    public async Task<JsonNode?> TalkSpeakAsync(string text, double? speed = null)
    {
        var p = new Dictionary<string, object> { ["text"] = text };
        if (speed.HasValue) p["speed"] = speed.Value;
        return await RpcAsync("talk.speak", p, 30_000);
    }

    public async Task<JsonNode?> TtsStatusAsync()
    {
        return await RpcAsync("tts.status");
    }

    public async Task<JsonNode?> ListSessionsAsync()
    {
        return await RpcAsync("sessions.list", timeoutMs: 15_000);
    }

    public async Task SubscribeMultipleSessionsAsync(IEnumerable<string> sessionKeys)
    {
        foreach (var key in sessionKeys)
            await SubscribeSessionAsync(key);
    }

    private async Task EventLoopAsync(CancellationToken ct)
    {
        var buffer = new byte[64 * 1024];
        try
        {
            while (!ct.IsCancellationRequested && _ws?.State == WebSocketState.Open)
            {
                using var ms = new MemoryStream();
                WebSocketReceiveResult result;
                do
                {
                    result = await _ws.ReceiveAsync(buffer, ct);
                    ms.Write(buffer, 0, result.Count);
                } while (!result.EndOfMessage);

                if (result.MessageType == WebSocketMessageType.Close) break;

                var json = Encoding.UTF8.GetString(ms.ToArray());
                var msg = JsonNode.Parse(json);
                if (msg == null) continue;

                var msgType = msg["type"]?.GetValue<string>();

                if (msgType == "res")
                {
                    var reqId = msg["id"]?.GetValue<string>();
                    if (reqId != null && _pending.TryRemove(reqId, out var tcs))
                    {
                        if (msg["ok"]?.GetValue<bool>() == true)
                            tcs.TrySetResult(msg["payload"]);
                        else
                            tcs.TrySetException(new InvalidOperationException($"RPC error: {msg["error"]?.ToJsonString()}"));
                    }
                }
                else if (msgType == "event")
                {
                    HandleEvent(msg);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { OnLog?.Invoke("Connection closed"); }
        finally { OnDisconnected?.Invoke(); }
    }

    private void HandleEvent(JsonNode msg)
    {
        var eventName = msg["event"]?.GetValue<string>();
        var payload = msg["payload"];
        if (payload == null) return;

        if (eventName == "chat")
        {
            var sessionKey = payload["sessionKey"]?.GetValue<string>() ?? "";
            var state = payload["state"]?.GetValue<string>() ?? "";

            if (state == "delta")
            {
                var text = payload["text"]?.GetValue<string>() ?? "";
                if (!string.IsNullOrEmpty(text))
                {
                    _responseBuffer.AddOrUpdate(sessionKey, text, (_, old) => old + text);
                    OnAgentText?.Invoke(sessionKey, text);
                }
            }
            else if (state == "final")
            {
                var message = payload["message"];
                var text = ExtractMessageText(message);
                var toolMarkers = ExtractToolCallMarkers(message);
                var buffered = _responseBuffer.GetValueOrDefault(sessionKey, "");
                if (!string.IsNullOrEmpty(text) && string.IsNullOrEmpty(buffered))
                {
                    OnAgentText?.Invoke(sessionKey, text);
                    buffered = text;
                }
                var fullText = (buffered ?? text ?? "");
                if (!string.IsNullOrEmpty(toolMarkers))
                    fullText += toolMarkers;
                OnAgentDone?.Invoke(sessionKey, fullText);
                _responseBuffer[sessionKey] = "";
            }
            else if (state == "error")
            {
                var errorMsg = payload["errorMessage"]?.GetValue<string>() ?? "Unknown error";
                OnLog?.Invoke($"Agent error: {errorMsg}");
            }
        }
        else if (eventName == "session.tool")
        {
            // Tool call event from gateway — capture tool name + input
            var sessionKey = payload["sessionKey"]?.GetValue<string>() ?? "";
            var toolName = payload["name"]?.GetValue<string>()
                        ?? payload["tool"]?.GetValue<string>()
                        ?? payload["toolName"]?.GetValue<string>() ?? "";
            var input = payload["input"]?.ToJsonString()
                     ?? payload["args"]?.ToJsonString() ?? "{}";
            if (!string.IsNullOrEmpty(toolName))
            {
                OnToolCall?.Invoke(sessionKey, toolName, input);
                OnLog?.Invoke($"Tool call: {toolName}");
            }
        }
        else if (eventName is "session.message")
        {
            // Session message events can also carry text to display
            var sessionKey = payload["sessionKey"]?.GetValue<string>() ?? "";
            var text = payload["text"]?.GetValue<string>() ?? "";
            var role = payload["role"]?.GetValue<string>() ?? "";
            if (!string.IsNullOrEmpty(text) && role == "assistant")
            {
                OnAgentText?.Invoke(sessionKey, text);
            }
        }
    }

    public static string ExtractMessageText(JsonNode? message)
    {
        if (message == null) return "";
        var content = message["content"];
        if (content == null) return message["text"]?.GetValue<string>() ?? "";
        if (content is JsonArray arr)
        {
            var sb = new StringBuilder();
            foreach (var item in arr)
            {
                if (item?["type"]?.GetValue<string>() == "text")
                    sb.Append(item["text"]?.GetValue<string>() ?? "");
            }
            return sb.ToString();
        }
        return content.GetValue<string>();
    }

    /// <summary>Extract tool_use content blocks as special markers for the UI to render as collapsible cards.</summary>
    public static string ExtractToolCallMarkers(JsonNode? message)
    {
        if (message == null) return "";
        var content = message?["content"];
        if (content is not JsonArray arr) return "";

        var sb = new StringBuilder();
        foreach (var item in arr)
        {
            if (item?["type"]?.GetValue<string>() == "tool_use")
            {
                var name = item!["name"]?.GetValue<string>() ?? "tool";
                var input = item["input"]?.ToJsonString() ?? "{}";
                sb.AppendLine();
                sb.AppendLine($"<<<TOOL:{name}>>>");
                sb.AppendLine(input);
                sb.AppendLine("<<</TOOL>>>");
            }
        }
        return sb.ToString();
    }
}
