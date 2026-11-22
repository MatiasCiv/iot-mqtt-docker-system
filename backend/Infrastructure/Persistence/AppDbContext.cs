using Microsoft.EntityFrameworkCore;
using WebApplication1.Domain.Entities;

namespace WebApplication1.Infrastructure.Persistence;

public class AppDbContext : DbContext
{
    public DbSet<Reading> Readings => Set<Reading>();
    public DbSet<Cultivo> Cultivos => Set<Cultivo>();
    public DbSet<Etapa> Etapas => Set<Etapa>();
    public DbSet<RelayStatus> RelayStatuses { get; set; }

    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }
}
