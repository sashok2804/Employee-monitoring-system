using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using EmployeeMonitoringClient.Services;
using EmployeeMonitoringClient.Configuration;
using System.Runtime.InteropServices;

namespace EmployeeMonitoringClient;

class Program
{
	static async Task Main(string[] args)
	{
		// Создаем директорию для логов
		var logsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Logs");
		Directory.CreateDirectory(logsDir);

		// Принудительно показываем консоль в debug режиме
		var isDebugMode = args.Contains("--debug") || args.Contains("-d");

		if (isDebugMode)
		{
			var handle = GetConsoleWindow();
			ShowWindow(handle, 1); // SW_SHOWNORMAL
			Console.Title = "Employee Monitoring Client - Debug Mode";
		}
		else
		{
			// В production режиме скрываем консоль
			var handle = GetConsoleWindow();
			ShowWindow(handle, 0); // SW_HIDE
		}

		try
		{
			var host = CreateHostBuilder(args, isDebugMode).Build();

			// Получаем логгер для записи в лог о запуске
			var logger = host.Services.GetRequiredService<ILogger<Program>>();
			logger.LogInformation("=== Employee Monitoring Client Started ===");
			logger.LogInformation($"Debug Mode: {isDebugMode}");
			logger.LogInformation($"Arguments: {string.Join(" ", args)}");
			logger.LogInformation($"Version: 1.0.0");
			logger.LogInformation($"OS: {Environment.OSVersion}");
			logger.LogInformation($"Machine: {Environment.MachineName}");
			logger.LogInformation($"User: {Environment.UserName}");

			// Добавляем обработчик Ctrl+C для graceful shutdown
			Console.CancelKeyPress += (sender, e) =>
			{
				logger.LogInformation("=== Shutdown requested by user (Ctrl+C) ===");
				e.Cancel = true;
				var cancellationTokenSource = new CancellationTokenSource();
				cancellationTokenSource.Cancel();
				host.StopAsync(cancellationTokenSource.Token).Wait(5000); // Даем 5 секунд на завершение
			};

			// Добавляем обработчик завершения процесса
			AppDomain.CurrentDomain.ProcessExit += (sender, e) =>
			{
				logger.LogInformation("=== Process exit event ===");
			};

			await host.RunAsync();
		}
		catch (Exception ex)
		{
			// Логируем критическую ошибку в файл
			var logPath = Path.Combine(logsDir, $"critical-error-{DateTime.Now:yyyyMMdd}.log");
			await File.AppendAllTextAsync(logPath,
				$"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] CRITICAL ERROR: {ex}\n");

			if (isDebugMode)
			{
				Console.WriteLine($"=== CRITICAL ERROR ===");
				Console.WriteLine($"Error: {ex.Message}");
				Console.WriteLine($"Details logged to: {logPath}");
				Console.WriteLine("Press any key to exit...");
				Console.ReadKey();
			}
		}
		finally
		{
			if (isDebugMode)
			{
				Console.WriteLine("=== Application terminated ===");
			}
		}
	}

	static IHostBuilder CreateHostBuilder(string[] args, bool isDebugMode) =>
		Host.CreateDefaultBuilder(args)
			.ConfigureServices((context, services) =>
			{
				// Регистрируем все сервисы
				services.AddSingleton<AppSettings>();
				services.AddSingleton<ISystemInfoService, SystemInfoService>();
				services.AddSingleton<IScreenshotService, ScreenshotService>();
				services.AddSingleton<IActivityMonitorService, ActivityMonitorService>();
				services.AddSingleton<IServerCommunicationService, ServerCommunicationService>();
				services.AddSingleton<IConfigurationService, ConfigurationService>(); // Теперь с логгером
				services.AddSingleton<IDataCollectionService, DataCollectionService>();
				services.AddHostedService<MonitoringWorker>();
				services.AddHttpClient();

				// Настройка HttpClient с таймаутами
				services.AddHttpClient<IServerCommunicationService, ServerCommunicationService>(client =>
				{
					client.Timeout = TimeSpan.FromSeconds(30);
				});
			})
			.ConfigureLogging((context, logging) =>
			{
				logging.ClearProviders();

				// Настройка уровня логирования
				var logLevel = isDebugMode ? LogLevel.Debug : LogLevel.Information;
				logging.SetMinimumLevel(logLevel);

				// Логирование в консоль (только в debug режиме)
				if (isDebugMode)
				{
					logging.AddConsole();
				}

				// Логирование в файл (всегда)
				logging.AddFile(Path.Combine("Logs", "monitoring-{Date}.log"), logLevel);
			});

	[DllImport("kernel32.dll")]
	static extern IntPtr GetConsoleWindow();

	[DllImport("user32.dll")]
	static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
}

// Простая реализация логирования в файл
public static class FileLoggerExtensions
{
	public static ILoggingBuilder AddFile(this ILoggingBuilder builder, string path, LogLevel minLevel = LogLevel.Information)
	{
		builder.AddProvider(new FileLoggerProvider(path, minLevel));
		return builder;
	}
}

public class FileLoggerProvider : ILoggerProvider
{
	private readonly string _path;
	private readonly LogLevel _minLevel;

	public FileLoggerProvider(string path, LogLevel minLevel)
	{
		_path = path;
		_minLevel = minLevel;
	}

	public ILogger CreateLogger(string categoryName)
	{
		return new FileLogger(_path, categoryName, _minLevel);
	}

	public void Dispose() { }
}

public class FileLogger : ILogger
{
	private readonly string _path;
	private readonly string _categoryName;
	private readonly LogLevel _minLevel;
	private readonly object _lock = new object();

	public FileLogger(string path, string categoryName, LogLevel minLevel)
	{
		_path = path;
		_categoryName = categoryName;
		_minLevel = minLevel;
	}

	public IDisposable BeginScope<TState>(TState state) => NullScope.Instance;

	public bool IsEnabled(LogLevel logLevel) => logLevel >= _minLevel;

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		if (!IsEnabled(logLevel))
			return;

		var message = formatter(state, exception);
		var logEntry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{logLevel}] [{_categoryName}] {message}";

		if (exception != null)
		{
			logEntry += $"\nException: {exception}";
		}

		lock (_lock)
		{
			try
			{
				var actualPath = _path.Replace("{Date}", DateTime.Now.ToString("yyyyMMdd"));
				var directory = Path.GetDirectoryName(actualPath);
				if (!string.IsNullOrEmpty(directory))
				{
					Directory.CreateDirectory(directory);
				}

				File.AppendAllText(actualPath, logEntry + Environment.NewLine);
			}
			catch
			{
				// Игнорируем ошибки записи в лог
			}
		}
	}

	private class NullScope : IDisposable
	{
		public static NullScope Instance { get; } = new NullScope();
		public void Dispose() { }
	}
}