using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Text;
using System.Diagnostics;
using EmployeeMonitoringClient.Models;
using Microsoft.Extensions.Logging;

namespace EmployeeMonitoringClient.Services;

public class ScreenshotService : IScreenshotService
{
	private readonly ISystemInfoService _systemInfoService;
	private readonly ILogger<ScreenshotService> _logger;

	public ScreenshotService(ISystemInfoService systemInfoService, ILogger<ScreenshotService> logger)
	{
		_systemInfoService = systemInfoService;
		_logger = logger;
	}

	public async Task<ScreenshotData> CaptureScreenshotAsync()
	{
		return await Task.Run(() =>
		{
			try
			{
				var bounds = Screen.PrimaryScreen.Bounds;
				using var bitmap = new Bitmap(bounds.Width, bounds.Height);
				using var graphics = Graphics.FromImage(bitmap);

				// Захватываем экран
				graphics.CopyFromScreen(bounds.X, bounds.Y, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);

				// Получаем информацию об активном приложении
				var activeAppInfo = GetActiveApplicationInfo();

				// Конвертируем в JPEG с качеством 85% для баланса размера и качества
				var encoderParams = new EncoderParameters(1);
				encoderParams.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 85L);
				var jpegCodec = ImageCodecInfo.GetImageDecoders().First(codec => codec.FormatID == ImageFormat.Jpeg.Guid);

				using var stream = new MemoryStream();
				bitmap.Save(stream, jpegCodec, encoderParams);

				var systemInfo = _systemInfoService.GetSystemInfo();

				var screenshotData = new ScreenshotData
				{
					ComputerName = systemInfo.ComputerName,
					UserName = systemInfo.UserName,
					ImageData = stream.ToArray(),
					Timestamp = DateTime.Now,
					Width = bounds.Width,
					Height = bounds.Height,
					ActiveApplicationName = activeAppInfo.ApplicationName,
					ActiveWindowTitle = activeAppInfo.WindowTitle,
					ProcessName = activeAppInfo.ProcessName
				};

				_logger.LogDebug($"Screenshot captured: {screenshotData.Width}x{screenshotData.Height}, " +
								$"Size: {screenshotData.ImageData.Length} bytes, " +
								$"Active app: {activeAppInfo.ApplicationName}");

				return screenshotData;
			}
			catch (Exception ex)
			{
				_logger.LogError(ex, "Error capturing screenshot");

				// Возвращаем пустой скриншот в случае ошибки
				var systemInfo = _systemInfoService.GetSystemInfo();
				return new ScreenshotData
				{
					ComputerName = systemInfo.ComputerName,
					UserName = systemInfo.UserName,
					ImageData = Array.Empty<byte>(),
					Timestamp = DateTime.Now,
					Width = 0,
					Height = 0,
					ActiveApplicationName = "Unknown",
					ActiveWindowTitle = "Error capturing",
					ProcessName = "unknown"
				};
			}
		});
	}

	private ActiveApplicationInfo GetActiveApplicationInfo()
	{
		try
		{
			var foregroundWindow = GetForegroundWindow();
			if (foregroundWindow == IntPtr.Zero)
			{
				return new ActiveApplicationInfo
				{
					ApplicationName = "Unknown",
					WindowTitle = "No active window",
					ProcessName = "unknown"
				};
			}

			// Получаем ID процесса активного окна
			GetWindowThreadProcessId(foregroundWindow, out uint processId);

			// Получаем заголовок окна
			var windowTitle = GetWindowText(foregroundWindow);

			// Получаем информацию о процессе
			try
			{
				using var process = Process.GetProcessById((int)processId);
				var processName = process.ProcessName;
				var applicationName = GetApplicationName(process);

				return new ActiveApplicationInfo
				{
					ApplicationName = applicationName,
					WindowTitle = windowTitle,
					ProcessName = processName
				};
			}
			catch (Exception ex)
			{
				_logger.LogWarning(ex, $"Failed to get process info for PID {processId}");
				return new ActiveApplicationInfo
				{
					ApplicationName = "System Process",
					WindowTitle = windowTitle,
					ProcessName = "system"
				};
			}
		}
		catch (Exception ex)
		{
			_logger.LogWarning(ex, "Failed to get active application info");
			return new ActiveApplicationInfo
			{
				ApplicationName = "Unknown",
				WindowTitle = "Error",
				ProcessName = "unknown"
			};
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

			// Если не получилось, используем имя процесса
			return process.ProcessName;
		}
		catch
		{
			return process.ProcessName;
		}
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

	public class ActiveApplicationInfo
	{
		public string ApplicationName { get; set; } = string.Empty;
		public string WindowTitle { get; set; } = string.Empty;
		public string ProcessName { get; set; } = string.Empty;
	}
}