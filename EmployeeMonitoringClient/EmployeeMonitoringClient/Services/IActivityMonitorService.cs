using EmployeeMonitoringClient.Models;

namespace EmployeeMonitoringClient.Services;

public interface IActivityMonitorService
{
	Task<List<ActivityData>> CollectActivityDataAsync();
	void StartMonitoring();
	void StopMonitoring();
}