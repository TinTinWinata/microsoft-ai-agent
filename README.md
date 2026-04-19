# Microsoft Agent Framework — POC

A minimal proof-of-concept showing the **Microsoft Agent Framework** in both **C# (.NET 8)** and **Python**, wired up to an **OpenAI-compatible endpoint** (e.g. [vLLM](https://docs.vllm.ai/)) and streaming OpenTelemetry traces/metrics to the **.NET Aspire Dashboard**.

It demonstrates three patterns of increasing complexity:

| # | Pattern | What it shows | Where |
|---|---|---|---|
| 1 | **Basic agent + tool** | Single agent, single function tool, streaming response | `dotnet/MicrosoftAgentPoc/Program.cs`, `python/main.py` |
| 2 | **Chained tools** (LLM-orchestrated) | One agent, multiple tools, model chains them (`A → B`) | `dotnet/MicrosoftAgentPoc/ChainedToolExample.cs` |
| 3 | **Agent-as-a-tool** (hierarchical) | A concierge agent delegates to specialist sub-agents exposed as tools | `dotnet/MicrosoftAgentPoc/AgentAsAToolExample.cs` |

> Python currently ships the basic pattern in `python/main.py`. Patterns 2 and 3 are implemented on the .NET side; Python ports would follow the same `Agent(client=..., tools=[...])` shape as `main.py`, using the .NET files as reference.

---

## Table of contents

- [Microsoft Agent Framework — POC](#microsoft-agent-framework--poc)
  - [Table of contents](#table-of-contents)
  - [Architecture](#architecture)
  - [Prerequisites](#prerequisites)
  - [Repository layout](#repository-layout)
  - [Environment variables](#environment-variables)
  - [Observability (Aspire Dashboard)](#observability-aspire-dashboard)
  - [Running the .NET POC](#running-the-net-poc)
  - [Running the Python POC](#running-the-python-poc)
  - [The three patterns, explained](#the-three-patterns-explained)
    - [1. Basic agent + tool — `Program.cs` / `main.py`](#1-basic-agent--tool--programcs--mainpy)
    - [2. Chained tools (LLM-orchestrated) — `ChainedToolExample.cs`](#2-chained-tools-llm-orchestrated--chainedtoolexamplecs)
    - [3. Agent-as-a-tool (hierarchical) — `AgentAsAToolExample.cs`](#3-agent-as-a-tool-hierarchical--agentasatoolexamplecs)
  - [Best practices followed](#best-practices-followed)
  - [Troubleshooting](#troubleshooting)

---

## Architecture

```
                 ┌──────────────────────────┐
                 │  vLLM / OpenAI-compatible│   http(s)://.../v1
                 │  server (Qwen3-14B-AWQ)  │◄────────────┐
                 └──────────────────────────┘             │
                                                          │ chat.completions
     ┌──────────────────────────┐                         │
     │  dotnet/MicrosoftAgentPoc│─────────────────────────┤
     │  python/ (main.py)       │─────────────────────────┘
     │                          │
     │  Agent Framework         │
     │  + function tools        │ OTLP gRPC :4317
     │  + OpenTelemetry         │─────────────────────────┐
     └──────────────────────────┘                         ▼
                                          ┌───────────────────────────┐
                                          │  Aspire Dashboard :18888  │
                                          └───────────────────────────┘
```

- **LLM transport:** OpenAI Chat Completions (not Responses API — vLLM's tool-calling surface is on `/chat/completions`).
- **Agent runtime:** `Microsoft.Agents.AI` (.NET) / `agent-framework` (Python).
- **Telemetry:** OpenTelemetry SDK → OTLP gRPC → Aspire Dashboard.

---

## Prerequisites

- **.NET 8 SDK** — for the C# project.
- **Python 3.10+** — for the Python project.
- **Docker** — to run the Aspire Dashboard.
- An **OpenAI-compatible endpoint** you can reach (vLLM, Ollama with the OpenAI shim, LiteLLM, a hosted OpenAI deployment, etc.). The samples default to **`Qwen/Qwen3-14B-AWQ`** served by vLLM; change `VllmModel` in `Program.cs` or `VLLM_MODEL` in `python/main.py` if yours differs.

> Your model **must support tool / function calling** for patterns 2 and 3 to work.

---

## Repository layout

```
.
├── dotnet/
│   ├── MicrosoftAgentPoc/            # .NET 8 console app
│   │   ├── Program.cs                # Pattern 1 + CLI dispatch to patterns 2 & 3
│   │   ├── ChainedToolExample.cs    # Pattern 2: LLM-orchestrated tool chain
│   │   ├── AgentAsAToolExample.cs   # Pattern 3: agent-as-a-tool (hierarchical)
│   │   └── MicrosoftAgentPoc.csproj
│   ├── MicrosoftAgentPoc.sln
│   └── .env.example                  # Variable list; set env in shell/IDE (no auto-load)
│
├── python/
│   ├── main.py                       # Pattern 1: basic agent + tool (+ OTLP)
│   ├── main-devui.py                 # Same agent via Agent Framework Dev UI
│   ├── requirements.txt
│   └── .env.example                  # Copy to python/.env
│
├── monitoring.yml                    # docker-compose for Aspire Dashboard
└── README.md
```

---

## Environment variables

Templates list the same variable for each stack:

```bash
# Python: scripts load python/.env via python-dotenv when this file exists
cp python/.env.example python/.env

# .NET: copy is optional documentation only — Program.cs does not load .env; export vars or use your IDE
cat dotnet/.env.example
```

| Variable | Required | Example | Notes |
|---|---|---|---|
| `VLLM_BASE_URL` | yes | `http://localhost:8000/v1` | OpenAI-compatible base URL. Include `/v1`. |

Loading `.env`:

- **.NET:** export variables in your shell, or use your IDE run profile (e.g. `.vscode/launch.json`). `Program.cs` does not load a `.env` file.
- **Python:** `main.py` and `main-devui.py` call `load_dotenv(.../python/.env)` when that file exists; you can still export vars in the shell instead.

---

## Observability (Aspire Dashboard)

Both apps export traces and metrics over **OTLP gRPC to `localhost:4317`**. Start the dashboard before running either app:

```bash
docker compose -f monitoring.yml up -d
```

Open the UI at **http://localhost:18888**. You'll see:

- **Traces** — full agent turn, each tool call as a child span, LLM requests with token usage.
- **Metrics** — HTTP client metrics for the model endpoint.
- **Logs** — console logs from the agent (info level and above).

`EnableSensitiveData = true` is set on the .NET telemetry builders (and the chat client pipeline) so prompts, tool arguments, and responses are captured — great for debugging, **not** for production. The Dev UI sample enables framework instrumentation; use `main.py` for the full OTLP path described above.

---

## Running the .NET POC

```bash
cd dotnet/MicrosoftAgentPoc

export VLLM_BASE_URL=http://localhost:8000/v1   # or however you prefer

# Pattern 1: basic agent + GetCurrentTime tool (default)
dotnet run

# Pattern 2: chained tools (GetUserLocation → GetWeather)
dotnet run -- chained-tools      # or: dotnet run -- pattern1

# Pattern 3: agent-as-a-tool (concierge → billing / shipping specialists)
dotnet run -- agent-as-tool      # or: dotnet run -- pattern4
```

Each run streams the assistant's response to stdout and flushes telemetry on exit.

---

## Running the Python POC

```bash
cd python

python -m venv .venv
source .venv/bin/activate   # Windows: .venv\Scripts\activate
pip install -r requirements.txt

# Ensure VLLM_BASE_URL is set (e.g. via python/.env or export)
export VLLM_BASE_URL=http://localhost:8000/v1

python main.py
```

This runs the **basic** pattern with OpenTelemetry export to the Aspire Dashboard (when it is running).

**Dev UI (optional):** same agent and tool, served through the Agent Framework Dev UI (browser UI, `instrumentation_enabled=True`):

```bash
python main-devui.py
```

To port patterns 2 and 3 to Python, add modules such as `chained_tool_example.py` / `agent_as_tool_example.py` following the same `Agent(client=..., tools=[...])` shape as `main.py`; the .NET example classes under `dotnet/MicrosoftAgentPoc/` are the reference.

---

## The three patterns, explained

### 1. Basic agent + tool — `Program.cs` / `main.py`

The simplest useful agent: one instruction, one function tool, streamed output.

```47:52:dotnet/MicrosoftAgentPoc/Program.cs
[Description("Get the current time for a given timezone or location.")]
static string GetCurrentTime([Description("Timezone or location to get current time for.")] string location)
{
    try { return $"The current time in {location} is {TimeZoneInfo.ConvertTime(DateTime.Now, TimeZoneInfo.FindSystemTimeZoneById(location)):yyyy-MM-dd HH:mm:ss}."; }
    catch { return $"The current time is {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC."; }
}
```

```66:77:dotnet/MicrosoftAgentPoc/Program.cs
    AIAgent agent = new ChatClientAgent(
        chatClient,
        instructions: "You are a friendly assistant. Keep your answers brief.",
        name: "MicrosoftAgentPoc",
        tools: [AIFunctionFactory.Create(GetCurrentTime)],
        loggerFactory: loggerFactory)
        .AsBuilder()
        .UseOpenTelemetry(ServiceName, otel => otel.EnableSensitiveData = true)
        .Build();

    await foreach (var update in agent.RunStreamingAsync("What is the current time."))
        Console.Write(update);
```

**Takeaway:** `ChatClientAgent` + `AIFunctionFactory.Create(...)` + `RunStreamingAsync` is all you need for a first working agent.

---

### 2. Chained tools (LLM-orchestrated) — `ChainedToolExample.cs`

Two tools are registered on a **single** agent. The model decides the order:

```
user: "What's the weather at my location?"
  → agent calls GetUserLocation()      → "Jakarta"
  → agent calls GetWeather("Jakarta")  → "31°C, humid, light rain."
  → agent replies to user
```

```29:33:dotnet/MicrosoftAgentPoc/ChainedToolExample.cs
            tools:
            [
                AIFunctionFactory.Create(GetUserLocation),
                AIFunctionFactory.Create(GetWeather),
            ],
```

**Why this matters:** you don't write the orchestration — the model does. The instructions plus clear `[Description]` attributes on each tool are the "program".

**Best practices:**

- Write tool descriptions from the model's perspective: "Call this first when the user refers to 'my' or 'here'."
- Keep tools narrow and composable (one verb, one resource).
- Use the system prompt to assert ordering when correctness depends on it.

---

### 3. Agent-as-a-tool (hierarchical) — `AgentAsAToolExample.cs`

A top-level **concierge** agent has two specialist agents — **Billing** and **Shipping** — exposed to it as if they were tools. Each specialist has its own tool chain (e.g. Billing chains `LookupAccount → GetInvoices`).

```
                ┌──────────────────┐
                │  ConciergeAgent  │
                └────────┬─────────┘
           BillingTool   │   ShippingTool
            ┌────────────┴────────────┐
            ▼                         ▼
   ┌─────────────────┐       ┌─────────────────┐
   │  BillingAgent   │       │  ShippingAgent  │
   │ LookupAccount   │       │ TrackShipment   │
   │ GetInvoices     │       └─────────────────┘
   └─────────────────┘
```

```55:67:dotnet/MicrosoftAgentPoc/AgentAsAToolExample.cs
            tools:
            [
                billingAgent.AsAIFunction(new AIFunctionFactoryOptions
                {
                    Name = "BillingTool",
                    Description = "Answers billing, account and invoice questions.",
                }),
                shippingAgent.AsAIFunction(new AIFunctionFactoryOptions
                {
                    Name = "ShippingTool",
                    Description = "Answers shipment and tracking questions.",
                }),
            ],
```

**Why this matters:** you get **separation of concerns** (each specialist has a narrow prompt and toolbelt) **and** dynamic routing for free — the concierge picks the right specialist per turn.

**Best practices:**

- Give the specialist a clear, bounded role and keep the top-level agent's instructions to *routing only* — don't duplicate domain logic.
- Name sub-agent tools like a capability (`BillingTool`), not an implementation (`CallBillingAgent`).
- Keep the same telemetry pipeline: `.AsBuilder().UseOpenTelemetry(...)` on the outer agent is sufficient; child agent calls are captured as nested spans.

---

## Best practices followed

- **Secrets stay out of the repo.** `.env` is git-ignored; `dotnet/.env.example` and `python/.env.example` are committed. The sample uses `ApiKeyCredential("EMPTY")` / `api_key="EMPTY"` because vLLM often needs no key, but the plumbing is unchanged for a real key.
- **Fail fast on misconfiguration.** Both apps raise a clear error if `VLLM_BASE_URL` is unset, rather than making a broken HTTP call.
- **Stream everything.** `RunStreamingAsync` in .NET and `agent.run(..., stream=True)` in Python give low-latency user output and make long tool chains observable as they run.
- **Instrument from day one.** OpenTelemetry is wired up with distinct service names **`MicrosoftAgentPocDotnet`** (.NET) and **`MicrosoftAgentPocPython`** (`python/main.py`) so traces are easy to tell apart in the dashboard.
- **Tool descriptions are part of the contract.** Every tool parameter has a `[Description]` / `Annotated[..., Field(description=...)]` — the model reads these verbatim.
- **Clear layout.** .NET patterns 2 and 3 live in dedicated files; `Program.cs` selects the mode from CLI args. Python keeps the basic pattern in `main.py` (and an optional Dev UI entry in `main-devui.py`).
- **Same model and endpoint defaults** across stacks so you can compare behavior fairly.

---

## Troubleshooting

| Symptom | Likely cause | Fix |
|---|---|---|
| `Set environment variable VLLM_BASE_URL ...` on startup | Variable not in the process; or for Python, missing `python/.env` | Export in shell; for Python, copy `python/.env.example` to `python/.env` |
| Agent answers without calling any tool | Model doesn't support tool calling, or description is ambiguous | Use a tool-calling-capable model; tighten `[Description]` texts |
| Tool is called but arguments are wrong/empty | Parameter description missing or unclear | Add `[Description]` / `Field(description=...)` to every parameter |
| Nothing in Aspire Dashboard | Dashboard not running, or wrong port | `docker compose -f monitoring.yml up -d`; OTLP gRPC should target `http://localhost:4317` |
| `404` / `unsupported_api` from vLLM | Wrong base URL (missing `/v1`) or wrong model name | Check `VLLM_BASE_URL` and `VllmModel` / `VLLM_MODEL` |
| Traces have no prompt/response text | Sensitive content not exported | In .NET, keep `EnableSensitiveData = true` in dev; adjust for production |
