using System.ClientModel;
using System.ComponentModel;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using OpenAI;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

const string ServiceName = "MicrosoftAgentPocDotnet";
const string OtlpEndpoint = "http://localhost:4317";
var vllmBaseUrl = Environment.GetEnvironmentVariable("VLLM_BASE_URL");
if (string.IsNullOrWhiteSpace(vllmBaseUrl))
    throw new InvalidOperationException(
        "Set environment variable VLLM_BASE_URL to your OpenAI-compatible API base URL (for example http://localhost:8000/v1).");
const string VllmModel = "Qwen/Qwen3-14B-AWQ";

var resourceBuilder = ResourceBuilder.CreateDefault().AddService(ServiceName);

using var tracerProvider = Sdk.CreateTracerProviderBuilder()
    .SetResourceBuilder(resourceBuilder)
    .AddSource(ServiceName)
    .AddHttpClientInstrumentation()
    .AddOtlpExporter(o => { o.Endpoint = new Uri(OtlpEndpoint); o.Protocol = OtlpExportProtocol.Grpc; })
    .Build();

using var meterProvider = Sdk.CreateMeterProviderBuilder()
    .SetResourceBuilder(resourceBuilder)
    .AddMeter(ServiceName)
    .AddHttpClientInstrumentation()
    .AddOtlpExporter(o => { o.Endpoint = new Uri(OtlpEndpoint); o.Protocol = OtlpExportProtocol.Grpc; })
    .Build();

using var loggerFactory = LoggerFactory.Create(b => b.AddConsole().SetMinimumLevel(LogLevel.Information));

// Agent
var openAI = new OpenAIClient(new ApiKeyCredential("EMPTY"), new OpenAIClientOptions { Endpoint = new Uri(vllmBaseUrl) });

IChatClient chatClient = openAI.GetChatClient(VllmModel).AsIChatClient()
    .AsBuilder()
    .UseOpenTelemetry(loggerFactory, ServiceName, otel => otel.EnableSensitiveData = true)
    .Build();

[Description("Get the current time for a given timezone or location.")]
static string GetCurrentTime([Description("Timezone or location to get current time for.")] string location)
{
    try { return $"The current time in {location} is {TimeZoneInfo.ConvertTime(DateTime.Now, TimeZoneInfo.FindSystemTimeZoneById(location)):yyyy-MM-dd HH:mm:ss}."; }
    catch { return $"The current time is {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC."; }
}

var mode = args.Length > 0 ? args[0].ToLowerInvariant() : "default";

if (mode == "chained-tools" || mode == "pattern1")
{
    await ChainedToolExample.RunAsync(chatClient, loggerFactory, ServiceName);
}
else if (mode == "agent-as-tool" || mode == "pattern4")
{
    await AgentAsAToolExample.RunAsync(chatClient, loggerFactory, ServiceName);
}
else
{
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

    Console.WriteLine();
}

tracerProvider.ForceFlush();
meterProvider.ForceFlush();
