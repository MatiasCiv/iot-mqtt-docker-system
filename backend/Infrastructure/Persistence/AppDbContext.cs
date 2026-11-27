using Microsoft.EntityFrameworkCore;
using WebApplication1.Domain.Entities;

namespace WebApplication1.Infrastructure.Persistence;

public class AppDbContext : DbContext
{
    public DbSet<Reading> Readings => Set<Reading>();
    public DbSet<Cultivo> Cultivos => Set<Cultivo>();
    public DbSet<Etapa> Etapas => Set<Etapa>();
    public DbSet<RelayStatus> RelayStatuses { get; set; }
    public DbSet<ModbusNode> ModbusNodes => Set<ModbusNode>();
    public DbSet<SensorChannel> SensorChannels => Set<SensorChannel>();
    public DbSet<RelayChannel> RelayChannels => Set<RelayChannel>();
    public DbSet<IrrigationSchedule> IrrigationSchedules => Set<IrrigationSchedule>();
    public DbSet<WellConfiguration> WellConfigurations => Set<WellConfiguration>();
    public DbSet<WellInputStatus> WellInputStatuses => Set<WellInputStatus>();

    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ModbusNode>()
            .HasIndex(node => node.Address)
            .IsUnique();

        modelBuilder.Entity<SensorChannel>()
            .HasIndex(sensor => new { sensor.NodeId, sensor.Channel })
            .IsUnique();
        modelBuilder.Entity<SensorChannel>()
            .HasIndex(sensor => sensor.DeviceId)
            .IsUnique();
        modelBuilder.Entity<SensorChannel>()
            .HasOne(sensor => sensor.Node)
            .WithMany(node => node.Sensors)
            .HasForeignKey(sensor => sensor.NodeId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<RelayChannel>()
            .HasIndex(relay => new { relay.NodeId, relay.Channel })
            .IsUnique();
        modelBuilder.Entity<RelayChannel>()
            .HasOne(relay => relay.Node)
            .WithMany(node => node.Relays)
            .HasForeignKey(relay => relay.NodeId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Cultivo>()
            .HasOne<RelayChannel>()
            .WithMany()
            .HasForeignKey(cultivo => cultivo.RelayChannelId)
            .OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<Cultivo>()
            .HasIndex(cultivo => cultivo.RelayChannelId)
            .IsUnique();

        modelBuilder.Entity<IrrigationSchedule>()
            .HasIndex(schedule => new { schedule.EtapaId, schedule.DayOfWeek, schedule.StartTime })
            .IsUnique();
        modelBuilder.Entity<IrrigationSchedule>()
            .HasOne(schedule => schedule.Etapa)
            .WithMany()
            .HasForeignKey(schedule => schedule.EtapaId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<WellConfiguration>()
            .HasKey(configuration => configuration.Id);
        modelBuilder.Entity<WellInputStatus>()
            .HasKey(status => new { status.NodeAddress, status.InputChannel });
    }
}
