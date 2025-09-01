using EmployeeMonitoringClient.Models;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Management;
using Microsoft.Extensions.Logging;

namespace EmployeeMonitoringClient.Services;

public class ActivityMonitorService : IActivityMonitorService
{
	private readonly ISystemInfoService _systemInfoService;
	private readonly ILogger<ActivityMonitorService> _logger;
	private System.Threading.Timer? _monitoringTimer;
	private readonly List<ActivityData> _collectedData = new();
	private readonly object _lockObject = new();
	private readonly Dictionary<int, DateTime> _processLastCpuTime = new();
	private readonly Dictionary<int, TimeSpan> _processLastTotalProcessorTime = new();

	public ActivityMonitorService(ISystemInfoService systemInfoService, ILogger<ActivityMonitorService> logger)
	{
		_systemInfoService = systemInfoService;
		_logger = logger;
	}

	public void StartMonitoring()
	{
		_logger.LogInformation("Activity monitoring started");
	}

	public void StopMonitoring()
	{
		_logger.LogInformation("Activity monitoring stopped");
		_monitoringTimer?.Dispose();
	}

	public async Task<List<ActivityData>> CollectActivityDataAsync()
	{
		var activities = new List<ActivityData>();
		var systemInfo = _systemInfoService.GetSystemInfo();

		try
		{
			// Получаем информацию об активном окне
			var activeWindow = GetActiveWindowInfo();
			if (activeWindow != null)
			{
				activities.Add(activeWindow);
			}

			// Собираем информацию о процессах с наибольшим потреблением памяти
			var processes = Process.GetProcesses()
				.Where(p => !p.HasExited)
				.ToList();

			// Сначала получаем информацию о памяти для всех процессов
			var processMemoryInfo = new List<(Process process, long memory)>();

			foreach (var process in processes)
			{
				try
				{
					if (!process.HasExited)
					{
						var memoryUsage = GetProcessMemoryUsage(process);
						if (memoryUsage > 0) // Учитываем только процессы с известным использованием памяти
						{
							processMemoryInfo.Add((process, memoryUsage));
						}
					}
				}
				catch (Exception ex)
				{
					_logger.LogDebug(ex, $"Failed to get memory for process {process.ProcessName}");
				}
			}

			// Берем топ-15 процессов по памяти
			var topProcesses = processMemoryInfo
				.OrderByDescending(p => p.memory)
				.Take(15)
				.ToList();

			foreach (var (process, memory) in topProcesses)
			{
				try
				{
					if (!process.HasExited)
					{
						var cpuUsage = GetProcessCpuUsage(process);

						var activity = new ActivityData
						{
							ComputerName = systemInfo.ComputerName,
							UserName = systemInfo.UserName,
							Timestamp = DateTime.Now,
							ActivityType = "Process",
							ProcessName = process.ProcessName,
							ProcessId = process.Id,
							WindowTitle = GetWindowTitle(process),
							ApplicationName = GetApplicationName(process),
							MemoryUsage = memory, // Используем уже полученное значение
							CpuUsage = cpuUsage
						};

						activities.Add(activity);
					}
				}
				catch (Exception ex)
				{
					_logger.LogDebug(ex, $"Failed to collect activity for process {process.ProcessName}");
				}
				finally
				{
					process.Dispose();
				}
			}

			// Освобождаем остальные процессы
			foreach (var process in processes.Where(p => !topProcesses.Any(tp => tp.process.Id == p.Id)))
			{
				process.Dispose();
			}

			_logger.LogDebug($"Collected {activities.Count} activities");
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, "Error collecting activity data");
		}

		return activities;
	}

	private double GetProcessCpuUsage(Process process)
	{
		try
		{
			var currentTime = DateTime.Now;
			var currentTotalTime = process.TotalProcessorTime;

			if (_processLastCpuTime.ContainsKey(process.Id) && _processLastTotalProcessorTime.ContainsKey(process.Id))
			{
				var timeDiff = currentTime - _processLastCpuTime[process.Id];
				var cpuTimeDiff = currentTotalTime - _processLastTotalProcessorTime[process.Id];

				if (timeDiff.TotalMilliseconds > 0)
				{
					var cpuUsage = ( cpuTimeDiff.TotalMilliseconds / timeDiff.TotalMilliseconds ) * 100.0 / Environment.ProcessorCount;

					_processLastCpuTime[process.Id] = currentTime;
					_processLastTotalProcessorTime[process.Id] = currentTotalTime;

					return Math.Min(100.0, Math.Max(0.0, cpuUsage));
				}
			}

			_processLastCpuTime[process.Id] = currentTime;
			_processLastTotalProcessorTime[process.Id] = currentTotalTime;

			return 0.0;
		}
		catch (Exception ex)
		{
			_logger.LogDebug(ex, $"Failed to get CPU usage for process {process.ProcessName}");
			return 0.0;
		}
	}

	private long GetProcessMemoryUsage(Process process)
	{
		try
		{
			// Метод 1: Попробуем WorkingSet64
			var workingSet = process.WorkingSet64;
			if (workingSet > 0)
			{
				return workingSet;
			}

			// Метод 2: Попробуем через WMI (более точно)
			try
			{
				using var searcher = new ManagementObjectSearcher(
					$"SELECT WorkingSetSize FROM Win32_Process WHERE ProcessId = {process.Id}");
				using var collection = searcher.Get();

				foreach (ManagementObject obj in collection)
				{
					var wmiMemory = obj["WorkingSetSize"];
					if (wmiMemory != null && ulong.TryParse(wmiMemory.ToString(), out ulong memory))
					{
						return (long)memory;
					}
				}
			}
			catch (Exception wmiEx)
			{
				_logger.LogDebug(wmiEx, $"WMI memory query failed for process {process.ProcessName}");
			}

			// Метод 3: Попробуем PagedMemorySize64
			var pagedMemory = process.PagedMemorySize64;
			if (pagedMemory > 0)
			{
				return pagedMemory;
			}

			// Метод 4: Попробуем VirtualMemorySize64
			var virtualMemory = process.VirtualMemorySize64;
			if (virtualMemory > 0)
			{
				// Ограничиваем виртуальную память разумными пределами (не больше 8GB)
				return Math.Min(virtualMemory, 8L * 1024 * 1024 * 1024);
			}

			_logger.LogDebug($"All memory methods failed for process {process.ProcessName} (PID: {process.Id})");
			return 0;
		}
		catch (Exception ex)
		{
			_logger.LogDebug(ex, $"Failed to get memory usage for process {process.ProcessName}");
			return 0;
		}
	}

	private string GetWindowTitle(Process process)
	{
		try
		{
			return !string.IsNullOrEmpty(process.MainWindowTitle) ? process.MainWindowTitle : "No Title";
		}
		catch
		{
			return "No Title";
		}
	}

	private string GetApplicationName(Process process)
	{
		try
		{
			// Пытаемся получить описание продукта
			var mainModule = process.MainModule;
			if (!string.IsNullOrEmpty(mainModule?.FileVersionInfo?.ProductName))
			{
				return mainModule.FileVersionInfo.ProductName;
			}

			return process.ProcessName;
		}
		catch
		{
			return process.ProcessName;
		}
	}

	private ActivityData? GetActiveWindowInfo()
	{
		try
		{
			var foregroundWindow = GetForegroundWindow();
			if (foregroundWindow != IntPtr.Zero)
			{
				GetWindowThreadProcessId(foregroundWindow, out uint processId);
				using var process = Process.GetProcessById((int)processId);
				var systemInfo = _systemInfoService.GetSystemInfo();

				return new ActivityData
				{
					ComputerName = systemInfo.ComputerName,
					UserName = systemInfo.UserName,
					Timestamp = DateTime.Now,
					ActivityType = "ActiveWindow",
					ProcessName = process.ProcessName,
					ProcessId = process.Id,
					WindowTitle = GetWindowText(foregroundWindow),
					ApplicationName = GetApplicationName(process),
					MemoryUsage = GetProcessMemoryUsage(process),
					CpuUsage = GetProcessCpuUsage(process)
				};
			}
		}
		catch (Exception ex)
		{
			_logger.LogDebug(ex, "Error getting active window");
		}

		return null;
	}

	private string GetWindowText(IntPtr hWnd)
	{
		try
		{
			var length = GetWindowTextLength(hWnd);
			if (length == 0) return string.Empty;

			var builder = new StringBuilder(length + 1);
			GetWindowText(hWnd, builder, builder.Capacity);
			return builder.ToString();
		}
		catch
		{
			return string.Empty;
		}
	}

	// Windows API imports
	[DllImport("user32.dll")]
	private static extern IntPtr GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);

	[DllImport("user32.dll")]
	private static extern int GetWindowTextLength(IntPtr hWnd);

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
}