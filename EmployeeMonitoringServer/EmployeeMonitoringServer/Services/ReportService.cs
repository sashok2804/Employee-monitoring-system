using Microsoft.EntityFrameworkCore;
using EmployeeMonitoringServer.Data;
using EmployeeMonitoringServer.Models;

namespace EmployeeMonitoringServer.Services;

public class ReportService : IReportService
{
	private readonly MonitoringDbContext _context;
	private readonly ILogger<ReportService> _logger;

	public ReportService(MonitoringDbContext context, ILogger<ReportService> logger)
	{
		_context = context;
		_logger = logger;
	}

	public async Task<object> GetDashboardStatsAsync()
	{
		try
		{
			var totalClients = await _context.SystemInfos.CountAsync();
			var onlineClients = await _context.SystemInfos.CountAsync(s => s.IsOnline);

			var today = DateTime.Now.Date;
			var totalScreenshots = await _context.Screenshots.CountAsync(s => s.Timestamp >= today);
			var totalActivities = await _context.Activities.CountAsync(a => a.Timestamp >= today);

			// Get recent activity by client (last 24 hours)
			var yesterday = DateTime.Now.AddHours(-24);
			var recentActivity = await _context.Activities
				.Where(a => a.Timestamp >= yesterday)
				.GroupBy(a => new { a.ComputerName, a.UserName })
				.Select(g => new {
					ClientId = $"{g.Key.ComputerName}_{g.Key.UserName}",
					Count = g.Count(),
					LastActivity = g.Max(x => x.Timestamp)
				})
				.OrderByDescending(x => x.Count)
				.Take(10)
				.ToListAsync();

			var result = new
			{
				TotalClients = totalClients,
				OnlineClients = onlineClients,
				OfflineClients = totalClients - onlineClients,
				TotalScreenshots = totalScreenshots,
				TotalActivities = totalActivities,
				RecentActivity = recentActivity
			};

			_logger.LogDebug($"Dashboard stats: {totalClients} clients, {onlineClients} online, {totalScreenshots} screenshots, {totalActivities} activities");

			return result;
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, "Error getting dashboard stats");

			// Return default stats on error
			return new
			{
				TotalClients = 0,
				OnlineClients = 0,
				OfflineClients = 0,
				TotalScreenshots = 0,
				TotalActivities = 0,
				RecentActivity = new List<object>()
			};
		}
	}

	public async Task<object> GetActivityReportAsync(string clientId, DateTime from, DateTime to)
	{
		try
		{
			var parts = clientId.Split('_');
			if (parts.Length != 2)
			{
				return new { Error = "Invalid client ID format" };
			}

			var activities = await _context.Activities
				.Where(a => a.ComputerName == parts[0] && a.UserName == parts[1]
						   && a.Timestamp >= from && a.Timestamp <= to)
				.ToListAsync();

			var processUsage = activities
				.Where(a => !string.IsNullOrEmpty(a.ProcessName))
				.GroupBy(a => a.ProcessName)
				.Select(g => new {
					Process = g.Key,
					Count = g.Count(),
					TotalMemory = g.Sum(x => x.MemoryUsage),
					AvgMemory = g.Average(x => x.MemoryUsage),
					AvgCpu = g.Average(x => x.CpuUsage),
					MaxMemory = g.Max(x => x.MemoryUsage)
				})
				.OrderByDescending(x => x.Count)
				.Take(10)
				.ToList();

			var hourlyActivity = activities
				.GroupBy(a => a.Timestamp.Hour)
				.Select(g => new { Hour = g.Key, Count = g.Count() })
				.OrderBy(x => x.Hour)
				.ToList();

			// Fill missing hours with 0
			var hourlyData = Enumerable.Range(0, 24)
				.Select(hour => new {
					Hour = hour,
					Count = hourlyActivity.FirstOrDefault(h => h.Hour == hour)?.Count ?? 0
				})
				.ToList();

			var dailyActivity = activities
				.GroupBy(a => a.Timestamp.Date)
				.Select(g => new { Date = g.Key, Count = g.Count() })
				.OrderBy(x => x.Date)
				.ToList();

			var result = new
			{
				ClientId = clientId,
				Period = new { From = from, To = to },
				TotalActivities = activities.Count,
				ProcessUsage = processUsage,
				HourlyActivity = hourlyData,
				DailyActivity = dailyActivity,
				ActiveWindows = activities.Count(a => a.ActivityType == "ActiveWindow"),
				ProcessActivities = activities.Count(a => a.ActivityType == "Process"),
				UniqueProcesses = activities.Select(a => a.ProcessName).Distinct().Count(),
				AverageMemoryUsage = activities.Where(a => a.MemoryUsage > 0).Any()
					? activities.Where(a => a.MemoryUsage > 0).Average(a => a.MemoryUsage)
					: 0,
				AverageCpuUsage = activities.Where(a => a.CpuUsage > 0).Any()
					? activities.Where(a => a.CpuUsage > 0).Average(a => a.CpuUsage)
					: 0
			};

			_logger.LogDebug($"Activity report for {clientId}: {activities.Count} activities from {from} to {to}");

			return result;
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, $"Error getting activity report for {clientId}");
			return new { Error = ex.Message };
		}
	}

	public async Task<object> GetUsageStatsAsync(string clientId, DateTime from, DateTime to)
	{
		try
		{
			var parts = clientId.Split('_');
			if (parts.Length != 2)
			{
				return new { Error = "Invalid client ID format" };
			}

			var screenshots = await _context.Screenshots
				.Where(s => s.ComputerName == parts[0] && s.UserName == parts[1]
						   && s.Timestamp >= from && s.Timestamp <= to)
				.ToListAsync();

			var activities = await _context.Activities
				.Where(a => a.ComputerName == parts[0] && a.UserName == parts[1]
						   && a.Timestamp >= from && a.Timestamp <= to)
				.ToListAsync();

			var dailyUsage = activities
				.GroupBy(a => a.Timestamp.Date)
				.Select(g => new {
					Date = g.Key,
					ActivityCount = g.Count(),
					ScreenshotCount = screenshots.Count(s => s.Timestamp.Date == g.Key),
					UniqueProcesses = g.Select(x => x.ProcessName).Distinct().Count(),
					TotalMemoryUsage = g.Sum(x => x.MemoryUsage),
					AverageCpuUsage = g.Where(x => x.CpuUsage > 0).Any() ? g.Where(x => x.CpuUsage > 0).Average(x => x.CpuUsage) : 0
				})
				.OrderBy(x => x.Date)
				.ToList();

			var sessionTime = CalculateSessionTime(activities);

			// Top applications from screenshots
			var topApplications = screenshots
				.Where(s => !string.IsNullOrEmpty(s.ActiveApplicationName))
				.GroupBy(s => s.ActiveApplicationName)
				.Select(g => new {
					Application = g.Key,
					Count = g.Count(),
					FirstUsed = g.Min(s => s.Timestamp),
					LastUsed = g.Max(s => s.Timestamp)
				})
				.OrderByDescending(x => x.Count)
				.Take(10)
				.ToList();

			var result = new
			{
				ClientId = clientId,
				Period = new { From = from, To = to },
				ScreenshotCount = screenshots.Count,
				ActivityCount = activities.Count,
				DailyUsage = dailyUsage,
				AverageSessionTime = sessionTime,
				TopApplications = topApplications,
				TotalUniqueProcesses = activities.Select(a => a.ProcessName).Distinct().Count(),
				TotalMemoryUsage = activities.Sum(a => a.MemoryUsage),
				AverageMemoryUsage = activities.Where(a => a.MemoryUsage > 0).Any()
					? activities.Where(a => a.MemoryUsage > 0).Average(a => a.MemoryUsage)
					: 0,
				PeakUsageHour = activities.GroupBy(a => a.Timestamp.Hour)
					.OrderByDescending(g => g.Count())
					.FirstOrDefault()?.Key ?? 0
			};

			_logger.LogDebug($"Usage stats for {clientId}: {screenshots.Count} screenshots, {activities.Count} activities");

			return result;
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, $"Error getting usage stats for {clientId}");
			return new { Error = ex.Message };
		}
	}

	public async Task<object> GetSystemOverviewAsync()
	{
		try
		{
			var totalClients = await _context.SystemInfos.CountAsync();
			var onlineClients = await _context.SystemInfos.CountAsync(s => s.IsOnline);

			var last24Hours = DateTime.Now.AddHours(-24);
			var last7Days = DateTime.Now.AddDays(-7);

			var recentScreenshots = await _context.Screenshots.CountAsync(s => s.Timestamp >= last24Hours);
			var recentActivities = await _context.Activities.CountAsync(a => a.Timestamp >= last24Hours);

			var weeklyScreenshots = await _context.Screenshots.CountAsync(s => s.Timestamp >= last7Days);
			var weeklyActivities = await _context.Activities.CountAsync(a => a.Timestamp >= last7Days);

			// Get OS distribution
			var osDistribution = await _context.SystemInfos
				.GroupBy(s => s.OperatingSystem)
				.Select(g => new { OS = g.Key, Count = g.Count() })
				.OrderByDescending(x => x.Count)
				.ToListAsync();

			// Get most active clients
			var mostActiveClients = await _context.Activities
				.Where(a => a.Timestamp >= last7Days)
				.GroupBy(a => new { a.ComputerName, a.UserName })
				.Select(g => new {
					ClientId = $"{g.Key.ComputerName}_{g.Key.UserName}",
					ActivityCount = g.Count(),
					LastActivity = g.Max(x => x.Timestamp)
				})
				.OrderByDescending(x => x.ActivityCount)
				.Take(10)
				.ToListAsync();

			return new
			{
				Overview = new
				{
					TotalClients = totalClients,
					OnlineClients = onlineClients,
					OfflineClients = totalClients - onlineClients,
					OnlinePercentage = totalClients > 0 ? Math.Round((double)onlineClients / totalClients * 100, 1) : 0
				},
				Activity = new
				{
					Last24Hours = new
					{
						Screenshots = recentScreenshots,
						Activities = recentActivities
					},
					Last7Days = new
					{
						Screenshots = weeklyScreenshots,
						Activities = weeklyActivities
					}
				},
				Distribution = new
				{
					OperatingSystems = osDistribution
				},
				TopClients = mostActiveClients
			};
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, "Error getting system overview");
			return new { Error = ex.Message };
		}
	}

	private double CalculateSessionTime(List<Activity> activities)
	{
		if (!activities.Any()) return 0;

		try
		{
			var sessions = new List<TimeSpan>();
			var groupedByDate = activities
				.GroupBy(a => a.Timestamp.Date)
				.ToList();

			foreach (var dayGroup in groupedByDate)
			{
				var dayActivities = dayGroup.OrderBy(a => a.Timestamp).ToList();
				if (dayActivities.Count > 1)
				{
					var sessionStart = dayActivities.First().Timestamp;
					var sessionEnd = dayActivities.Last().Timestamp;

					// Only count sessions longer than 5 minutes and shorter than 16 hours
					var sessionDuration = sessionEnd - sessionStart;
					if (sessionDuration.TotalMinutes >= 5 && sessionDuration.TotalHours <= 16)
					{
						sessions.Add(sessionDuration);
					}
				}
			}

			return sessions.Any() ? sessions.Average(s => s.TotalMinutes) : 0;
		}
		catch (Exception ex)
		{
			_logger.LogWarning(ex, "Error calculating session time");
			return 0;
		}
	}

	public async Task<object> GetHourlyActivityAsync(string? clientId, DateTime date)
	{
		try
		{
			var query = _context.Activities.AsQueryable();

			if (!string.IsNullOrEmpty(clientId))
			{
				var parts = clientId.Split('_');
				if (parts.Length == 2)
				{
					query = query.Where(a => a.ComputerName == parts[0] && a.UserName == parts[1]);
				}
			}

			var startDate = date.Date;
			var endDate = startDate.AddDays(1);

			var hourlyData = await query
				.Where(a => a.Timestamp >= startDate && a.Timestamp < endDate)
				.GroupBy(a => a.Timestamp.Hour)
				.Select(g => new { Hour = g.Key, Count = g.Count() })
				.OrderBy(x => x.Hour)
				.ToListAsync();

			// Fill missing hours with 0
			var result = Enumerable.Range(0, 24)
				.Select(hour => new {
					Hour = hour,
					Count = hourlyData.FirstOrDefault(h => h.Hour == hour)?.Count ?? 0
				})
				.ToList();

			return result;
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, $"Error getting hourly activity for {clientId} on {date:yyyy-MM-dd}");
			return Enumerable.Range(0, 24).Select(hour => new { Hour = hour, Count = 0 }).ToList();
		}
	}

	public async Task<object> GetProcessUsageAsync(string? clientId, DateTime from, DateTime to)
	{
		try
		{
			var query = _context.Activities.AsQueryable();

			if (!string.IsNullOrEmpty(clientId))
			{
				var parts = clientId.Split('_');
				if (parts.Length == 2)
				{
					query = query.Where(a => a.ComputerName == parts[0] && a.UserName == parts[1]);
				}
			}

			var processData = await query
				.Where(a => a.Timestamp >= from && a.Timestamp <= to && !string.IsNullOrEmpty(a.ProcessName))
				.GroupBy(a => a.ProcessName)
				.Select(g => new {
					Process = g.Key,
					Count = g.Count(),
					TotalMemory = g.Sum(x => x.MemoryUsage),
					AvgCpuUsage = g.Where(x => x.CpuUsage > 0).Any() ? g.Where(x => x.CpuUsage > 0).Average(x => x.CpuUsage) : 0,
					AvgMemoryMB = g.Where(x => x.MemoryUsage > 0).Any() ? g.Where(x => x.MemoryUsage > 0).Average(x => x.MemoryUsage) / ( 1024.0 * 1024.0 ) : 0,
					MaxMemoryMB = g.Where(x => x.MemoryUsage > 0).Any() ? g.Max(x => x.MemoryUsage) / ( 1024.0 * 1024.0 ) : 0
				})
				.OrderByDescending(x => x.Count)
				.Take(10)
				.ToListAsync();

			return processData;
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, $"Error getting process usage for {clientId}");
			return new List<object>();
		}
	}
}