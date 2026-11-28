using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace PopMiMi;

internal sealed class ChatClient
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(75);

    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = Timeout.InfiniteTimeSpan
    };

    internal static Uri Endpoint(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            uri.Host.Length == 0 || uri.UserInfo.Length > 0 || uri.Fragment.Length > 0)
        {
            throw new InvalidOperationException("请输入有效的 HTTP 或 HTTPS API 地址。");
        }

        string path = uri.AbsolutePath.TrimEnd('/');
        return new UriBuilder(uri)
        {
            Path = path.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
                ? path
                : path + "/chat/completions"
        }.Uri;
    }

    internal async Task<TimeSpan> TestAsync(ModelProfile settings, CancellationToken cancellation)
    {
        var watch = Stopwatch.StartNew();
        await CompleteAsync(settings, "这是 API 连接测试。只回答 OK。", "请回复 OK。",
            onDelta: null, onThinking: null, cancellation).ConfigureAwait(false);
        watch.Stop();
        return watch.Elapsed;
    }

    internal Task<string> RunStreamingAsync(ModelProfile settings, TextAction action, string source,
        Action<string> onDelta, Action? onThinking, CancellationToken cancellation) =>
        CompleteAsync(settings, action.SystemPrompt, action.RenderUserPrompt(source), onDelta, onThinking, cancellation);

    private static async Task<string> CompleteAsync(
        ModelProfile settings,
        string instructions,
        string source,
        Action<string>? onDelta,
        Action? onThinking,
        CancellationToken cancellation)
    {
        if (!settings.Configured)
            throw new InvalidOperationException("请先填写 API 地址和模型名称。");

        if (ProviderPreset.Find(settings.PresetId).RequiresKey && settings.ApiKey.Length == 0)
            throw new InvalidOperationException("请先填写此服务的 API 密钥。");

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(RequestTimeout);
        var token = deadline.Token;
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint(settings.BaseAddress));
        if (settings.ApiKey.Length > 0)
        {
            if (settings.ApiKey.Contains('\r') || settings.ApiKey.Contains('\n'))
                throw new InvalidOperationException("API 密钥中有换行，请重新输入。");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);
        }

        var messages = new List<object>();
        if (!string.IsNullOrWhiteSpace(instructions))
            messages.Add(new { role = "system", content = instructions });
        messages.Add(new { role = "user", content = source });

        var payload = new Dictionary<string, object>
        {
            ["model"] = settings.Model,
            ["stream"] = true,
            ["messages"] = messages
        };
        if (settings.Temperature is { } temperature)
            payload["temperature"] = temperature;
        if (settings.MaxTokens is { } maxTokens)
            payload[settings.PresetId == "openai" ? "max_completion_tokens" : "max_tokens"] = maxTokens;
        request.Content = JsonContent.Create(payload);

        try
        {
            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                string detail = await ReadErrorDetailAsync(response, token).ConfigureAwait(false);
                string message = response.StatusCode switch
                {
                    HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "密钥无效或无权使用此模型，请检查设置。",
                    HttpStatusCode.PaymentRequired => "模型服务的余额不足，请检查服务账号。",
                    HttpStatusCode.TooManyRequests => "模型服务暂时限流，请稍后重试。",
                    HttpStatusCode.BadRequest or HttpStatusCode.NotFound => "模型服务拒绝了请求，请检查 API 地址、模型名和文本长度。",
                    _ => $"模型服务返回 HTTP {(int)response.StatusCode}，请稍后重试。"
                };
                if (!string.IsNullOrEmpty(detail))
                {
                    if (settings.ApiKey.Length > 0)
                        detail = detail.Replace(settings.ApiKey, "••••", StringComparison.Ordinal);
                    message = $"{message}（{(detail.Length > 120 ? detail[..117] + "…" : detail)}）";
                }
                throw new InvalidOperationException(message);
            }

            if (string.Equals(response.Content.Headers.ContentType?.MediaType,
                "text/event-stream", StringComparison.OrdinalIgnoreCase))
            {
                await using var streamBody = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                using var reader = new StreamReader(streamBody, Encoding.UTF8);
                var builder = new StringBuilder();
                bool announcedThinking = false;
                bool finished = false;
                string? finishReason = null;

                while (true)
                {
                    string? line = await reader.ReadLineAsync(token).ConfigureAwait(false);
                    if (line is null)
                        break;

                    if (line.Length == 0 || !line.StartsWith("data:", StringComparison.Ordinal))
                        continue;

                    string data = line[5..].Trim();
                    if (data == "[DONE]")
                    {
                        finished = true;
                        break;
                    }
                    if (data.Length == 0)
                        continue;

                    using var doc = JsonDocument.Parse(data);
                    if (doc.RootElement.ValueKind != JsonValueKind.Object)
                        continue;

                    if (!doc.RootElement.TryGetProperty("choices", out var choices) ||
                        choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
                        continue;

                    var choice = choices[0];
                    if (choice.ValueKind != JsonValueKind.Object)
                        continue;
                    if (choice.TryGetProperty("finish_reason", out var reason) &&
                        reason.ValueKind == JsonValueKind.String && reason.GetString() is { Length: > 0 } value)
                    {
                        finished = true;
                        finishReason = value;
                    }

                    if (!choice.TryGetProperty("delta", out var delta) ||
                        delta.ValueKind != JsonValueKind.Object)
                        continue;

                    if (delta.TryGetProperty("content", out var content) &&
                        content.ValueKind == JsonValueKind.String &&
                        content.GetString() is { Length: > 0 } chunk)
                    {
                        builder.Append(chunk);
                        onDelta?.Invoke(chunk);
                    }
                    else if (!announcedThinking && builder.Length == 0 &&
                        delta.TryGetProperty("reasoning_content", out var reasoning) &&
                        reasoning.ValueKind == JsonValueKind.String &&
                        !string.IsNullOrEmpty(reasoning.GetString()))
                    {
                        announcedThinking = true;
                        onThinking?.Invoke();
                    }
                }

                if (!finished)
                    throw new InvalidOperationException("模型回复在完成前中断。");
                if (finishReason == "length")
                    throw new InvalidOperationException("模型已达到输出限制。");
                string result = builder.ToString();
                if (string.IsNullOrWhiteSpace(result))
                    throw new InvalidOperationException("模型没有返回可用的文本，请重试。");
                return result;
            }

            await using var body = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            using var json = await JsonDocument.ParseAsync(body, cancellationToken: token).ConfigureAwait(false);
            if (json.RootElement.ValueKind == JsonValueKind.Object &&
                json.RootElement.TryGetProperty("choices", out var fullChoices) &&
                fullChoices.ValueKind == JsonValueKind.Array && fullChoices.GetArrayLength() > 0 &&
                fullChoices[0].ValueKind == JsonValueKind.Object &&
                fullChoices[0].TryGetProperty("message", out var messageObject) &&
                messageObject.ValueKind == JsonValueKind.Object &&
                messageObject.TryGetProperty("content", out var fullContent) &&
                fullContent.ValueKind == JsonValueKind.String &&
                fullContent.GetString() is { } answer && !string.IsNullOrWhiteSpace(answer))
            {
                if (fullChoices[0].TryGetProperty("finish_reason", out var finishReason) &&
                    finishReason.ValueKind == JsonValueKind.String && finishReason.GetString() == "length")
                    throw new InvalidOperationException("模型已达到输出限制。");
                onDelta?.Invoke(answer);
                return answer;
            }

            throw new InvalidOperationException("模型没有返回可用的文本，请重试。");
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            throw new InvalidOperationException("等待模型回复超时，请重试。");
        }
        catch (HttpRequestException)
        {
            throw new InvalidOperationException("无法连接模型服务，请检查网络和 API 地址。");
        }
        catch (IOException)
        {
            throw new InvalidOperationException("读取模型回复时连接中断，请重试。");
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("模型返回的格式与 Chat Completions 接口不兼容。");
        }
    }

    private static async Task<string> ReadErrorDetailAsync(HttpResponseMessage response, CancellationToken cancellation)
    {
        try
        {
            string raw = await response.Content.ReadAsStringAsync(cancellation).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(raw))
                return "";

            if (raw.Length > 2048)
                raw = raw[..2048];

            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("error", out var errorObj) &&
                errorObj.ValueKind == JsonValueKind.Object &&
                errorObj.TryGetProperty("message", out var msgProp) &&
                msgProp.ValueKind == JsonValueKind.String &&
                msgProp.GetString() is { } message && !string.IsNullOrWhiteSpace(message))
            {
                string trimmed = message.ReplaceLineEndings(" ").Trim();
                return trimmed;
            }
        }
        catch (Exception error) when (error is JsonException or IOException or HttpRequestException)
        {
        }
        return "";
    }
}
