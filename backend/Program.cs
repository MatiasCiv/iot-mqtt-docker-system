using Microsoft.EntityFrameworkCore;
using MQTTnet;
using MQTTnet.Client;
using WebApplication1.Application.Abstractions;
using WebApplication1.Application.Services;
using WebApplication1.Api.Endpoints;
using WebApplication1.Infrastructure.Automation;
using WebApplication1.Infrastructure.Messaging;
using WebApplication1.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<IMqttClient>(_ => new MqttFactory().CreateMqttClient());
builder.Services.AddSingleton<MqttMessageProcessor>();
builder.Services.AddSingleton<CommunicationsDiagnosticsState>();
builder.Services.AddScoped<IIrrigationRepository, IrrigationRepository>();
builder.Services.AddScoped<IDeviceRepository, DeviceRepository>();
builder.Services.AddScoped<IWellControlRepository, WellControlRepository>();
builder.Services.AddScoped<IrrigationApplicationService>();
builder.Services.AddScoped<DeviceConfigurationService>();
builder.Services.AddScoped<IWellControlService, WellControlService>();
builder.Services.AddSingleton<MqttRelayCommandPublisher>();
builder.Services.AddSingleton<IRelayCommandPublisher>(services =>
    services.GetRequiredService<MqttRelayCommandPublisher>());
builder.Services.AddSingleton<IWellRelayCommandPublisher>(services =>
    services.GetRequiredService<MqttRelayCommandPublisher>());
builder.Services.AddScoped<HardwareApplicationService>();
builder.Services.AddHostedService<MqttConnectionService>();
builder.Services.AddHostedService<AutomationService>();
builder.Services.AddHostedService<WellAutomationService>();

var configuredDatabasePath = builder.Configuration["Database:Path"] ?? "../data/readings.db";
var databasePath = Path.GetFullPath(configuredDatabasePath, builder.Environment.ContentRootPath);
var databaseDirectory = Path.GetDirectoryName(databasePath);
if (databaseDirectory is not null)
{
    Directory.CreateDirectory(databaseDirectory);
}

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite($"Data Source={databasePath}")
           .EnableSensitiveDataLogging());

var app = builder.Build();

await DatabaseInitializer.InitializeAsync(app.Services, app.Logger);

app.MapReadingsEndpoints();
app.MapCultivosEndpoints();
app.MapEtapasEndpoints();
app.MapHardwareEndpoints();
app.MapDevicesEndpoints();
app.MapWellControlEndpoints();
app.MapCommunicationsEndpoints();

app.UseDefaultFiles();
app.UseStaticFiles();

app.Run();
