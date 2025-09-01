using EmployeeMonitoringClient.Models;

namespace EmployeeMonitoringClient.Services;

public interface ISystemInfoService
{
	SystemInfo GetSystemInfo();
	string GetUniqueClientId();
}