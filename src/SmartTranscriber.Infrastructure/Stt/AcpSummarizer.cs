using System.Net.Http.Json;
using System.Text.Json.Serialization;

using Microsoft.Extensions.Options;

using SmartTranscriber.Core.Options;
using SmartTranscriber.Core.Ports;

namespace SmartTranscriber.Infrastructure.Stt;

/// <summary>
/// Summarizer over the litellm gateway (:8467) — OpenAI-compatible single
/// LLM entry point with fallback chain. Primary LLM provider.
/// </summary>
public sealed class AcpSummarizer(HttpClient http, IOptions<SmartTranscriberOptions> options) : IAvailableSummarizer
{
    public string Name => "devin-acp";

    public async Task<bool> IsAvailableAsync(CancellationToken ct = default)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(3));
            var response = await http.GetAsync($"{options.Value.Llm.BridgeUrl.TrimEnd('/')}/health/liveliness", cts.Token);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public async Task<string> SummarizeAsync(string transcriptText, SmartTranscriber.Core.Dto.SummaryRequest? request, CancellationToken ct = default)
    {
        var llm = options.Value.Llm;
        var text = transcriptText.Length > llm.MaxTranscriptChars
            ? transcriptText[..llm.MaxTranscriptChars]
            : transcriptText;

        var instruction = string.IsNullOrWhiteSpace(request?.Prompt)
            ? "You summarize transcripts. Reply in the same language as the transcript. " +
              "Be concise: 5-10 bullet points, then a one-paragraph TL;DR. " +
              "Output ONLY the summary text."
            : request!.Prompt!;
        var prompt = instruction + "\n\n" + text;

        var url = $"{llm.BridgeUrl.TrimEnd('/')}/v1/chat/completions";
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(new
            {
                model = "swe-2-1-medium",
                messages = new[] { new { role = "user", content = prompt } },
            }),
        };
        if (!string.IsNullOrEmpty(llm.BridgeApiKey))
        {
            httpRequest.Headers.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", llm.BridgeApiKey);
        }

        using var response = await http.SendAsync(httpRequest, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"devin-openai returned {(int)response.StatusCode}: {body}");
        }

        var parsed = await response.Content.ReadFromJsonAsync<ChatCompletionResponse>(cancellationToken: ct);
        var content = parsed?.Choices?.FirstOrDefault()?.Message?.Content;
        return string.IsNullOrWhiteSpace(content)
            ? throw new InvalidOperationException("litellm gateway returned an empty summary")
            : content.Trim();
    }

    private sealed class ChatCompletionResponse
    {
        [JsonPropertyName("choices")] public List<Choice>? Choices { get; set; }
    }

    private sealed class Choice
    {
        [JsonPropertyName("message")] public Message? Message { get; set; }
    }

    private sealed class Message
    {
        [JsonPropertyName("content")] public string? Content { get; set; }
    }
}
