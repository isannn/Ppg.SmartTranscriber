# FR-065 — Migrate LLM summarization from `/generate` to litellm chat/completions

Status: **Approved** (user, chat 2026-12-02 — expedited approval, mechanical migration)

## What / why

The LLM summary path (`AcpSummarizer`) calls `POST {BridgeUrl}/generate` — a
custom devin-openai endpoint outside the OpenAI spec. The new single LLM
entry point **litellm :8467** (fallback chain swe-2-1-medium → openrouter →
ollama, virtual keys, spend tracking) only serves OpenAI-compatible
`/v1/chat/completions`. To route SmartTranscriber traffic through the
fallback chain and per-service spend attribution, the call must migrate.

## FRs

- FR-065.1: `AcpSummarizer.SummarizeAsync` posts to `{BridgeUrl}/v1/chat/completions`
  with body `{model: "swe-2-1-medium", messages: [{role: "user", content: prompt}]}`,
  parses `choices[0].message.content`.
- FR-065.2: availability probe uses `/health/liveliness` (litellm unauth liveness).
- FR-065.3: default `Llm.BridgeUrl` becomes `http://127.0.0.1:8467`;
  `smarttranscriber.json` updated likewise.
- FR-065.4: bearer key — the litellm virtual key `smarttranscriber` (env, never in json).

## NFRs

- No behavior change in summary content/format; failure semantics unchanged
  (non-2xx → `InvalidOperationException`, empty content → error).
- `devin-openai` custom endpoints are no longer used anywhere in the codebase.

## Acceptance criteria

- `dotnet build` green; NUnit green.
- Manual smoke: summarize one finished job end-to-end through :8467.
