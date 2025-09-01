using Microsoft.EntityFrameworkCore;
using EmployeeMonitoringServer.Data;
using EmployeeMonitoringServer.Services;
using EmployeeMonitoringServer.Models;
using EmployeeMonitoringServer.Middleware;
using EmployeeMonitoringServer.Extensions;
using System.Text.Json;
using System.Globalization;

var builder = WebApplication.CreateBuilder(args);

// Настройка часового пояса MSK+1 (UTC+4)
try
{
	var moscowTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Russian Standard Time");
	TimeZoneInfo.ClearCachedData();

	// Устанавливаем культуру для корректного отображения времени
	var culture = new CultureInfo("ru-RU");
	CultureInfo.DefaultThreadCurrentCulture = culture;
	CultureInfo.DefaultThreadCurrentUICulture = culture;

	Console.WriteLine($"Server timezone set to: {moscowTimeZone.DisplayName}");
	Console.WriteLine($"Current server time: {TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, moscowTimeZone)}");
}
catch (TimeZoneNotFoundException)
{
	// Fallback для систем где нет Russian Standard Time
	Console.WriteLine("Russian Standard Time zone not found, using UTC+4 offset");
}

// Add services to the container
builder.Services.AddRazorPages();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Database
builder.Services.AddDbContext<MonitoringDbContext>(options =>
	options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection")));

// Custom services
builder.Services.AddScoped<IMonitoringService, MonitoringService>();
builder.Services.AddScoped<IConfigurationService, ConfigurationService>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddSingleton<IRateLimitService, RateLimitService>();

// Background services
builder.Services.AddHostedService<OfflineClientChecker>();

// CORS  
builder.Services.AddCors(options =>
{
	options.AddPolicy("AllowAll", policy =>
	{
		policy.AllowAnyOrigin()
			  .AllowAnyMethod()
			  .AllowAnyHeader();
	});
});

var app = builder.Build();

// Ensure database is created and updated
using (var scope = app.Services.CreateScope())
{
	var context = scope.ServiceProvider.GetRequiredService<MonitoringDbContext>();
	await context.Database.EnsureCreatedAsync();

	// Ensure default configuration exists
	if (!await context.ClientConfigurations.AnyAsync())
	{
		var defaultConfig = new ClientConfiguration
		{
			ComputerName = null,
			UserName = null,
			ScreenshotInterval = 30,
			ActivityLogInterval = 5,
			EnableProcessMonitoring = true,
			EnableWebsiteTracking = true,
			BlockedProcesses = "",
			MonitoredProcesses = "",
			Priority = 0,
			CreatedAt = DateTime.UtcNow,
			UpdatedAt = DateTime.UtcNow
		};

		context.ClientConfigurations.Add(defaultConfig);
		await context.SaveChangesAsync();
	}

	// Mark old clients as offline based on last heartbeat
	var offlineThreshold = DateTime.UtcNow.AddMinutes(-2); // 2 minutes threshold
	var offlineClients = await context.SystemInfos
		.Where(s => s.LastSeen < offlineThreshold && s.IsOnline)
		.ToListAsync();

	foreach (var client in offlineClients)
	{
		client.IsOnline = false;
	}

	if (offlineClients.Any())
	{
		await context.SaveChangesAsync();
		Console.WriteLine($"Marked {offlineClients.Count} clients as offline");
	}
}

// Configure the HTTP request pipeline
app.UseMonitoringMiddleware(app.Environment.IsDevelopment());

if (app.Environment.IsDevelopment())
{
	app.UseSwagger();
	app.UseSwaggerUI();
}
else
{
	app.UseExceptionHandler("/Error");
	app.UseHsts();
}

if (app.Environment.IsDevelopment())
{
	// Keep HTTP for development
}
else
{
	app.UseHttpsRedirection();
}

app.UseStaticFiles();
app.UseCors("AllowAll");
app.UseRouting();

// ===========================================
// CORE CLIENT COMMUNICATION API ENDPOINTS
// ===========================================

app.MapPost("/api/systeminfo", async (SystemInfoDto dto, IMonitoringService service) =>
{
	await service.SaveSystemInfoAsync(dto);
	return Results.Ok(new { success = true, message = "System info saved" });
});

app.MapPost("/api/screenshots", async (ScreenshotDto dto, IMonitoringService service) =>
{
	await service.SaveScreenshotAsync(dto);
	return Results.Ok(new { success = true, message = "Screenshot saved" });
});

app.MapPost("/api/activities", async (List<ActivityDto> activities, IMonitoringService service) =>
{
	await service.SaveActivitiesAsync(activities);
	return Results.Ok(new { success = true, message = "Activities saved" });
});

// Исправленный heartbeat endpoint
app.MapPost("/api/heartbeat", async (JsonElement dto, IMonitoringService service, ILogger<Program> logger) =>
{
	try
	{
		var clientId = dto.GetProperty("clientId").GetString();
		var timestamp = dto.GetProperty("timestamp").GetDateTime();

		// Проверяем, есть ли поле status для offline
		var isOffline = false;
		if (dto.TryGetProperty("status", out var statusElement))
		{
			var status = statusElement.GetString();
			isOffline = status == "offline";
		}

		if (!string.IsNullOrEmpty(clientId))
		{
			var heartbeatDto = new { ClientId = clientId, Timestamp = timestamp, IsOffline = isOffline };
			await service.UpdateHeartbeatAsync(heartbeatDto);

			if (isOffline)
			{
				logger.LogWarning($"Client {clientId} explicitly marked as offline");
			}
			else
			{
				logger.LogDebug($"Heartbeat received from {clientId}");
			}

			return Results.Ok(new { success = true, message = "Heartbeat updated" });
		}

		return Results.BadRequest("Invalid heartbeat data");
	}
	catch (Exception ex)
	{
		logger.LogError(ex, "Error processing heartbeat");
		return Results.Problem($"Error processing heartbeat: {ex.Message}");
	}
});

// Исправленный configuration endpoint
app.MapGet("/api/configuration/{clientId}", async (string clientId, IConfigurationService service, ILogger<Program> logger) =>
{
	try
	{
		logger.LogInformation($"Configuration requested for client: {clientId}");

		var config = await service.GetClientConfigurationAsync(clientId);

		if (config != null)
		{
			logger.LogInformation($"Configuration found for {clientId}: Screenshot={config.ScreenshotInterval}s, Activity={config.ActivityLogInterval}s, Priority={config.Priority}");

			// Возвращаем только нужные поля для клиента
			var response = new
			{
				ScreenshotInterval = config.ScreenshotInterval,
				ActivityLogInterval = config.ActivityLogInterval,
				EnableProcessMonitoring = config.EnableProcessMonitoring,
				EnableWebsiteTracking = config.EnableWebsiteTracking,
				BlockedProcesses = config.BlockedProcesses?.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList() ?? new List<string>(),
				MonitoredProcesses = config.MonitoredProcesses?.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList() ?? new List<string>()
			};

			return Results.Ok(response);
		}
		else
		{
			logger.LogWarning($"No configuration found for client: {clientId}");
			return Results.NotFound($"Configuration not found for client: {clientId}");
		}
	}
	catch (Exception ex)
	{
		logger.LogError(ex, $"Error getting configuration for client: {clientId}");
		return Results.Problem($"Error getting configuration: {ex.Message}");
	}
});

// ===========================================
// CLIENT MANAGEMENT AND COMMANDS API ENDPOINTS
// ===========================================

app.MapGet("/api/clients", async (IMonitoringService service) =>
{
	var clients = await service.GetAllClientsAsync();
	return Results.Ok(clients);
});

// Исправленный commands endpoint
app.MapGet("/api/client/{clientId}/commands", async (string clientId, MonitoringDbContext context, ILogger<Program> logger) =>
{
	try
	{
		logger.LogDebug($"Commands requested for client: {clientId}");

		var commands = await context.ClientCommands
			.Where(c => c.ClientId == clientId && !c.IsExecuted)
			.OrderBy(c => c.CreatedAt)
			.ToListAsync();

		var response = new
		{
			Shutdown = commands.Any(c => c.Command == "shutdown"),
			RestartMonitoring = commands.Any(c => c.Command == "restart"),
			UpdateConfiguration = commands.Any(c => c.Command == "update_config")
		};

		if (commands.Any())
		{
			logger.LogInformation($"Active commands for {clientId}: Shutdown={response.Shutdown}, Restart={response.RestartMonitoring}, UpdateConfig={response.UpdateConfiguration}");
		}

		return Results.Ok(response);
	}
	catch (Exception ex)
	{
		logger.LogError(ex, $"Error getting commands for client {clientId}");
		return Results.Problem($"Error getting commands: {ex.Message}");
	}
});

// Исправленный command confirmation endpoint
app.MapPost("/api/client/command-received", async (JsonElement confirmation, MonitoringDbContext context, ILogger<Program> logger) =>
{
	try
	{
		var clientId = confirmation.GetProperty("clientId").GetString();
		var command = confirmation.GetProperty("command").GetString();

		logger.LogInformation($"Command confirmation received: {command} from client {clientId}");

		var clientCommands = await context.ClientCommands
			.Where(c => c.ClientId == clientId && c.Command == command && !c.IsExecuted)
			.ToListAsync();

		foreach (var cmd in clientCommands)
		{
			cmd.IsExecuted = true;
			cmd.ExecutedAt = DateTime.UtcNow;
			logger.LogInformation($"Marked command {cmd.Id} as executed: {command} for {clientId}");
		}

		await context.SaveChangesAsync();

		logger.LogInformation($"Confirmed {clientCommands.Count} commands for {clientId}: {command}");

		return Results.Ok(new
		{
			success = true,
			message = $"Command confirmation processed",
			commandsConfirmed = clientCommands.Count
		});
	}
	catch (Exception ex)
	{
		logger.LogError(ex, "Failed to process command confirmation");
		return Results.Problem($"Failed to confirm command: {ex.Message}");
	}
});

// Исправленный shutdown command endpoint
app.MapPost("/api/client/{clientId}/shutdown", async (string clientId, MonitoringDbContext context, ILogger<Program> logger) =>
{
	try
	{
		logger.LogWarning($"Shutdown command requested for client: {clientId}");

		// Сначала удаляем старые неисполненные команды для этого клиента
		var oldCommands = await context.ClientCommands
			.Where(c => c.ClientId == clientId && c.Command == "shutdown" && !c.IsExecuted)
			.ToListAsync();

		if (oldCommands.Any())
		{
			context.ClientCommands.RemoveRange(oldCommands);
			logger.LogDebug($"Removed {oldCommands.Count} old shutdown commands for {clientId}");
		}

		var command = new ClientCommand
		{
			ClientId = clientId,
			Command = "shutdown",
			CreatedAt = DateTime.UtcNow,
			IsExecuted = false
		};

		context.ClientCommands.Add(command);
		await context.SaveChangesAsync();

		logger.LogWarning($"Shutdown command created for client {clientId} (Command ID: {command.Id})");

		return Results.Ok(new
		{
			success = true,
			message = "Shutdown command sent",
			commandId = command.Id,
			timestamp = command.CreatedAt
		});
	}
	catch (Exception ex)
	{
		logger.LogError(ex, $"Error creating shutdown command for client {clientId}");
		return Results.Problem($"Error sending shutdown command: {ex.Message}");
	}
});

app.MapGet("/api/clients/{clientId}/stats", async (string clientId, MonitoringDbContext context) =>
{
	var parts = clientId.Split('_');
	if (parts.Length != 2) return Results.BadRequest("Invalid client ID format");

	var computerName = parts[0];
	var userName = parts[1];

	var today = DateTime.UtcNow.Date;
	var screenshotCount = await context.Screenshots
		.CountAsync(s => s.ComputerName == computerName && s.UserName == userName && s.Timestamp >= today);

	var activityCount = await context.Activities
		.CountAsync(a => a.ComputerName == computerName && a.UserName == userName && a.Timestamp >= today);

	var lastActivity = await context.Activities
		.Where(a => a.ComputerName == computerName && a.UserName == userName)
		.OrderByDescending(a => a.Timestamp)
		.FirstOrDefaultAsync();

	return Results.Ok(new
	{
		ScreenshotsToday = screenshotCount,
		ActivitiesToday = activityCount,
		LastActivity = lastActivity?.Timestamp,
		LastProcess = lastActivity?.ProcessName
	});
});

// ===========================================
// SCREENSHOT API ENDPOINTS
// ===========================================

app.MapGet("/api/screenshots/{clientId}", async (string clientId, int page, int size, MonitoringDbContext context) =>
{
	var parts = clientId.Split('_');
	if (parts.Length != 2) return Results.BadRequest("Invalid client ID");

	var screenshots = await context.Screenshots
		.Where(s => s.ComputerName == parts[0] && s.UserName == parts[1])
		.OrderByDescending(s => s.Timestamp)
		.Skip(page * size)
		.Take(size)
		.Select(s => new {
			s.Id,
			s.ComputerName,
			s.UserName,
			s.Timestamp,
			s.Width,
			s.Height,
			s.ActiveApplicationName,
			s.ActiveWindowTitle,
			s.ProcessName,
			s.IsFlagged,
			ClientId = s.ClientId
		})
		.ToListAsync();

	return Results.Ok(screenshots);
});

app.MapGet("/api/screenshots/all", async (int page, int size, string? application, MonitoringDbContext context) =>
{
	var query = context.Screenshots.AsQueryable();

	//   
	if (!string.IsNullOrEmpty(application))
	{
		query = query.Where(s => s.ActiveApplicationName.Contains(application) || s.ProcessName.Contains(application));
	}

	var screenshots = await query
		.OrderByDescending(s => s.Timestamp)
		.Skip(page * size)
		.Take(size)
		.Select(s => new {
			s.Id,
			s.ComputerName,
			s.UserName,
			s.Timestamp,
			s.Width,
			s.Height,
			s.ActiveApplicationName,
			s.ActiveWindowTitle,
			s.ProcessName,
			s.IsFlagged,
			ClientId = s.ClientId
		})
		.ToListAsync();

	return Results.Ok(screenshots);
});

app.MapGet("/api/screenshots/{id}/image", async (int id, MonitoringDbContext context) =>
{
	var screenshot = await context.Screenshots.FindAsync(id);
	if (screenshot == null || screenshot.ImageData.Length == 0)
		return Results.NotFound();

	return Results.File(screenshot.ImageData, "image/jpeg");
});

// Исправленный flag endpoint
app.MapPost("/api/screenshots/{id}/flag", async (int id, MonitoringDbContext context, ILogger<Program> logger) =>
{
	try
	{
		logger.LogDebug($"Toggling flag for screenshot ID: {id}");

		var screenshot = await context.Screenshots.FindAsync(id);
		if (screenshot == null)
		{
			logger.LogWarning($"Screenshot not found: ID {id}");
			return Results.NotFound(new { error = "Screenshot not found" });
		}

		screenshot.IsFlagged = !screenshot.IsFlagged;
		await context.SaveChangesAsync();

		logger.LogInformation($"Screenshot {id} flag toggled to: {screenshot.IsFlagged}");

		return Results.Ok(new
		{
			success = true,
			flagged = screenshot.IsFlagged,
			message = screenshot.IsFlagged ? "Screenshot flagged" : "Screenshot unflagged"
		});
	}
	catch (Exception ex)
	{
		logger.LogError(ex, $"Error toggling flag for screenshot {id}");
		return Results.Problem($"Error toggling flag: {ex.Message}");
	}
});

app.MapDelete("/api/screenshots/{id}", async (int id, MonitoringDbContext context) =>
{
	var screenshot = await context.Screenshots.FindAsync(id);
	if (screenshot == null)
		return Results.NotFound();

	context.Screenshots.Remove(screenshot);
	await context.SaveChangesAsync();
	return Results.Ok(new { success = true, message = "Screenshot deleted" });
});

//     
app.MapGet("/api/screenshots/applications", async (MonitoringDbContext context) =>
{
	var applications = await context.Screenshots
		.Where(s => !string.IsNullOrEmpty(s.ActiveApplicationName))
		.GroupBy(s => s.ActiveApplicationName)
		.Select(g => new {
			Name = g.Key,
			Count = g.Count(),
			LastUsed = g.Max(s => s.Timestamp)
		})
		.OrderByDescending(a => a.Count)
		.Take(50)
		.ToListAsync();

	return Results.Ok(applications);
});

// ===========================================
// ACTIVITY API ENDPOINTS
// ===========================================

// ИСПРАВЛЕНО: Убран лимит Take(1000)
app.MapGet("/api/activities/{clientId}", async (string clientId, DateTime from, DateTime to, MonitoringDbContext context) =>
{
	var parts = clientId.Split('_');
	if (parts.Length != 2) return Results.BadRequest("Invalid client ID");

	var activities = await context.Activities
		.Where(a => a.ComputerName == parts[0] && a.UserName == parts[1]
				   && a.Timestamp >= from && a.Timestamp <= to)
		.OrderByDescending(a => a.Timestamp)
		.ToListAsync(); // УБРАН .Take(1000)

	return Results.Ok(activities);
});

// ИСПРАВЛЕНО: Убран лимит Take(1000)
app.MapGet("/api/activities/all", async (DateTime from, DateTime to, MonitoringDbContext context) =>
{
	var activities = await context.Activities
		.Where(a => a.Timestamp >= from && a.Timestamp <= to)
		.OrderByDescending(a => a.Timestamp)
		.ToListAsync(); // УБРАН .Take(1000)

	return Results.Ok(activities);
});

// ===========================================
// DASHBOARD AND REPORTING API ENDPOINTS
// ===========================================

app.MapGet("/api/dashboard-stats", async (IReportService reportService) =>
{
	var stats = await reportService.GetDashboardStatsAsync();
	return Results.Ok(stats);
});

// Исправленный system health endpoint с московским временем
app.MapGet("/api/system-health", async (MonitoringDbContext context) =>
{
	try
	{
		var clientCount = await context.SystemInfos.CountAsync();
		var onlineCount = await context.SystemInfos.CountAsync(s => s.IsOnline);
		var screenshotCount = await context.Screenshots.CountAsync();
		var activityCount = await context.Activities.CountAsync();

		long dbSize = 0;
		try
		{
			if (File.Exists("monitoring.db"))
			{
				dbSize = new FileInfo("monitoring.db").Length;
			}
		}
		catch
		{
			dbSize = 0;
		}

		return Results.Ok(new
		{
			Status = "Healthy",
			TotalClients = clientCount,
			OnlineClients = onlineCount,
			OfflineClients = clientCount - onlineCount,
			TotalScreenshots = screenshotCount,
			TotalActivities = activityCount,
			DatabaseSize = dbSize,
			DatabaseSizeMB = Math.Round(dbSize / 1024.0 / 1024.0, 2),
			Timestamp = MoscowTime.Now, // Используем московское время
			TimestampUtc = DateTime.UtcNow,
			TimeZone = "MSK+1 (UTC+4)"
		});
	}
	catch (Exception ex)
	{
		return Results.Problem($"Health check failed: {ex.Message}");
	}
});

//    
app.MapGet("/api/analytics/hourly-activity", async (string? clientId, DateTime date, MonitoringDbContext context) =>
{
	var query = context.Activities.AsQueryable();

	if (!string.IsNullOrEmpty(clientId))
	{
		var parts = clientId.Split('_');
		if (parts.Length == 2)
		{
			query = query.Where(a => a.ComputerName == parts[0] && a.UserName == parts[1]);
		}
	}

	var hourlyData = await query
		.Where(a => a.Timestamp.Date == date.Date)
		.GroupBy(a => a.Timestamp.Hour)
		.Select(g => new { Hour = g.Key, Count = g.Count() })
		.OrderBy(x => x.Hour)
		.ToListAsync();

	//    
	var result = Enumerable.Range(0, 24)
		.Select(hour => new {
			Hour = hour,
			Count = hourlyData.FirstOrDefault(h => h.Hour == hour)?.Count ?? 0
		})
		.ToList();

	return Results.Ok(result);
});

app.MapGet("/api/analytics/process-usage", async (string? clientId, DateTime from, DateTime to, MonitoringDbContext context) =>
{
	var query = context.Activities.AsQueryable();

	if (!string.IsNullOrEmpty(clientId))
	{
		var parts = clientId.Split('_');
		if (parts.Length == 2)
		{
			query = query.Where(a => a.ComputerName == parts[0] && a.UserName == parts[1]);
		}
	}

	var processData = await query
		.Where(a => a.Timestamp >= from && a.Timestamp <= to)
		.GroupBy(a => a.ProcessName)
		.Select(g => new {
			Process = g.Key,
			Count = g.Count(),
			TotalMemory = g.Sum(x => x.MemoryUsage),
			AvgCpuUsage = g.Average(x => x.CpuUsage),
			AvgMemoryMB = g.Average(x => x.MemoryUsage) / ( 1024.0 * 1024.0 )
		})
		.OrderByDescending(x => x.Count)
		.Take(10)
		.ToListAsync();

	return Results.Ok(processData);
});

// ===========================================
// CONFIGURATION API ENDPOINTS
// ===========================================

app.MapGet("/api/configurations", async (IConfigurationService service) =>
{
	var configs = await service.GetAllConfigurationsAsync();
	return Results.Ok(configs);
});

app.MapPost("/api/configurations", async (ClientConfiguration config, IConfigurationService service) =>
{
	await service.SaveConfigurationAsync(config);
	return Results.Ok(new { success = true, message = "Configuration saved" });
});

app.MapDelete("/api/configurations/{id}", async (int id, IConfigurationService service) =>
{
	await service.DeleteConfigurationAsync(id);
	return Results.Ok(new { success = true, message = "Configuration deleted" });
});

app.MapGet("/api/configuration-conflicts", async (IConfigurationService service) =>
{
	var conflicts = await service.GetConfigurationConflictsAsync();
	return Results.Ok(conflicts);
});

// ===========================================
// ADMIN API ENDPOINTS
// ===========================================

app.MapGet("/api/admin/database-info", async (MonitoringDbContext context) =>
{
	static double GetDatabaseSize()
	{
		try
		{
			if (File.Exists("monitoring.db"))
			{
				var fileInfo = new FileInfo("monitoring.db");
				return fileInfo.Length; // Size in bytes
			}
		}
		catch
		{
			// Ignore errors
		}

		return 0;
	}
	try
	{
		var info = new
		{
			DatabasePath = "monitoring.db",
			Tables = new
			{
				SystemInfos = await context.SystemInfos.CountAsync(),
				Screenshots = await context.Screenshots.CountAsync(),
				Activities = await context.Activities.CountAsync(),
				Configurations = await context.ClientConfigurations.CountAsync(),
				Commands = await context.ClientCommands.CountAsync()
			},
			Size = GetDatabaseSize(),
			LastVacuum = DateTime.UtcNow.AddDays(-1), // Mock value
			ConnectionString = context.Database.GetConnectionString()?.Replace("Password=", "Password=***")
		};

		return Results.Ok(info);
	}
	catch (Exception ex)
	{
		return Results.Problem($"Failed to get database info: {ex.Message}");
	}
});

app.MapGet("/api/admin/database-stats", async (MonitoringDbContext context) =>
{
	static double GetDatabaseSize()
	{
		try
		{
			if (File.Exists("monitoring.db"))
			{
				var fileInfo = new FileInfo("monitoring.db");
				return fileInfo.Length; // Size in bytes
			}
		}
		catch
		{
			// Ignore errors
		}

		return 0;
	}
	try
	{
		var totalSystemInfos = await context.SystemInfos.CountAsync();
		var totalScreenshots = await context.Screenshots.CountAsync();
		var totalActivities = await context.Activities.CountAsync();
		var totalConfigurations = await context.ClientConfigurations.CountAsync();

		// Получаем даты первого и последнего скриншота
		DateTime? oldestScreenshot = null;
		DateTime? newestScreenshot = null;
		if (totalScreenshots > 0)
		{
			oldestScreenshot = await context.Screenshots.MinAsync(s => s.Timestamp);
			newestScreenshot = await context.Screenshots.MaxAsync(s => s.Timestamp);
		}

		// Получаем даты первой и последней активности
		DateTime? oldestActivity = null;
		DateTime? newestActivity = null;
		if (totalActivities > 0)
		{
			oldestActivity = await context.Activities.MinAsync(a => a.Timestamp);
			newestActivity = await context.Activities.MaxAsync(a => a.Timestamp);
		}

		var stats = new
		{
			TotalSystemInfos = totalSystemInfos,
			TotalScreenshots = totalScreenshots,
			TotalActivities = totalActivities,
			TotalConfigurations = totalConfigurations,
			OldestScreenshot = oldestScreenshot,
			NewestScreenshot = newestScreenshot,
			OldestActivity = oldestActivity,
			NewestActivity = newestActivity,
			DatabaseSizeMB = Math.Round(GetDatabaseSize() / 1024.0 / 1024.0, 2),
			GeneratedAt = DateTime.UtcNow
		};

		return Results.Ok(stats);
	}
	catch (Exception ex)
	{
		return Results.Problem($"Failed to get database stats: {ex.Message}");
	}
});

// ===========================================
// ADDITIONAL API ENDPOINTS
// ===========================================

app.MapAdditionalEndpoints();

// ===========================================
// WEB PAGES (RAZOR PAGES)
// ===========================================

app.MapRazorPages();

// Redirect root to Dashboard
app.MapGet("/", () => Results.Redirect("/Dashboard"));

Console.WriteLine("=== Employee Monitoring Server Started ===");
Console.WriteLine($"Environment: {app.Environment.EnvironmentName}");
Console.WriteLine($"URLs: {string.Join(", ", builder.Configuration["Kestrel:Endpoints:Http:Url"])}");
Console.WriteLine("API Documentation: /swagger (in Development)");
Console.WriteLine("===============================================");

app.Run();

// ===========================================
// HELPER CLASSES AND METHODS (MOVED TO END)
// ===========================================

// Helper classes and methods
public static class MoscowTime
{
	private static readonly TimeZoneInfo MoscowTimeZone;

	static MoscowTime()
	{
		try
		{
			MoscowTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Russian Standard Time");
		}
		catch (TimeZoneNotFoundException)
		{
			// Создаем кастомный часовой пояс UTC+4
			MoscowTimeZone = TimeZoneInfo.CreateCustomTimeZone(
				"Moscow+1",
				TimeSpan.FromHours(4),
				"Moscow+1 Standard Time",
				"Moscow+1 Standard Time"
			);
		}
	}

	public static DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, MoscowTimeZone);

	public static DateTime ConvertFromUtc(DateTime utcDateTime)
	{
		return TimeZoneInfo.ConvertTimeFromUtc(utcDateTime, MoscowTimeZone);
	}

	public static DateTime ConvertToUtc(DateTime moscowDateTime)
	{
		return TimeZoneInfo.ConvertTimeToUtc(moscowDateTime, MoscowTimeZone);
	}
}

public class OfflineClientChecker : BackgroundService
{
	private readonly IServiceProvider _serviceProvider;
	private readonly ILogger<OfflineClientChecker> _logger;

	public OfflineClientChecker(IServiceProvider serviceProvider, ILogger<OfflineClientChecker> logger)
	{
		_serviceProvider = serviceProvider;
		_logger = logger;
	}

	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		while (!stoppingToken.IsCancellationRequested)
		{
			try
			{
				using var scope = _serviceProvider.CreateScope();
				var context = scope.ServiceProvider.GetRequiredService<MonitoringDbContext>();

				// Более агрессивная проверка - клиенты offline через 5 секунд
				var offlineThreshold = DateTime.UtcNow.AddSeconds(-5);
				var offlineClients = await context.SystemInfos
					.Where(s => s.LastSeen < offlineThreshold && s.IsOnline)
					.ToListAsync(stoppingToken);

				if (offlineClients.Any())
				{
					foreach (var client in offlineClients)
					{
						client.IsOnline = false;
						_logger.LogInformation($"Marked client {client.ClientId} as offline (last seen: {client.LastSeen})");
					}

					await context.SaveChangesAsync(stoppingToken);
					_logger.LogInformation($"Marked {offlineClients.Count} clients as offline due to inactivity");
				}

				// Проверяем каждые 30 секунд
				await Task.Delay(30000, stoppingToken);
			}
			catch (Exception ex)
			{
				_logger.LogError(ex, "Error in offline client checker");
				await Task.Delay(60000, stoppingToken); // Wait longer on error
			}
		}

	}
}
