using System.Text;
using System.Text.Json;
using EmployeeMonitoringClient.Configuration;
using EmployeeMonitoringClient.Models;
using Microsoft.Extensions.Logging;

namespace EmployeeMonitoringClient.Services;

public class ServerCommunicationService : IServerCommunicationService
{
	private readonly HttpClient _httpClient;
	private readonly AppSettings _settings;
	private readonly ILogger<ServerCommunicationService> _logger;

	public ServerCommunicationService(HttpClient httpClient, AppSettings settings, ILogger<ServerCommunicationService> logger)
	{
		_httpClient = httpClient;
		_settings = settings;
		_logger = logger;

		// Устанавливаем таймауты
		_httpClient.Timeout = TimeSpan.FromSeconds(30);
	}

	public async Task<bool> SendSystemInfoAsync(SystemInfo systemInfo)
	{
		return await SendDataAsync("api/systeminfo", systemInfo);
	}

	public async Task<bool> SendScreenshotAsync(ScreenshotData screenshot)
	{
		// Для скриншотов увеличиваем таймаут, так как данные могут быть большими
		return await SendDataAsync("api/screenshots", screenshot, timeoutSeconds: 60);
	}

	public async Task<bool> SendActivityDataAsync(List<ActivityData> activities)
	{
		return await SendDataAsync("api/activities", activities);
	}

	public async Task<ClientConfiguration?> GetConfigurationAsync(string clientId)
	{
		try
		{
			_logger.LogDebug($"Requesting configuration for client: {clientId}");

			var response = await _httpClient.GetAsync($"{_settings.ServerUrl}/api/configuration/{clientId}");
			if (response.IsSuccessStatusCode)
			{
				var json = await response.Content.ReadAsStringAsync();
				var config = JsonSerializer.Deserialize<ClientConfiguration>(json, new JsonSerializerOptions
				{
					PropertyNameCaseInsensitive = true
				});

				if (config != null)
				{
					_logger.LogDebug($"Configuration received for {clientId}: Screenshot={config.ScreenshotInterval}s, Activity={config.ActivityLogInterval}s");
				}

				return config;
			}
			else
			{
				_logger.LogWarning($"Failed to get configuration: HTTP {response.StatusCode} - {response.ReasonPhrase}");
			}
		}
		catch (HttpRequestException httpEx)
		{
			_logger.LogWarning(httpEx, $"Network error getting configuration for {clientId}");
		}
		catch (TaskCanceledException tcEx)
		{
			_logger.LogWarning(tcEx, $"Timeout getting configuration for {clientId}");
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, $"Error getting configuration for {clientId}");
		}

		return null;
	}

	public async Task<bool> SendHeartbeatAsync(string clientId)
	{
		var heartbeat = new { ClientId = clientId, Timestamp = DateTime.Now };
		return await SendDataAsync("api/heartbeat", heartbeat);
	}

	public async Task<bool> CheckForShutdownCommand(string clientId)
	{
		try
		{
			_logger.LogDebug($"Checking for commands for client: {clientId}");

			var response = await _httpClient.GetAsync($"{_settings.ServerUrl}/api/client/{clientId}/commands");
			if (response.IsSuccessStatusCode)
			{
				var json = await response.Content.ReadAsStringAsync();
				var commands = JsonSerializer.Deserialize<ClientCommands>(json, new JsonSerializerOptions
				{
					PropertyNameCaseInsensitive = true
				});

				if (commands != null)
				{
					_logger.LogDebug($"Commands received for {clientId}: Shutdown={commands.Shutdown}, Restart={commands.RestartMonitoring}, UpdateConfig={commands.UpdateConfiguration}");

					if (commands.Shutdown)
					{
						_logger.LogWarning($"SHUTDOWN COMMAND received for client {clientId}");

						// Подтверждаем получение команды
						await ConfirmCommandReceived(clientId, "shutdown");
						return true;
					}

					if (commands.RestartMonitoring)
					{
						_logger.LogInformation($"Restart monitoring command received for client {clientId}");
						await ConfirmCommandReceived(clientId, "restart");
						// Здесь можно добавить логику перезапуска мониторинга
					}

					if (commands.UpdateConfiguration)
					{
						_logger.LogInformation($"Update configuration command received for client {clientId}");
						await ConfirmCommandReceived(clientId, "update_config");
						// Здесь можно добавить логику обновления конфигурации
					}
				}
			}
			else if (response.StatusCode != System.Net.HttpStatusCode.NotFound)
			{
				_logger.LogWarning($"Failed to check commands: HTTP {response.StatusCode} - {response.ReasonPhrase}");
			}
		}
		catch (HttpRequestException httpEx)
		{
			_logger.LogDebug(httpEx, $"Network error checking for shutdown command for {clientId}");
		}
		catch (TaskCanceledException tcEx)
		{
			_logger.LogDebug(tcEx, $"Timeout checking for shutdown command for {clientId}");
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, $"Error checking for shutdown command for {clientId}");
		}

		return false;
	}

	private async Task ConfirmCommandReceived(string clientId, string command)
	{
		try
		{
			_logger.LogInformation($"Confirming command receipt: {command} for client {clientId}");

			var confirmation = new { ClientId = clientId, Command = command, Timestamp = DateTime.Now };
			bool confirmed = await SendDataAsync("api/client/command-received", confirmation);

			if (confirmed)
			{
				_logger.LogInformation($"Command confirmation sent successfully: {command}");
			}
			else
			{
				_logger.LogWarning($"Failed to confirm command receipt: {command}");
			}
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, $"Failed to confirm command receipt: {command} for client {clientId}");
		}
	}

	private async Task<bool> SendDataAsync<T>(string endpoint, T data, int timeoutSeconds = 30)
	{
		try
		{
			var json = JsonSerializer.Serialize(data, new JsonSerializerOptions
			{
				PropertyNamingPolicy = JsonNamingPolicy.CamelCase
			});

			var content = new StringContent(json, Encoding.UTF8, "application/json");

			// Создаем отдельный HttpClient с нужным таймаутом, если требуется
			HttpClient clientToUse = _httpClient;
			if (timeoutSeconds != 30)
			{
				var tempClient = new HttpClient { Timeout = TimeSpan.FromSeconds(timeoutSeconds) };
				clientToUse = tempClient;
			}

			try
			{
				var response = await clientToUse.PostAsync($"{_settings.ServerUrl}/{endpoint}", content);

				if (response.IsSuccessStatusCode)
				{
					_logger.LogDebug($"Successfully sent data to {endpoint}");
					return true;
				}
				else
				{
					_logger.LogWarning($"Failed to send data to {endpoint}: HTTP {response.StatusCode} - {response.ReasonPhrase}");
					return false;
				}
			}
			finally
			{
				if (clientToUse != _httpClient)
				{
					clientToUse.Dispose();
				}
			}
		}
		catch (HttpRequestException httpEx)
		{
			_logger.LogWarning(httpEx, $"Network error sending data to {endpoint}");
			return false;
		}
		catch (TaskCanceledException tcEx)
		{
			_logger.LogWarning(tcEx, $"Timeout sending data to {endpoint}");
			return false;
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, $"Error sending data to {endpoint}");
			return false;
		}
	}

	public class ClientCommands
	{
		public bool Shutdown { get; set; }
		public bool RestartMonitoring { get; set; }
		public bool UpdateConfiguration { get; set; }
	}
}