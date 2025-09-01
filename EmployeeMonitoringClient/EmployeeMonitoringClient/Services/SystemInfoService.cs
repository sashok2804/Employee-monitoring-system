using EmployeeMonitoringClient.Models;
using Microsoft.Extensions.Logging;
using System.Management;
using System.Runtime.InteropServices;

namespace EmployeeMonitoringClient.Services;

public class SystemInfoService : ISystemInfoService
{
	private readonly ILogger<SystemInfoService> _logger;

	public SystemInfoService(ILogger<SystemInfoService> logger)
	{
		_logger = logger;
	}

	public SystemInfo GetSystemInfo()
	{
		try
		{
			var systemInfo = new SystemInfo
			{
				ComputerName = Environment.MachineName,
				UserName = Environment.UserName,
				Domain = Environment.UserDomainName,
				OperatingSystem = GetOperatingSystemInfo(),
				ClientVersion = "1.0.0",
				LastSeen = DateTime.Now
			};

			_logger.LogInformation($"System info collected: {systemInfo.ComputerName}\\{systemInfo.UserName}");
			return systemInfo;
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, "Error getting system info");
			throw;
		}
	}

	public string GetUniqueClientId()
	{
		return $"{Environment.MachineName}_{Environment.UserName}";
	}

	private string GetOperatingSystemInfo()
	{
		try
		{
			using var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_OperatingSystem");
			using var collection = searcher.Get();
			var os = collection.Cast<ManagementObject>().FirstOrDefault();
			var osName = os?["Caption"]?.ToString() ?? RuntimeInformation.OSDescription;

			_logger.LogDebug($"OS Info: {osName}");
			return osName;
		}
		catch (Exception ex)
		{
			_logger.LogWarning(ex, "Failed to get detailed OS info, using runtime description");
			return RuntimeInformation.OSDescription;
		}
	}
}