using EmployeeMonitoringClient.Models;
using Microsoft.Extensions.Logging;

namespace EmployeeMonitoringClient.Services;

public class ConfigurationService : IConfigurationService
{
	private readonly IServerCommunicationService _serverCommunicationService;
	private readonly ILogger<ConfigurationService> _logger;
	private ClientConfiguration _currentConfiguration = new();

	public ConfigurationService(IServerCommunicationService serverCommunicationService, ILogger<ConfigurationService> logger)
	{
		_serverCommunicationService = serverCommunicationService;
		_logger = logger;
	}

	public async Task RefreshConfigurationAsync(string clientId)
	{
		try
		{
			_logger.LogDebug($"Requesting configuration for client: {clientId}");

			var config = await _serverCommunicationService.GetConfigurationAsync(clientId);
			if (config != null)
			{
				var previousScreenshotInterval = _currentConfiguration.ScreenshotInterval;
				var previousActivityInterval = _currentConfiguration.ActivityLogInterval;

				_currentConfiguration = config;

				_logger.LogInformation($"Configuration updated for {clientId}:");
				_logger.LogInformation($"  Screenshot interval: {previousScreenshotInterval}s -> {config.ScreenshotInterval}s");
				_logger.LogInformation($"  Activity interval: {previousActivityInterval}s -> {config.ActivityLogInterval}s");
				_logger.LogInformation($"  Process monitoring: {config.EnableProcessMonitoring}");
				_logger.LogInformation($"  Website tracking: {config.EnableWebsiteTracking}");

				if (config.BlockedProcesses?.Any() == true)
				{
					_logger.LogInformation($"  Blocked processes: {string.Join(", ", config.BlockedProcesses)}");
				}

				if (config.MonitoredProcesses?.Any() == true)
				{
					_logger.LogInformation($"  Monitored processes: {string.Join(", ", config.MonitoredProcesses)}");
				}
			}
			else
			{
				_logger.LogWarning($"Failed to get configuration for {clientId}, using defaults");
			}
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, $"Error refreshing configuration for {clientId}");
		}
	}

	public ClientConfiguration GetCurrentConfiguration()
	{
		return _currentConfiguration;
	}
}