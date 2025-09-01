using EmployeeMonitoringClient.Models;

namespace EmployeeMonitoringClient.Services;

public interface IServerCommunicationService
{
	Task<bool> SendSystemInfoAsync(SystemInfo systemInfo);
	Task<bool> SendScreenshotAsync(ScreenshotData screenshot);
	Task<bool> SendActivityDataAsync(List<ActivityData> activities);
	Task<ClientConfiguration?> GetConfigurationAsync(string clientId);
	Task<bool> SendHeartbeatAsync(string clientId);
	Task<bool> CheckForShutdownCommand(string clientId);
}