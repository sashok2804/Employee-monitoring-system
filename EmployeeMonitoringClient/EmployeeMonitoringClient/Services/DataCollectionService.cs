using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;

namespace EmployeeMonitoringClient.Services;

public class DataCollectionService : IDataCollectionService
{
	private readonly ISystemInfoService _systemInfoService;
	private readonly IScreenshotService _screenshotService;
	private readonly IActivityMonitorService _activityMonitorService;
	private readonly IServerCommunicationService _serverCommunicationService;
	private readonly IConfigurationService _configurationService;
	private readonly ILogger<DataCollectionService> _logger;
	private readonly IHostApplicationLifetime _hostLifetime;

	private CancellationTokenSource? _cancellationTokenSource;
	private System.Threading.Timer? _screenshotTimer;
	private System.Threading.Timer? _activityTimer;
	private System.Threading.Timer? _heartbeatTimer;
	private System.Threading.Timer? _configTimer;
	private System.Threading.Timer? _commandCheckTimer;

	// Текущие интервалы для отслеживания изменений
	private int _currentScreenshotInterval = 30;
	private int _currentActivityInterval = 5;
	private volatile bool _shutdownRequested = false;

	public DataCollectionService(
		ISystemInfoService systemInfoService,
		IScreenshotService screenshotService,
		IActivityMonitorService activityMonitorService,
		IServerCommunicationService serverCommunicationService,
		IConfigurationService configurationService,
		ILogger<DataCollectionService> logger,
		IHostApplicationLifetime hostLifetime)
	{
		_systemInfoService = systemInfoService;
		_screenshotService = screenshotService;
		_activityMonitorService = activityMonitorService;
		_serverCommunicationService = serverCommunicationService;
		_configurationService = configurationService;
		_logger = logger;
		_hostLifetime = hostLifetime;
	}

	public async Task StartCollectionAsync(CancellationToken cancellationToken)
	{
		var clientId = _systemInfoService.GetUniqueClientId();
		var systemInfo = _systemInfoService.GetSystemInfo();

		_logger.LogInformation($"Starting data collection for client: {clientId}");

		try
		{
			// Отправляем системную информацию при запуске
			_logger.LogInformation("Sending system info to server...");
			bool systemInfoSent = await _serverCommunicationService.SendSystemInfoAsync(systemInfo);
			_logger.LogInformation($"System info sent: {( systemInfoSent ? "SUCCESS" : "FAILED" )}");

			// ИСПРАВЛЕНИЕ: Сначала загружаем конфигурацию
			_logger.LogInformation("Loading initial configuration...");
			await RefreshConfiguration(clientId);
			var config = _configurationService.GetCurrentConfiguration();

			_currentScreenshotInterval = config.ScreenshotInterval;
			_currentActivityInterval = config.ActivityLogInterval;

			_logger.LogInformation($"Configuration loaded - Screenshot: {_currentScreenshotInterval}s, Activity: {_currentActivityInterval}s");

			_activityMonitorService.StartMonitoring();

			// Создаем таймеры с настройками из конфигурации
			_logger.LogInformation("Setting up timers with configuration...");
			SetupTimers();

			// Таймер для heartbeat и обновления конфигурации
			_heartbeatTimer = new System.Threading.Timer(async _ => await SendHeartbeat(clientId),
				null, TimeSpan.Zero, TimeSpan.FromSeconds(60));

			_configTimer = new System.Threading.Timer(async _ => await RefreshConfigurationAndUpdateTimers(clientId),
				null, TimeSpan.Zero, TimeSpan.FromMinutes(1)); // Проверяем конфигурацию каждую минуту

			// Более частая проверка команд от сервера (каждые 5 секунд)
			_commandCheckTimer = new System.Threading.Timer(async _ => await CheckServerCommands(clientId),
				null, TimeSpan.Zero, TimeSpan.FromSeconds(5));

			_logger.LogInformation("All timers started successfully!");
			_logger.LogInformation("Monitoring is now active. Waiting for cancellation...");

			// Создаем внутренний CancellationTokenSource для возможности принудительной остановки
			_cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

			try
			{
				await Task.Delay(Timeout.Infinite, _cancellationTokenSource.Token);
			}
			catch (OperationCanceledException)
			{
				_logger.LogInformation("Data collection cancellation requested");
			}
		}
		catch (OperationCanceledException)
		{
			_logger.LogInformation("Data collection cancelled");
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, "Error in data collection");
			throw;
		}
		finally
		{
			await PerformGracefulShutdown(clientId);
		}
	}

	private async Task PerformGracefulShutdown(string clientId)
	{
		_logger.LogInformation("=== Starting graceful shutdown ===");

		try
		{
			// Останавливаем все таймеры
			_logger.LogInformation("Stopping all timers...");
			DisposeTimers();

			// Останавливаем мониторинг активности
			_activityMonitorService.StopMonitoring();

			// Отправляем финальный heartbeat с offline статусом
			_logger.LogInformation("Sending final offline status...");
			try
			{
				// Даем время на отправку последних данных
				await Task.Delay(1000);

				// Отправляем специальный heartbeat для offline статуса
				await SendOfflineHeartbeat(clientId);
			}
			catch (Exception ex)
			{
				_logger.LogWarning(ex, "Failed to send final offline status");
			}

			_logger.LogInformation("=== Graceful shutdown completed ===");
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, "Error during graceful shutdown");
		}
	}

	private async Task SendOfflineHeartbeat(string clientId)
	{
		try
		{
			// Отправляем специальный heartbeat для пометки клиента как offline
			var offlineHeartbeat = new
			{
				ClientId = clientId,
				Timestamp = DateTime.Now,
				Status = "offline"
			};

			var json = System.Text.Json.JsonSerializer.Serialize(offlineHeartbeat);
			var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

			var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
			try
			{
				var response = await httpClient.PostAsync("http://46.0.24.207:5000/api/heartbeat", content);
				_logger.LogInformation($"Offline heartbeat sent: {( response.IsSuccessStatusCode ? "SUCCESS" : "FAILED" )}");
			}
			finally
			{
				httpClient.Dispose();
			}
		}
		catch (Exception ex)
		{
			_logger.LogWarning(ex, "Failed to send offline heartbeat");
		}
	}

	private void SetupTimers()
	{
		// Останавливаем существующие таймеры
		_screenshotTimer?.Dispose();
		_activityTimer?.Dispose();

		// Создаем новые таймеры с актуальными интервалами
		_screenshotTimer = new System.Threading.Timer(async _ => await CaptureAndSendScreenshot(),
			null, TimeSpan.Zero, TimeSpan.FromSeconds(_currentScreenshotInterval));

		_activityTimer = new System.Threading.Timer(async _ => await CollectAndSendActivity(),
			null, TimeSpan.Zero, TimeSpan.FromSeconds(_currentActivityInterval));

		_logger.LogInformation($"Timers updated - Screenshot: every {_currentScreenshotInterval}s, Activity: every {_currentActivityInterval}s");
	}

	private async Task RefreshConfigurationAndUpdateTimers(string clientId)
	{
		try
		{
			if (_shutdownRequested) return;

			_logger.LogDebug("Checking for configuration updates...");
			await RefreshConfiguration(clientId);

			var config = _configurationService.GetCurrentConfiguration();

			// Проверяем, изменились ли интервалы
			bool intervalsChanged = false;

			if (config.ScreenshotInterval != _currentScreenshotInterval)
			{
				_logger.LogInformation($"Screenshot interval changed: {_currentScreenshotInterval}s -> {config.ScreenshotInterval}s");
				_currentScreenshotInterval = config.ScreenshotInterval;
				intervalsChanged = true;
			}

			if (config.ActivityLogInterval != _currentActivityInterval)
			{
				_logger.LogInformation($"Activity interval changed: {_currentActivityInterval}s -> {config.ActivityLogInterval}s");
				_currentActivityInterval = config.ActivityLogInterval;
				intervalsChanged = true;
			}

			// Если интервалы изменились, обновляем таймеры
			if (intervalsChanged)
			{
				_logger.LogInformation("Configuration changed, updating timers...");
				SetupTimers();
			}
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, "ERROR refreshing configuration and updating timers");
		}
	}

	private async Task CheckServerCommands(string clientId)
	{
		try
		{
			if (_shutdownRequested) return;

			var shouldShutdown = await _serverCommunicationService.CheckForShutdownCommand(clientId);
			if (shouldShutdown)
			{
				_logger.LogWarning("=== SHUTDOWN COMMAND RECEIVED FROM SERVER ===");
				_shutdownRequested = true;

				// Немедленно инициируем shutdown
				_logger.LogWarning("Initiating immediate application shutdown...");

				// Отменяем все операции
				_cancellationTokenSource?.Cancel();

				// Даем время на graceful shutdown
				await Task.Delay(2000);

				// Принудительно завершаем приложение
				_logger.LogWarning("Forcing application exit...");
				_hostLifetime.StopApplication();

				// Если и это не помогло, принудительно завершаем процесс
				await Task.Delay(5000);
				_logger.LogCritical("Force terminating process...");
				Environment.Exit(0);
			}
		}
		catch (Exception ex)
		{
			_logger.LogDebug(ex, "Error checking server commands");
		}
	}

	private async Task CaptureAndSendScreenshot()
	{
		try
		{
			if (_shutdownRequested) return;

			_logger.LogDebug($"Taking screenshot (interval: {_currentScreenshotInterval}s)...");
			var screenshot = await _screenshotService.CaptureScreenshotAsync();

			if (screenshot.ImageData.Length > 0)
			{
				_logger.LogDebug($"Screenshot captured: {screenshot.Width}x{screenshot.Height}, " +
							   $"{screenshot.ImageData.Length} bytes, App: {screenshot.ActiveApplicationName}");

				bool sent = await _serverCommunicationService.SendScreenshotAsync(screenshot);
				_logger.LogDebug($"Screenshot sent: {( sent ? "SUCCESS" : "FAILED" )}");
			}
			else
			{
				_logger.LogWarning("Screenshot capture failed - empty image data");
			}
		}
		catch (Exception ex)
		{
			if (!_shutdownRequested)
			{
				_logger.LogError(ex, "ERROR capturing screenshot");
			}
		}
	}

	private async Task CollectAndSendActivity()
	{
		try
		{
			if (_shutdownRequested) return;

			var activities = await _activityMonitorService.CollectActivityDataAsync();
			if (activities.Any())
			{
				_logger.LogDebug($"Collected {activities.Count} activities (interval: {_currentActivityInterval}s)");
				bool sent = await _serverCommunicationService.SendActivityDataAsync(activities);
				_logger.LogDebug($"Activities sent: {( sent ? "SUCCESS" : "FAILED" )}");

				// Показываем первые несколько активностей для отладки
				foreach (var activity in activities.Take(3))
				{
					var memoryMB = activity.MemoryUsage > 0 ? ( activity.MemoryUsage / ( 1024.0 * 1024.0 ) ).ToString("F1") : "0";
					_logger.LogDebug($"Activity: {activity.ActivityType} - {activity.ProcessName} " +
								   $"({activity.WindowTitle}) - Memory: {memoryMB}MB, CPU: {activity.CpuUsage:F1}%");
				}
				if (activities.Count > 3)
				{
					_logger.LogDebug($"... and {activities.Count - 3} more activities");
				}
			}
			else
			{
				_logger.LogDebug("No activities collected");
			}
		}
		catch (Exception ex)
		{
			if (!_shutdownRequested)
			{
				_logger.LogError(ex, "ERROR collecting activity");
			}
		}
	}

	private async Task SendHeartbeat(string clientId)
	{
		try
		{
			if (_shutdownRequested) return;

			bool sent = await _serverCommunicationService.SendHeartbeatAsync(clientId);
			_logger.LogDebug($"Heartbeat sent: {( sent ? "SUCCESS" : "FAILED" )}");
		}
		catch (Exception ex)
		{
			if (!_shutdownRequested)
			{
				_logger.LogError(ex, "ERROR sending heartbeat");
			}
		}
	}

	private async Task RefreshConfiguration(string clientId)
	{
		try
		{
			if (_shutdownRequested) return;
			await _configurationService.RefreshConfigurationAsync(clientId);
		}
		catch (Exception ex)
		{
			if (!_shutdownRequested)
			{
				_logger.LogError(ex, "ERROR refreshing configuration");
			}
		}
	}

	private void DisposeTimers()
	{
		_screenshotTimer?.Dispose();
		_activityTimer?.Dispose();
		_heartbeatTimer?.Dispose();
		_configTimer?.Dispose();
		_commandCheckTimer?.Dispose();
	}

	public void Dispose()
	{
		DisposeTimers();
		_cancellationTokenSource?.Dispose();
	}
}