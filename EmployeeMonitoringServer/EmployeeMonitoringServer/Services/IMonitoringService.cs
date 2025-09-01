using EmployeeMonitoringServer.Models;

public interface IMonitoringService
{
	Task SaveSystemInfoAsync(SystemInfoDto dto);
	Task SaveScreenshotAsync(ScreenshotDto dto);
	Task SaveActivitiesAsync(List<ActivityDto> activities);
	Task UpdateHeartbeatAsync(HeartbeatDto dto);
	Task UpdateHeartbeatAsync(object dto); // Добавляем перегрузку для объектов
	Task<List<SystemInfo>> GetAllClientsAsync();
	Task<List<Screenshot>> GetScreenshotsAsync(string clientId, int page, int size);
	Task<List<Activity>> GetActivitiesAsync(string clientId, DateTime from, DateTime to);
	Task<List<SystemInfo>> SearchClientsAsync(string? computerName, string? userName);
	Task<List<Screenshot>> GetScreenshotsByApplicationAsync(string application, int page, int size);
	Task<List<object>> GetApplicationUsageStatsAsync();
}