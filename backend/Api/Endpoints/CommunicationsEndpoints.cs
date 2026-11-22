using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MQTTnet;
using MQTTnet.Client;
using WebApplication1.Infrastructure.Messaging;
using WebApplication1.Infrastructure.Persistence;

namespace WebApplication1.Api.Endpoints;

public static class CommunicationsEndpoints
{
    private const int MaximumGatewayNodes = 32;

    public static IEndpointRouteBuilder MapCommunicationsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/communications/status", (IMqttClient mqttClient, CommunicationsDiagnosticsState state) =>
            Results.Ok(state.GetSnapshot(mqttClient.IsConnected)));

        app.MapPost("/communications/test", async (
            AppDbContext db,
            IMqttClient mqttClient,
            CancellationToken cancellationToken) =>
        {
            if (!mqttClient.IsConnected)
            {
                return Results.Problem(
                    "El backend no está conectado al broker MQTT.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            var nodeAddresses = await db.ModbusNodes
                .OrderBy(node => node.Address)
                .Select(node => node.Address)
                .ToListAsync(cancellationToken);
            if (nodeAddresses.Count > MaximumGatewayNodes)
            {
                return Results.Conflict(new
                {
                    error = $"El gateway admite como máximo {MaximumGatewayNodes} nodos activos."
                });
            }

            await PublishTestCommandAsync(mqttClient, new { operation = "gatewayPing" }, cancellationToken);
            foreach (var address in nodeAddresses)
            {
                await PublishTestCommandAsync(
                    mqttClient,
                    new { operation = "testNode", nodeAddress = address },
                    cancellationToken);
            }

            return Results.Accepted(value: new
            {
                message = "Prueba enviada; no activa ni desactiva relés.",
                nodeAddresses
            });
        });

        return app;
    }

    private static Task PublishTestCommandAsync(
        IMqttClient mqttClient,
        object command,
        CancellationToken cancellationToken)
    {
        var message = new MqttApplicationMessageBuilder()
            .WithTopic("rs485/commands")
            .WithPayload(JsonSerializer.Serialize(command))
            .Build();
        return mqttClient.PublishAsync(message, cancellationToken);
    }
}
