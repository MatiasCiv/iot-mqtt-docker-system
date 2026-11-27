using WebApplication1.Api.Contracts;
using WebApplication1.Application.Services;

namespace WebApplication1.Api.Endpoints;

public static class DevicesEndpoints
{
    public static IEndpointRouteBuilder MapDevicesEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/nodos", async (DeviceConfigurationService service) =>
            Results.Ok(await service.GetNodesAsync()));

        app.MapPost("/nodos", async (CreateNodeRequest request, DeviceConfigurationService service) =>
        {
            var result = await service.CreateNodeAsync(request.Name, request.Address);
            return result.Succeeded
                ? Results.Created($"/nodos/{result.Value!.Id}", result.Value)
                : Results.BadRequest(new { error = result.Error });
        });

        app.MapPut("/nodos/{nodeId:int}", async (
            int nodeId,
            CreateNodeRequest request,
            DeviceConfigurationService service) =>
        {
            var result = await service.UpdateNodeAsync(nodeId, request.Name, request.Address);
            return result.Succeeded
                ? Results.Ok(result.Value)
                : Results.BadRequest(new { error = result.Error });
        });

        app.MapPost("/nodos/{nodeId:int}/sensores", async (
            int nodeId,
            CreateChannelRequest request,
            DeviceConfigurationService service) =>
        {
            var result = await service.AddSensorAsync(nodeId, request.Channel, request.Name);
            return result.Succeeded
                ? Results.Created($"/nodos/{nodeId}", result.Value)
                : Results.BadRequest(new { error = result.Error });
        });

        app.MapPut("/nodos/{nodeId:int}/sensores/{sensorId:int}", async (
            int nodeId,
            int sensorId,
            CreateChannelRequest request,
            DeviceConfigurationService service) =>
        {
            var result = await service.UpdateSensorAsync(nodeId, sensorId, request.Channel, request.Name);
            return result.Succeeded
                ? Results.Ok(result.Value)
                : Results.BadRequest(new { error = result.Error });
        });

        app.MapDelete("/nodos/{nodeId:int}/sensores/{sensorId:int}", async (
            int nodeId,
            int sensorId,
            DeviceConfigurationService service) =>
        {
            var result = await service.DeleteSensorAsync(nodeId, sensorId);
            return result.Succeeded ? Results.Ok() : Results.BadRequest(new { error = result.Error });
        });

        app.MapPost("/nodos/{nodeId:int}/sensores/{sensorId:int}/calibracion/{point}", async (
            int nodeId,
            int sensorId,
            string point,
            DeviceConfigurationService service) =>
        {
            var result = await service.CaptureSensorCalibrationAsync(nodeId, sensorId, point);
            return result.Succeeded
                ? Results.Ok(result.Value)
                : Results.BadRequest(new { error = result.Error });
        });

        app.MapDelete("/nodos/{nodeId:int}/sensores/{sensorId:int}/calibracion", async (
            int nodeId,
            int sensorId,
            DeviceConfigurationService service) =>
        {
            var result = await service.ClearSensorCalibrationAsync(nodeId, sensorId);
            return result.Succeeded ? Results.Ok() : Results.BadRequest(new { error = result.Error });
        });

        app.MapPost("/nodos/{nodeId:int}/reles", async (
            int nodeId,
            CreateChannelRequest request,
            DeviceConfigurationService service) =>
        {
            var result = await service.AddRelayAsync(nodeId, request.Channel, request.Name);
            return result.Succeeded
                ? Results.Created($"/nodos/{nodeId}", result.Value)
                : Results.BadRequest(new { error = result.Error });
        });

        app.MapPut("/nodos/{nodeId:int}/reles/{relayId:int}", async (
            int nodeId,
            int relayId,
            CreateChannelRequest request,
            DeviceConfigurationService service) =>
        {
            var result = await service.UpdateRelayAsync(nodeId, relayId, request.Channel, request.Name);
            return result.Succeeded
                ? Results.Ok(result.Value)
                : Results.BadRequest(new { error = result.Error });
        });

        app.MapDelete("/nodos/{nodeId:int}/reles/{relayId:int}", async (
            int nodeId,
            int relayId,
            DeviceConfigurationService service) =>
        {
            var result = await service.DeleteRelayAsync(nodeId, relayId);
            return result.Succeeded ? Results.Ok() : Results.BadRequest(new { error = result.Error });
        });

        return app;
    }
}
