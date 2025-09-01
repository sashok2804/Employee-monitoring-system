// Extensions/ApiEndpointExtensions.cs
using Microsoft.EntityFrameworkCore;
using EmployeeMonitoringServer.Data;
using EmployeeMonitoringServer.Models;
using EmployeeMonitoringServer.Services;
using EmployeeMonitoringServer.Utils;

namespace EmployeeMonitoringServer.Extensions;

public static class ApiEndpointExtensions
{
	public static void MapAdditionalEndpoints(this WebApplication app)
	{
		var api = app.MapGroup("/api");

		// ===========================================
		// REPORTING AND EXPORT ENDPOINTS
		// ===========================================

		api.MapGet("/reports/activity-csv", async (
			string? clientId,
			DateTime? from,
			DateTime? to,
			MonitoringDbContext context) =>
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

			if (from.HasValue)
				query = query.Where(a => a.Timestamp >= from.Value);

			if (to.HasValue)
				query = query.Where(a => a.Timestamp <= to.Value);

			var activities = await query.OrderByDescending(a => a.Timestamp).ToListAsync();
			var csv = ReportUtils.GenerateActivityCsvReport(activities, "Activity Report");

			return Results.Content(csv, "text/csv");
		});

		api.MapGet("/reports/clients-csv", async (MonitoringDbContext context) =>
		{
			var clients = await context.SystemInfos.OrderBy(s => s.ComputerName).ToListAsync();
			var csv = ReportUtils.GenerateClientsCsvReport(clients, "Clients Report");

			return Results.Content(csv, "text/csv");
		});

		api.MapGet("/reports/activity-json", async (
			string? clientId,
			DateTime? from,
			DateTime? to,
			MonitoringDbContext context) =>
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

			if (from.HasValue)
				query = query.Where(a => a.Timestamp >= from.Value);

			if (to.HasValue)
				query = query.Where(a => a.Timestamp <= to.Value);

			var activities = await query.OrderByDescending(a => a.Timestamp).ToListAsync();
			var stats = ReportUtils.GenerateUsageStats(activities);
			var json = ReportUtils.GenerateJsonReport(activities, "Activity Report", stats);

			return Results.Content(json, "application/json");
		});

		// ===========================================
		// IMAGE AND SCREENSHOT UTILITIES
		// ===========================================

		api.MapGet("/screenshots/{id}/thumbnail", async (int id, MonitoringDbContext context) =>
		{
			var screenshot = await context.Screenshots.FindAsync(id);
			if (screenshot == null || screenshot.ImageData.Length == 0)
				return Results.NotFound();

			try
			{
				var thumbnail = ImageUtils.CreateThumbnail(screenshot.ImageData);
				return Results.File(thumbnail, "image/jpeg");
			}
			catch
			{
				var placeholder = ImageUtils.GeneratePlaceholderThumbnail();
				return Results.File(placeholder, "image/jpeg");
			}
		});

		api.MapGet("/screenshots/{id}/info", async (int id, MonitoringDbContext context) =>
		{
			var screenshot = await context.Screenshots.FindAsync(id);
			if (screenshot == null)
				return Results.NotFound();

			var imageInfo = ImageUtils.GetImageInfo(screenshot.ImageData);

			return Results.Ok(new
			{
				Id = screenshot.Id,
				ComputerName = screenshot.ComputerName,
				UserName = screenshot.UserName,
				Timestamp = screenshot.Timestamp,
				Width = screenshot.Width,
				Height = screenshot.Height,
				Image = imageInfo
			});
		});

		api.MapPost("/screenshots/bulk-download", async (
			List<int> screenshotIds,
			MonitoringDbContext context) =>
		{
			var screenshots = await context.Screenshots
				.Where(s => screenshotIds.Contains(s.Id))
				.ToListAsync();

			if (!screenshots.Any())
				return Results.NotFound();

			// В реальной реализации здесь был бы код для создания ZIP архива
			// Для демонстрации возвращаем информацию о скриншотах
			return Results.Ok(new
			{
				message = $"Would download {screenshots.Count} screenshots",
				screenshots = screenshots.Select(s => new
				{
					s.Id,
					s.ComputerName,
					s.UserName,
					s.Timestamp,
					filename = $"screenshot-{s.ComputerName}-{s.Id}.jpg"
				})
			});
		});

		// ===========================================
		// ADVANCED ANALYTICS ENDPOINTS
		// ===========================================

		api.MapGet("/analytics/productivity-score", async (
			string clientId,
			DateTime from,
			DateTime to,
			MonitoringDbContext context) =>
		{
			var parts = clientId.Split('_');
			if (parts.Length != 2) return Results.BadRequest();

			var activities = await context.Activities
				.Where(a => a.ComputerName == parts[0] && a.UserName == parts[1]
						   && a.Timestamp >= from && a.Timestamp <= to)
				.ToListAsync();

			// Простой алгоритм расчета продуктивности
			var productiveProcesses = new[] { "excel", "word", "outlook", "teams", "chrome" };
			var totalActivities = activities.Count;
			var productiveActivities = activities.Count(a =>
				productiveProcesses.Any(p => a.ProcessName.ToLower().Contains(p)));

			var productivityScore = totalActivities > 0
				? (double)productiveActivities / totalActivities * 100
				: 0;

			return Results.Ok(new
			{
				ClientId = clientId,
				Period = new { From = from, To = to },
				TotalActivities = totalActivities,
				ProductiveActivities = productiveActivities,
				ProductivityScore = Math.Round(productivityScore, 2),
				Grade = productivityScore switch
				{
					>= 80 => "Excellent",
					>= 60 => "Good",
					>= 40 => "Average",
					>= 20 => "Below Average",
					_ => "Poor"
				}
			});
		});

		api.MapGet("/analytics/time-tracking", async (
			string clientId,
			DateTime date,
			MonitoringDbContext context) =>
		{
			var parts = clientId.Split('_');
			if (parts.Length != 2) return Results.BadRequest();

			var startDate = date.Date;
			var endDate = startDate.AddDays(1);

			var activities = await context.Activities
				.Where(a => a.ComputerName == parts[0] && a.UserName == parts[1]
						   && a.Timestamp >= startDate && a.Timestamp < endDate)
				.OrderBy(a => a.Timestamp)
				.ToListAsync();

			if (!activities.Any())
			{
				return Results.Ok(new
				{
					ClientId = clientId,
					Date = date.ToString("yyyy-MM-dd"),
					TotalWorkTime = "00:00:00",
					FirstActivity = (DateTime?)null,
					LastActivity = (DateTime?)null,
					BreakTime = "00:00:00",
					ActivitySummary = new Dictionary<string, TimeSpan>()
				});
			}

			var firstActivity = activities.First().Timestamp;
			var lastActivity = activities.Last().Timestamp;
			var totalWorkTime = lastActivity - firstActivity;

			// Группируем активности по процессам
			var processSummary = activities
				.GroupBy(a => a.ProcessName)
				.ToDictionary(
					g => g.Key,
					g => TimeSpan.FromMinutes(g.Count() * 0.5) // Примерно 30 секунд на активность
				);

			return Results.Ok(new
			{
				ClientId = clientId,
				Date = date.ToString("yyyy-MM-dd"),
				TotalWorkTime = totalWorkTime.ToString(@"hh\:mm\:ss"),
				FirstActivity = firstActivity,
				LastActivity = lastActivity,
				BreakTime = CalculateBreakTime(activities).ToString(@"hh\:mm\:ss"),
				ActivitySummary = processSummary.ToDictionary(
					kvp => kvp.Key,
					kvp => kvp.Value.ToString(@"hh\:mm\:ss")
				)
			});
		});

		// ===========================================
		// SYSTEM ADMINISTRATION ENDPOINTS
		// ===========================================

		api.MapPost("/admin/maintenance", async (MonitoringDbContext context) =>
		{
			try
			{
				// Clean up old screenshots (older than 7 days)
				var cutoffDate = DateTime.Now.AddDays(-7);
				var oldScreenshots = await context.Screenshots
					.Where(s => s.Timestamp < cutoffDate)
					.ToListAsync();

				if (oldScreenshots.Any())
				{
					context.Screenshots.RemoveRange(oldScreenshots);
				}

				// Clean up old activities (older than 30 days)
				var oldActivities = await context.Activities
					.Where(a => a.Timestamp < DateTime.Now.AddDays(-30))
					.ToListAsync();

				if (oldActivities.Any())
				{
					context.Activities.RemoveRange(oldActivities);
				}

				// Update offline status for clients
				var offlineClients = await context.SystemInfos
					.Where(s => s.LastSeen < DateTime.Now.AddMinutes(-5) && s.IsOnline)
					.ToListAsync();

				foreach (var client in offlineClients)
				{
					client.IsOnline = false;
				}

				await context.SaveChangesAsync();

				return Results.Ok(new
				{
					success = true,
					message = "Maintenance completed successfully",
					removedScreenshots = oldScreenshots.Count,
					removedActivities = oldActivities.Count,
					updatedClients = offlineClients.Count,
					timestamp = DateTime.Now
				});
			}
			catch (Exception ex)
			{
				return Results.Problem($"Maintenance failed: {ex.Message}");
			}
		});

		api.MapGet("/admin/database-info", async (MonitoringDbContext context) =>
		{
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
						Configurations = await context.ClientConfigurations.CountAsync()
					},
					Size = GetDatabaseSize(),
					LastVacuum = DateTime.Now.AddDays(-1), // Mock value
					ConnectionString = context.Database.GetConnectionString()?.Replace("Password=", "Password=***")
				};

				return Results.Ok(info);
			}
			catch (Exception ex)
			{
				return Results.Problem($"Failed to get database info: {ex.Message}");
			}
		});

		api.MapPost("/admin/optimize-database", async (MonitoringDbContext context) =>
		{
			try
			{
				// SQLite VACUUM command
				await context.Database.ExecuteSqlRawAsync("VACUUM");

				return Results.Ok(new
				{
					success = true,
					message = "Database optimized successfully",
					timestamp = DateTime.Now
				});
			}
			catch (Exception ex)
			{
				return Results.Problem($"Database optimization failed: {ex.Message}");
			}
		});

		// ===========================================
		// NOTIFICATION AND ALERT ENDPOINTS
		// ===========================================

		api.MapGet("/notifications/alerts", async (MonitoringDbContext context) =>
		{
			var alerts = new List<object>();

			// Check for offline clients
			var offlineClients = await context.SystemInfos
				.Where(s => s.LastSeen < DateTime.Now.AddMinutes(-10) && s.IsOnline)
				.ToListAsync();

			alerts.AddRange(offlineClients.Select(client => new
			{
				Type = "ClientOffline",
				Severity = "Warning",
				Message = $"Client {client.ComputerName} ({client.UserName}) has been offline for {GetOfflineTime(client.LastSeen)}",
				ClientId = client.ClientId,
				Timestamp = DateTime.Now
			}));

			// Check database size
			var dbSize = GetDatabaseSize();
			if (dbSize > 1000) // 1GB
			{
				alerts.Add(new
				{
					Type = "DatabaseSize",
					Severity = "Info",
					Message = $"Database size is {dbSize:F1} MB. Consider cleaning up old data.",
					Timestamp = DateTime.Now
				});
			}

			return Results.Ok(alerts);
		});

		api.MapPost("/notifications/dismiss", async (string alertType, string? clientId) =>
		{
			// В реальной реализации здесь был бы код для сохранения отклоненных уведомлений
			return Results.Ok(new
			{
				success = true,
				message = $"Alert {alertType} dismissed",
				clientId = clientId
			});
		});
	}

	private static TimeSpan CalculateBreakTime(List<Activity> activities)
	{
		if (activities.Count < 2) return TimeSpan.Zero;

		var breakTime = TimeSpan.Zero;
		for (int i = 1; i < activities.Count; i++)
		{
			var gap = activities[i].Timestamp - activities[i - 1].Timestamp;
			if (gap > TimeSpan.FromMinutes(5)) // Считаем перерывом если пауза больше 5 минут
			{
				breakTime = breakTime.Add(gap);
			}
		}

		return breakTime;
	}

	private static double GetDatabaseSize()
	{
		try
		{
			if (File.Exists("monitoring.db"))
			{
				var fileInfo = new FileInfo("monitoring.db");
				return fileInfo.Length / ( 1024.0 * 1024.0 ); // Size in MB
			}
		}
		catch
		{
			// Ignore errors
		}

		return 0;
	}

	private static string GetOfflineTime(DateTime lastSeen)
	{
		var offlineTime = DateTime.Now - lastSeen;

		if (offlineTime.TotalMinutes < 60)
			return $"{(int)offlineTime.TotalMinutes} minutes";

		if (offlineTime.TotalHours < 24)
			return $"{(int)offlineTime.TotalHours} hours";

		return $"{(int)offlineTime.TotalDays} days";
	}
}