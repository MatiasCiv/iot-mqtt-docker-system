using WebApplication1.Api.Contracts;
using WebApplication1.Application.Services;
using WebApplication1.Domain.Entities;

namespace WebApplication1.Api.Endpoints;

public static class EtapasEndpoints
{
    public static IEndpointRouteBuilder MapEtapasEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/etapas", async (Etapa etapa, IrrigationApplicationService service) =>
            Results.Ok(await service.CreateEtapaAsync(etapa)));

        app.MapGet("/etapas/{cultivoId}", async (int cultivoId, IrrigationApplicationService service) =>
            Results.Ok(await service.GetEtapasAsync(cultivoId)));

        app.MapGet("/etapas/{etapaId:int}/horarios", async (
            int etapaId,
            IrrigationApplicationService service) =>
            Results.Ok(await service.GetSchedulesAsync(etapaId)));

        app.MapPost("/etapas/{etapaId:int}/horarios", async (
            int etapaId,
            CreateScheduleRequest request,
            IrrigationApplicationService service) =>
        {
            try
            {
                var schedule = await service.CreateScheduleAsync(
                    etapaId,
                    request.DayOfWeek,
                    request.StartTime,
                    request.DurationMinutes);
                return Results.Created($"/etapas/{etapaId}/horarios", schedule);
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        app.MapDelete("/horarios/{id:int}", async (int id, IrrigationApplicationService service) =>
        {
            if (!await service.DeleteScheduleAsync(id)) return Results.NotFound();
            return Results.Ok();
        });

        app.MapDelete("/etapas/{id}", async (int id, IrrigationApplicationService service) =>
        {
            if (!await service.DeleteEtapaAsync(id)) return Results.NotFound();
            return Results.Ok();
        });

        return app;
    }
}
