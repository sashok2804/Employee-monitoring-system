namespace EmployeeMonitoringServer.Services;

public interface IReportService
{
	Task<object> GetDashboardStatsAsync();
	Task<object> GetActivityReportAsync(string clientId, DateTime from, DateTime to);
	Task<object> GetUsageStatsAsync(string clientId, DateTime from, DateTime to);
	Task<object> GetSystemOverviewAsync();
	Task<object> GetHourlyActivityAsync(string? clientId, DateTime date);
	Task<object> GetProcessUsageAsync(string? clientId, DateTime from, DateTime to);
}