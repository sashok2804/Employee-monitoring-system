// MonitoringWorker.cs - Debug Version
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EmployeeMonitoringClient.Services;

public class MonitoringWorker : BackgroundService
{
	private readonly IDataCollectionService _dataCollectionService;
	private readonly ISystemInfoService _systemInfoService;
	private readonly ILogger<MonitoringWorker> _logger;

	public MonitoringWorker(
		IDataCollectionService dataCollectionService,
		ISystemInfoService systemInfoService,
		ILogger<MonitoringWorker> logger)
	{
		_dataCollectionService = dataCollectionService;
		_systemInfoService = systemInfoService;
		_logger = logger;
	}

	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		try
		{
			Console.WriteLine("=== MonitoringWorker Started ===");

			// Показываем информацию о системе
			var systemInfo = _systemInfoService.GetSystemInfo();
			var clientId = _systemInfoService.GetUniqueClientId();

			Console.WriteLine($"Computer Name: {systemInfo.ComputerName}");
			Console.WriteLine($"User Name: {systemInfo.UserName}");
			Console.WriteLine($"Domain: {systemInfo.Domain}");
			Console.WriteLine($"Client ID: {clientId}");
			Console.WriteLine($"OS: {systemInfo.OperatingSystem}");
			Console.WriteLine();

			Console.WriteLine("Starting data collection services...");
			Console.WriteLine("Press Ctrl+C to stop monitoring");
			Console.WriteLine();

			// Запускаем основной сервис сбора данных
			await _dataCollectionService.StartCollectionAsync(stoppingToken);
		}
		catch (OperationCanceledException)
		{
			Console.WriteLine("=== MonitoringWorker Cancelled ===");
		}
		catch (Exception ex)
		{
			Console.WriteLine($"=== MonitoringWorker Error ===");
			Console.WriteLine($"Error: {ex.Message}");
			Console.WriteLine($"Stack trace: {ex.StackTrace}");
			_logger.LogError(ex, "Error in monitoring worker");
		}
		finally
		{
			Console.WriteLine("=== MonitoringWorker Stopped ===");
		}
	}

	public override async Task StartAsync(CancellationToken cancellationToken)
	{
		Console.WriteLine("MonitoringWorker: StartAsync called");
		await base.StartAsync(cancellationToken);
	}

	public override async Task StopAsync(CancellationToken cancellationToken)
	{
		Console.WriteLine("MonitoringWorker: StopAsync called");
		await base.StopAsync(cancellationToken);
	}
}