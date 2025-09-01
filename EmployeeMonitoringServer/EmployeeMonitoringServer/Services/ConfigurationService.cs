using Microsoft.EntityFrameworkCore;
using EmployeeMonitoringServer.Data;
using EmployeeMonitoringServer.Models;

namespace EmployeeMonitoringServer.Services;

public class ConfigurationService : IConfigurationService
{
	private readonly MonitoringDbContext _context;
	private readonly ILogger<ConfigurationService> _logger;

	public ConfigurationService(MonitoringDbContext context, ILogger<ConfigurationService> logger)
	{
		_context = context;
		_logger = logger;
	}

	public async Task<ClientConfiguration> GetClientConfigurationAsync(string clientId)
	{
		try
		{
			_logger.LogDebug($"Getting configuration for client: {clientId}");

			var parts = clientId.Split('_');
			if (parts.Length != 2)
			{
				_logger.LogWarning($"Invalid client ID format: {clientId}");
				return await GetDefaultConfigurationAsync();
			}

			var computerName = parts[0];
			var userName = parts[1];

			_logger.LogDebug($"Looking for configuration: Computer={computerName}, User={userName}");

			// Ищем конфигурации в порядке приоритета
			var configs = await _context.ClientConfigurations
				.Where(c =>
					( c.ComputerName == computerName && c.UserName == userName ) || // Exact match
					( c.ComputerName == computerName && c.UserName == null ) ||     // Computer only
					( c.ComputerName == null && c.UserName == userName ) ||         // User only
					( c.ComputerName == null && c.UserName == null ))               // Default
				.OrderByDescending(c => c.Priority)
				.ToListAsync();

			_logger.LogDebug($"Found {configs.Count} configurations for client {clientId}");

			// Проверяем конфликты
			var specificConfig = configs.FirstOrDefault(c => c.ComputerName == computerName && c.UserName == userName);
			var computerConfig = configs.FirstOrDefault(c => c.ComputerName == computerName && c.UserName == null);
			var userConfig = configs.FirstOrDefault(c => c.ComputerName == null && c.UserName == userName);
			var defaultConfig = configs.FirstOrDefault(c => c.ComputerName == null && c.UserName == null);

			ClientConfiguration selectedConfig;

			if (specificConfig != null)
			{
				selectedConfig = specificConfig;
				_logger.LogInformation($"Using specific configuration for {clientId} (Priority {specificConfig.Priority}): Screenshot={specificConfig.ScreenshotInterval}s, Activity={specificConfig.ActivityLogInterval}s");
			}
			else if (computerConfig != null && userConfig != null && computerConfig.Priority == userConfig.Priority)
			{
				// Конфликт приоритетов - используем компьютерную конфигурацию
				selectedConfig = computerConfig;
				_logger.LogWarning($"Priority conflict for {clientId}, using computer configuration (Priority {computerConfig.Priority})");
			}
			else if (computerConfig != null && ( userConfig == null || computerConfig.Priority > userConfig.Priority ))
			{
				selectedConfig = computerConfig;
				_logger.LogInformation($"Using computer configuration for {clientId} (Priority {computerConfig.Priority}): Screenshot={computerConfig.ScreenshotInterval}s, Activity={computerConfig.ActivityLogInterval}s");
			}
			else if (userConfig != null)
			{
				selectedConfig = userConfig;
				_logger.LogInformation($"Using user configuration for {clientId} (Priority {userConfig.Priority}): Screenshot={userConfig.ScreenshotInterval}s, Activity={userConfig.ActivityLogInterval}s");
			}
			else
			{
				selectedConfig = defaultConfig ?? await GetDefaultConfigurationAsync();
				_logger.LogInformation($"Using default configuration for {clientId}: Screenshot={selectedConfig.ScreenshotInterval}s, Activity={selectedConfig.ActivityLogInterval}s");
			}

			return selectedConfig;
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, $"Error getting configuration for client {clientId}");
			return await GetDefaultConfigurationAsync();
		}
	}

	private async Task<ClientConfiguration> GetDefaultConfigurationAsync()
	{
		try
		{
			var defaultConfig = await _context.ClientConfigurations
				.FirstOrDefaultAsync(c => c.ComputerName == null && c.UserName == null);

			if (defaultConfig != null)
			{
				_logger.LogDebug("Using existing default configuration from database");
				return defaultConfig;
			}

			// Создаем дефолтную конфигурацию, если её нет
			var newDefaultConfig = new ClientConfiguration
			{
				ComputerName = null,
				UserName = null,
				ScreenshotInterval = 30,
				ActivityLogInterval = 5,
				EnableProcessMonitoring = true,
				EnableWebsiteTracking = true,
				BlockedProcesses = "",
				MonitoredProcesses = "",
				Priority = 0,
				CreatedAt = DateTime.Now,
				UpdatedAt = DateTime.Now
			};

			_context.ClientConfigurations.Add(newDefaultConfig);
			await _context.SaveChangesAsync();

			_logger.LogInformation("Created new default configuration");
			return newDefaultConfig;
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, "Error getting default configuration");

			// Возвращаем хардкодированную конфигурацию в случае ошибки
			return new ClientConfiguration
			{
				ScreenshotInterval = 30,
				ActivityLogInterval = 5,
				EnableProcessMonitoring = true,
				EnableWebsiteTracking = true,
				BlockedProcesses = "",
				MonitoredProcesses = "",
				Priority = 0
			};
		}
	}

	public async Task<List<ClientConfiguration>> GetAllConfigurationsAsync()
	{
		try
		{
			var configs = await _context.ClientConfigurations
				.OrderByDescending(c => c.Priority)
				.ThenBy(c => c.ComputerName)
				.ThenBy(c => c.UserName)
				.ToListAsync();

			_logger.LogDebug($"Retrieved {configs.Count} configurations");
			return configs;
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, "Error getting all configurations");
			return new List<ClientConfiguration>();
		}
	}

	public async Task SaveConfigurationAsync(ClientConfiguration configuration)
	{
		try
		{
			configuration.UpdatedAt = DateTime.Now;

			if (configuration.Id == 0)
			{
				configuration.CreatedAt = DateTime.Now;
				_context.ClientConfigurations.Add(configuration);
				_logger.LogInformation($"Creating new configuration: {GetConfigDescription(configuration)}");
			}
			else
			{
				_context.ClientConfigurations.Update(configuration);
				_logger.LogInformation($"Updating configuration ID {configuration.Id}: {GetConfigDescription(configuration)}");
			}

			await _context.SaveChangesAsync();
			_logger.LogInformation($"Configuration saved successfully: ID {configuration.Id}");
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, $"Error saving configuration: {GetConfigDescription(configuration)}");
			throw;
		}
	}

	public async Task DeleteConfigurationAsync(int id)
	{
		try
		{
			var config = await _context.ClientConfigurations.FindAsync(id);
			if (config != null)
			{
				_context.ClientConfigurations.Remove(config);
				await _context.SaveChangesAsync();

				_logger.LogInformation($"Deleted configuration ID {id}: {GetConfigDescription(config)}");
			}
			else
			{
				_logger.LogWarning($"Configuration with ID {id} not found for deletion");
			}
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, $"Error deleting configuration ID {id}");
			throw;
		}
	}

	public async Task<List<string>> GetConfigurationConflictsAsync()
	{
		try
		{
			var conflicts = new List<string>();

			// Ищем конфликты между настройками компьютера и пользователя с одинаковым приоритетом
			var computerConfigs = await _context.ClientConfigurations
				.Where(c => c.ComputerName != null && c.UserName == null)
				.ToListAsync();

			var userConfigs = await _context.ClientConfigurations
				.Where(c => c.ComputerName == null && c.UserName != null)
				.ToListAsync();

			var clients = await _context.SystemInfos.ToListAsync();

			foreach (var client in clients)
			{
				var computerConfig = computerConfigs.FirstOrDefault(c => c.ComputerName == client.ComputerName);
				var userConfig = userConfigs.FirstOrDefault(c => c.UserName == client.UserName);

				if (computerConfig != null && userConfig != null && computerConfig.Priority == userConfig.Priority)
				{
					conflicts.Add($"Priority conflict for {client.ClientId}: Computer config (Priority {computerConfig.Priority}) vs User config (Priority {userConfig.Priority})");
				}
			}

			_logger.LogDebug($"Found {conflicts.Count} configuration conflicts");
			return conflicts;
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, "Error checking configuration conflicts");
			return new List<string>();
		}
	}

	private string GetConfigDescription(ClientConfiguration config)
	{
		var target = "Default";
		if (!string.IsNullOrEmpty(config.ComputerName) && !string.IsNullOrEmpty(config.UserName))
		{
			target = $"{config.ComputerName}_{config.UserName}";
		}
		else if (!string.IsNullOrEmpty(config.ComputerName))
		{
			target = $"Computer: {config.ComputerName}";
		}
		else if (!string.IsNullOrEmpty(config.UserName))
		{
			target = $"User: {config.UserName}";
		}

		return $"{target}, Priority={config.Priority}, Screenshot={config.ScreenshotInterval}s, Activity={config.ActivityLogInterval}s";
	}
}