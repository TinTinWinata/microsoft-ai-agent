using System.ComponentModel;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

// Agent-as-a-tool (hierarchical).
// A top-level "concierge" agent has two specialist sub-agents registered as tools.
// Each specialist owns its own chain of tools and reasoning.
internal static class AgentAsAToolExample
{
    [Description("Look up a customer account by email.")]
    private static string LookupAccount(
        [Description("Customer email")] string email)
        => $"ACC-{email.GetHashCode():X}";

    [Description("Get the outstanding invoice total for an account.")]
    private static string GetInvoices(
        [Description("Account id, e.g. ACC-ABC123")] string accountId)
        => $"{accountId} has 2 open invoices totaling $245.00.";

    [Description("Get the current status of a shipment by tracking number.")]
    private static string TrackShipment(
        [Description("Tracking number")] string trackingNumber)
        => $"Shipment {trackingNumber}: in transit, ETA tomorrow.";

    public static async Task RunAsync(IChatClient chatClient, ILoggerFactory loggerFactory, string serviceName)
    {
        AIAgent billingAgent = new ChatClientAgent(
            chatClient,
            instructions:
                "You handle billing. Given an email, call LookupAccount FIRST to get the accountId, " +
                "then call GetInvoices with that accountId. Report the total briefly.",
            name: "BillingAgent",
            tools:
            [
                AIFunctionFactory.Create(LookupAccount),
                AIFunctionFactory.Create(GetInvoices),
            ],
            loggerFactory: loggerFactory);

        AIAgent shippingAgent = new ChatClientAgent(
            chatClient,
            instructions: "You handle shipping. Use TrackShipment for tracking numbers.",
            name: "ShippingAgent",
            tools: [AIFunctionFactory.Create(TrackShipment)],
            loggerFactory: loggerFactory);

        AIAgent concierge = new ChatClientAgent(
            chatClient,
            instructions:
                "You are a concierge. Route billing/invoice questions to BillingTool " +
                "and shipment/tracking questions to ShippingTool. " +
                "Pass the user's request as-is to the chosen tool.",
            name: "ConciergeAgent",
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
            loggerFactory: loggerFactory)
            .AsBuilder()
            .UseOpenTelemetry(serviceName)
            .Build();

        Console.WriteLine("=== Agent-as-tool: hierarchical agents ===");
        await foreach (var update in concierge.RunStreamingAsync(
            "My email is jane@example.com - how much do I owe?"))
            Console.Write(update);
        Console.WriteLine();

        Console.WriteLine();
        await foreach (var update in concierge.RunStreamingAsync(
            "Where is my package with tracking number TRK-9931?"))
            Console.Write(update);
        Console.WriteLine();
    }
}
