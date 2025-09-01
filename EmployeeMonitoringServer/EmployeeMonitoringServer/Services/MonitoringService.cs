using Microsoft.EntityFrameworkCore;
using EmployeeMonitoringServer.Data;
using EmployeeMonitoringServer.Models;

namespace EmployeeMonitoringServer.Services;

public class MonitoringService : IMonitoringService
{
	private readonly MonitoringDbContext _context;
	private readonly ILogger<MonitoringService> _logger;

	public MonitoringService(MonitoringDbContext context, ILogger<MonitoringService> logger)
	{
		_context = context;
		_logger = logger;
	}

	public async Task SaveSystemInfoAsync(SystemInfoDto dto)
	{
		try
		{
			var existing = await _context.SystemInfos
				.FirstOrDefaultAsync(s => s.ComputerName == dto.ComputerName && s.UserName == dto.UserName);

			if (existing != null)
			{
				existing.LastSeen = dto.LastSeen;
				existing.IsOnline = true;
				existing.OperatingSystem = dto.OperatingSystem;
				existing.ClientVersion = dto.ClientVersion;
				existing.Domain = dto.Domain;

				_logger.LogDebug($"Updated system info for {existing.ClientId}");
			}
			else
			{
				var systemInfo = new SystemInfo
				{
					ComputerName = dto.ComputerName,
					UserName = dto.UserName,
					Domain = dto.Domain,
					OperatingSystem = dto.OperatingSystem,
					ClientVersion = dto.ClientVersion,
					FirstSeen = dto.LastSeen,
					LastSeen = dto.LastSeen,
					IsOnline = true
				};

				_context.SystemInfos.Add(systemInfo);
				_logger.LogInformation($"Added new system info for {systemInfo.ClientId}");
			}

			await _context.SaveChangesAsync();
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, $"Error saving system info for {dto.ComputerName}_{dto.UserName}");
			throw;
		}
	}

	public async Task SaveScreenshotAsync(ScreenshotDto dto)
	{
		try
		{
			var screenshot = new Screenshot
			{
				ComputerName = dto.ComputerName,
				UserName = dto.UserName,
				ImageData = dto.ImageData,
				Timestamp = dto.Timestamp,
				Width = dto.Width,
				Height = dto.Height,
				ActiveApplicationName = dto.ActiveApplicationName ?? "Unknown",
				ActiveWindowTitle = dto.ActiveWindowTitle ?? "",
				ProcessName = dto.ProcessName ?? "unknown",
				IsFlagged = false
			};

			_context.Screenshots.Add(screenshot);
			_logger.LogDebug($"Added screenshot for {screenshot.ClientId}, app: {screenshot.ActiveApplicationName}");

			await _context.SaveChangesAsync();

			// Clean up old screenshots (older than 7 days) - run cleanup periodically
			if (DateTime.Now.Minute == 0) // Only run at the top of each hour
			{
				await CleanupOldScreenshotsAsync();
			}
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, $"Error saving screenshot for {dto.ComputerName}_{dto.UserName}");
			throw;
		}
	}

	public async Task SaveActivitiesAsync(List<ActivityDto> activities)
	{
		try
		{
			var activityEntities = activities.Select(dto => new Activity
			{
				ComputerName = dto.ComputerName,
				UserName = dto.UserName,
				Timestamp = dto.Timestamp,
				ActivityType = dto.ActivityType,
				WindowTitle = dto.WindowTitle ?? "",
				ProcessName = dto.ProcessName ?? "unknown",
				ApplicationName = dto.ApplicationName ?? dto.ProcessName ?? "unknown",
				ProcessId = dto.ProcessId,
				MemoryUsage = dto.MemoryUsage,
				CpuUsage = dto.CpuUsage,
				AdditionalData = dto.AdditionalData ?? ""
			}).ToList();

			_context.Activities.AddRange(activityEntities);
			_logger.LogDebug($"Added {activityEntities.Count} activities");

			await _context.SaveChangesAsync();

			// Clean up old activities (older than 30 days) - run cleanup periodically
			if (DateTime.Now.Minute == 0 && DateTime.Now.Hour % 6 == 0) // Every 6 hours
			{
				await CleanupOldActivitiesAsync();
			}
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, "Error saving activities");
			throw;
		}
	}

	public async Task UpdateHeartbeatAsync(object dto)
	{
		try
		{
			// Используем динамическое приведение типов для поддержки разных форматов
			string clientId;
			DateTime timestamp;
			bool isOffline = false;

			// Пытаемся получить свойства из объекта
			var dtoType = dto.GetType();
			var clientIdProp = dtoType.GetProperty("ClientId");
			var timestampProp = dtoType.GetProperty("Timestamp");
			var statusProp = dtoType.GetProperty("Status");
			var isOfflineProp = dtoType.GetProperty("IsOffline");

			if (clientIdProp != null && timestampProp != null)
			{
				clientId = clientIdProp.GetValue(dto)?.ToString() ?? "";
				timestamp = (DateTime)( timestampProp.GetValue(dto) ?? DateTime.Now );

				// Проверяем статус
				if (statusProp != null)
				{
					var status = statusProp.GetValue(dto)?.ToString();
					isOffline = status == "offline";
				}
				else if (isOfflineProp != null)
				{
					isOffline = (bool)( isOfflineProp.GetValue(dto) ?? false );
				}
			}
			else
			{
				_logger.LogError("Invalid heartbeat DTO format");
				return;
			}

			var parts = clientId.Split('_');
			if (parts.Length == 2)
			{
				var existing = await _context.SystemInfos
					.FirstOrDefaultAsync(s => s.ComputerName == parts[0] && s.UserName == parts[1]);

				if (existing != null)
				{
					existing.LastSeen = timestamp;
					existing.IsOnline = !isOffline; // Если explicitly offline, то ставим false
					await _context.SaveChangesAsync();

					if (isOffline)
					{
						_logger.LogInformation($"Client {clientId} explicitly set to offline status");
					}
					else
					{
						_logger.LogDebug($"Updated heartbeat for {clientId}");
					}
				}
				else
				{
					_logger.LogWarning($"Received heartbeat for unknown client: {clientId}");
				}
			}
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, "Error updating heartbeat");
			throw;
		}
	}

	// Оставляем старый метод для совместимости
	public async Task UpdateHeartbeatAsync(HeartbeatDto dto)
	{
		await UpdateHeartbeatAsync((object)dto);
	}

	public async Task<List<SystemInfo>> GetAllClientsAsync()
	{
		try
		{
			// Mark clients as offline if no heartbeat for more than 2 minutes
			var offlineThreshold = DateTime.Now.AddMinutes(-2);
			var offlineClients = await _context.SystemInfos
				.Where(s => s.LastSeen < offlineThreshold && s.IsOnline)
				.ToListAsync();

			foreach (var client in offlineClients)
			{
				client.IsOnline = false;
				_logger.LogDebug($"Marked client {client.ClientId} as offline");
			}

			if (offlineClients.Any())
			{
				await _context.SaveChangesAsync();
			}

			return await _context.SystemInfos
				.OrderByDescending(s => s.IsOnline)
				.ThenByDescending(s => s.LastSeen)
				.ToListAsync();
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, "Error getting all clients");
			throw;
		}
	}

	public async Task<List<Screenshot>> GetScreenshotsAsync(string clientId, int page, int size)
	{
		try
		{
			var parts = clientId.Split('_');
			if (parts.Length != 2) return new List<Screenshot>();

			return await _context.Screenshots
				.Where(s => s.ComputerName == parts[0] && s.UserName == parts[1])
				.OrderByDescending(s => s.Timestamp)
				.Skip(page * size)
				.Take(size)
				.ToListAsync();
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, $"Error getting screenshots for {clientId}");
			throw;
		}
	}

	public async Task<List<Activity>> GetActivitiesAsync(string clientId, DateTime from, DateTime to)
	{
		try
		{
			var parts = clientId.Split('_');
			if (parts.Length != 2) return new List<Activity>();

			var query = _context.Activities
				.Where(a => a.ComputerName == parts[0] && a.UserName == parts[1]
						   && a.Timestamp >= from && a.Timestamp <= to);

			return await query
				.OrderByDescending(a => a.Timestamp)
				.Take(1000) // Limit to prevent memory issues
				.ToListAsync();
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, $"Error getting activities for {clientId}");
			throw;
		}
	}

	public async Task<List<SystemInfo>> SearchClientsAsync(string? computerName, string? userName)
	{
		try
		{
			var query = _context.SystemInfos.AsQueryable();

			if (!string.IsNullOrEmpty(computerName))
			{
				query = query.Where(s => s.ComputerName.Contains(computerName));
			}

			if (!string.IsNullOrEmpty(userName))
			{
				query = query.Where(s => s.UserName.Contains(userName));
			}

			return await query
				.OrderByDescending(s => s.IsOnline)
				.ThenByDescending(s => s.LastSeen)
				.ToListAsync();
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, "Error searching clients");
			throw;
		}
	}

	public async Task<List<Screenshot>> GetScreenshotsByApplicationAsync(string application, int page, int size)
	{
		try
		{
			return await _context.Screenshots
				.Where(s => s.ActiveApplicationName.Contains(application) || s.ProcessName.Contains(application))
				.OrderByDescending(s => s.Timestamp)
				.Skip(page * size)
				.Take(size)
				.ToListAsync();
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, $"Error getting screenshots by application: {application}");
			throw;
		}
	}

	public async Task<List<object>> GetApplicationUsageStatsAsync()
	{
		try
		{
			var stats = await _context.Screenshots
				.Where(s => !string.IsNullOrEmpty(s.ActiveApplicationName))
				.GroupBy(s => s.ActiveApplicationName)
				.Select(g => new
				{
					Name = g.Key,
					Count = g.Count(),
					LastUsed = g.Max(s => s.Timestamp),
					UniqueUsers = g.Select(s => new { s.ComputerName, s.UserName }).Distinct().Count()
				})
				.OrderByDescending(a => a.Count)
				.Take(50)
				.ToListAsync();

			return stats.Cast<object>().ToList();
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, "Error getting application usage stats");
			throw;
		}
	}

	private async Task CleanupOldScreenshotsAsync()
	{
		try
		{
			var cutoffDate = DateTime.Now.AddDays(-7);
			var oldScreenshots = await _context.Screenshots
				.Where(s => s.Timestamp < cutoffDate)
				.Take(100) // Batch delete to avoid memory issues
				.ToListAsync();

			if (oldScreenshots.Any())
			{
				_context.Screenshots.RemoveRange(oldScreenshots);
				await _context.SaveChangesAsync();

				_logger.LogInformation($"Cleaned up {oldScreenshots.Count} old screenshots");
			}
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, "Error cleaning up old screenshots");
		}
	}

	private async Task CleanupOldActivitiesAsync()
	{
		try
		{
			var cutoffDate = DateTime.Now.AddDays(-30);
			var oldActivities = await _context.Activities
				.Where(a => a.Timestamp < cutoffDate)
				.Take(1000) // Batch delete to avoid memory issues
				.ToListAsync();

			if (oldActivities.Any())
			{
				_context.Activities.RemoveRange(oldActivities);
				await _context.SaveChangesAsync();

				_logger.LogInformation($"Cleaned up {oldActivities.Count} old activities");
			}
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, "Error cleaning up old activities");
		}
	}
}