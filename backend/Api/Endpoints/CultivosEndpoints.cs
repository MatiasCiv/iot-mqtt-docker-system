using WebApplication1.Api.Contracts;
using WebApplication1.Application.Services;
using WebApplication1.Domain.Entities;

namespace WebApplication1.Api.Endpoints;

public static class CultivosEndpoints
{
    public static IEndpointRouteBuilder MapCultivosEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/cultivos", async (Cultivo cultivo, IrrigationApplicationService service) =>
        {
            try
            {
                return Results.Ok(await service.CreateCultivoAsync(cultivo));
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        app.MapPost("/cultivos/{id}/iniciar", async (int id, IrrigationApplicationService service) =>
        {
            var cultivo = await service.StartCultivoAsync(id);
            if (cultivo == null) return Results.NotFound();
            return Results.Ok(cultivo);
        });

        app.MapGet("/cultivos", async (IrrigationApplicationService service) =>
            Results.Ok(await service.GetCultivosAsync()));

        app.MapDelete("/cultivos/{id}", async (int id, IrrigationApplicationService service) =>
        {
            if (!await service.DeleteCultivoAsync(id)) return Results.NotFound();
            return Results.Ok();
        });

        app.MapGet("/cultivos/{id}/etapa-actual", async (int id, IrrigationApplicationService service) =>
        {
            var etapaActual = await service.GetCurrentStageAsync(id);
            if (etapaActual is null) return Results.NotFound();

            return Results.Ok(new
            {
                etapaActual = etapaActual.Name,
                diasTranscurridos = etapaActual.DaysElapsed
            });
        });

        app.MapPost("/modo", async (ModoRequest data, IrrigationApplicationService service) =>
        {
            try
            {
                if (!await service.SetModeAsync(data.CultivoId, data.Modo)) return Results.NotFound();
                return Results.Ok(new { mensaje = "Modo actualizado" });
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        app.MapPost("/cultivos/{id:int}/estrategia", async (
            int id,
            IrrigationStrategyRequest request,
            IrrigationApplicationService service) =>
        {
            try
            {
                if (!await service.SetIrrigationStrategyAsync(id, request.EstrategiaRiego))
                {
                    return Results.NotFound();
                }

                return Results.Ok(new { mensaje = "Estrategia de riego actualizada" });
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        app.MapPut("/cultivos/{id:int}/configuracion", async (
            int id,
            CultivoConfigurationRequest request,
            IrrigationApplicationService service) =>
        {
            try
            {
                if (!await service.UpdateCultivoConfigurationAsync(
                    id,
                    request.SensorId,
                    request.RelayChannelId,
                    request.EstrategiaRiego))
                {
                    return Results.NotFound();
                }

                return Results.Ok(new { mensaje = "Configuración del cultivo actualizada" });
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        return app;
    }
}
