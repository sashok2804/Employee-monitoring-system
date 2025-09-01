namespace EmployeeMonitoringClient.Models;

public class SystemInfo
{
	public string ComputerName { get; set; } = string.Empty;
	public string UserName { get; set; } = string.Empty;
	public string Domain { get; set; } = string.Empty;
	public string OperatingSystem { get; set; } = string.Empty;
	public string ClientVersion { get; set; } = string.Empty;
	public DateTime LastSeen { get; set; }
}

public class ScreenshotData
{
	public string ComputerName { get; set; } = string.Empty;
	public string UserName { get; set; } = string.Empty;
	public byte[] ImageData { get; set; } = Array.Empty<byte>();
	public DateTime Timestamp { get; set; }
	public int Width { get; set; }
	public int Height { get; set; }

	// Новые поля для информации об активном приложении
	public string ActiveApplicationName { get; set; } = string.Empty;
	public string ActiveWindowTitle { get; set; } = string.Empty;
	public string ProcessName { get; set; } = string.Empty;
}

public class ActivityData
{
	public string ComputerName { get; set; } = string.Empty;
	public string UserName { get; set; } = string.Empty;
	public DateTime Timestamp { get; set; }
	public string ActivityType { get; set; } = string.Empty;
	public string WindowTitle { get; set; } = string.Empty;
	public string ProcessName { get; set; } = string.Empty;
	public string ApplicationName { get; set; } = string.Empty;
	public int ProcessId { get; set; }
	public long MemoryUsage { get; set; }
	public double CpuUsage { get; set; }
	public string AdditionalData { get; set; } = string.Empty;
}

public class ClientConfiguration
{
	public int ScreenshotInterval { get; set; } = 30;
	public int ActivityLogInterval { get; set; } = 5;
	public bool EnableProcessMonitoring { get; set; } = true;
	public bool EnableWebsiteTracking { get; set; } = true;
	public List<string> BlockedProcesses { get; set; } = new();
	public List<string> MonitoredProcesses { get; set; } = new();
}