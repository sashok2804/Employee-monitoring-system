using Microsoft.EntityFrameworkCore;
using EmployeeMonitoringServer.Models;
using System.Collections.Generic;
using System.Reflection.Emit;

namespace EmployeeMonitoringServer.Data;

public class MonitoringDbContext : DbContext
{
	public MonitoringDbContext(DbContextOptions<MonitoringDbContext> options) : base(options) { }

	public DbSet<SystemInfo> SystemInfos { get; set; }
	public DbSet<Screenshot> Screenshots { get; set; }
	public DbSet<Activity> Activities { get; set; }
	public DbSet<ClientConfiguration> ClientConfigurations { get; set; }
	public DbSet<ClientCommand> ClientCommands { get; set; }

	protected override void OnModelCreating(ModelBuilder modelBuilder)
	{
		// SystemInfo
		modelBuilder.Entity<SystemInfo>(entity =>
		{
			entity.HasKey(e => e.Id);
			entity.HasIndex(e => new { e.ComputerName, e.UserName }).IsUnique();
			entity.Property(e => e.ComputerName).IsRequired().HasMaxLength(100);
			entity.Property(e => e.UserName).IsRequired().HasMaxLength(100);
			entity.Property(e => e.Domain).HasMaxLength(100);
			entity.Property(e => e.OperatingSystem).HasMaxLength(200);
			entity.Property(e => e.ClientVersion).HasMaxLength(50);
		});

		// Screenshot
		modelBuilder.Entity<Screenshot>(entity =>
		{
			entity.HasKey(e => e.Id);
			entity.HasIndex(e => new { e.ComputerName, e.UserName, e.Timestamp });
			entity.HasIndex(e => e.ProcessName); // Индекс для быстрой сортировки по приложениям
			entity.HasIndex(e => e.ActiveApplicationName); // Индекс для сортировки по приложениям
			entity.Property(e => e.ComputerName).IsRequired().HasMaxLength(100);
			entity.Property(e => e.UserName).IsRequired().HasMaxLength(100);
			entity.Property(e => e.ImageData).IsRequired();
			entity.Property(e => e.ActiveApplicationName).HasMaxLength(200);
			entity.Property(e => e.ActiveWindowTitle).HasMaxLength(500);
			entity.Property(e => e.ProcessName).HasMaxLength(200);
		});

		// Activity
		modelBuilder.Entity<Activity>(entity =>
		{
			entity.HasKey(e => e.Id);
			entity.HasIndex(e => new { e.ComputerName, e.UserName, e.Timestamp });
			entity.HasIndex(e => e.ProcessName); // Индекс для быстрого поиска по процессам
			entity.Property(e => e.ComputerName).IsRequired().HasMaxLength(100);
			entity.Property(e => e.UserName).IsRequired().HasMaxLength(100);
			entity.Property(e => e.ActivityType).HasMaxLength(50);
			entity.Property(e => e.ProcessName).HasMaxLength(200);
			entity.Property(e => e.ApplicationName).HasMaxLength(500);
			entity.Property(e => e.WindowTitle).HasMaxLength(500);
		});

		// ClientConfiguration
		modelBuilder.Entity<ClientConfiguration>(entity =>
		{
			entity.HasKey(e => e.Id);
			entity.HasIndex(e => new { e.ComputerName, e.UserName }).IsUnique();
			entity.Property(e => e.ComputerName).HasMaxLength(100);
			entity.Property(e => e.UserName).HasMaxLength(100);
		});

		// ClientCommand
		modelBuilder.Entity<ClientCommand>(entity =>
		{
			entity.HasKey(e => e.Id);
			entity.HasIndex(e => new { e.ClientId, e.IsExecuted });
			entity.Property(e => e.ClientId).IsRequired().HasMaxLength(200);
			entity.Property(e => e.Command).IsRequired().HasMaxLength(50);
		});
	}
}