using System.ComponentModel;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

// LLM-orchestrated chained tools.
// The agent receives BOTH tools. It is expected to call GetUserLocation first,
// then feed the returned city into GetWeather.
internal static class ChainedToolExample
{
    [Description("Get the user's current city based on their profile/IP. Call this first when the user refers to 'my' or 'here'.")]
    private static string GetUserLocation() => "Jakarta";

    [Description("Get the current weather for a given city. Requires a city name obtained from GetUserLocation when the user refers to 'here'.")]
    private static string GetWeather(
        [Description("City name, e.g. 'Jakarta'")] string city)
        => $"Weather in {city}: 31°C, humid, light rain.";

    public static async Task RunAsync(IChatClient chatClient, ILoggerFactory loggerFactory, string serviceName)
    {
        AIAgent agent = new ChatClientAgent(
            chatClient,
            instructions:
                "You are a weather assistant. " +
                "If the user asks about weather at 'my location' or 'here', " +
                "ALWAYS call GetUserLocation first, then call GetWeather with that city. " +
                "Keep answers brief.",
            name: "ChainedToolAgent",
            tools:
            [
                AIFunctionFactory.Create(GetUserLocation),
                AIFunctionFactory.Create(GetWeather),
            ],
            loggerFactory: loggerFactory)
            .AsBuilder()
            .UseOpenTelemetry(serviceName, otel => otel.EnableSensitiveData = true)
            .Build();

        Console.WriteLine("=== Chained tools: LLM-orchestrated tool chain ===");
        await foreach (var update in agent.RunStreamingAsync("What's the weather at my location?"))
            Console.Write(update);
        Console.WriteLine();
    }
}
