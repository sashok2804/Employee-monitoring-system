using EmployeeMonitoringServer.Models;

namespace EmployeeMonitoringServer.Services;

public interface IConfigurationService
{
	Task<ClientConfiguration> GetClientConfigurationAsync(string clientId);
	Task<List<ClientConfiguration>> GetAllConfigurationsAsync();
	Task SaveConfigurationAsync(ClientConfiguration configuration);
	Task DeleteConfigurationAsync(int id);
	Task<List<string>> GetConfigurationConflictsAsync();
}