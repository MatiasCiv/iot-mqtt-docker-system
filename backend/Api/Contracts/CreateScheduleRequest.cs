namespace WebApplication1.Api.Contracts;

public class CreateScheduleRequest
{
    public int DayOfWeek { get; set; }

    public string StartTime { get; set; } = "";

    public int DurationMinutes { get; set; }
}
