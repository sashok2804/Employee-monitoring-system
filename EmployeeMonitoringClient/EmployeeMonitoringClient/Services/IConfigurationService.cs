using EmployeeMonitoringClient.Models;

namespace EmployeeMonitoringClient.Services;

public interface IConfigurationService
{
	Task RefreshConfigurationAsync(string clientId);
	ClientConfiguration GetCurrentConfiguration();
}