namespace EmployeeMonitoringServer.Models;

public class SystemInfo
{
	public int Id { get; set; }
	public string ComputerName { get; set; } = string.Empty;
	public string UserName { get; set; } = string.Empty;
	public string Domain { get; set; } = string.Empty;
	public string OperatingSystem { get; set; } = string.Empty;
	public string ClientVersion { get; set; } = string.Empty;
	public DateTime FirstSeen { get; set; }
	public DateTime LastSeen { get; set; }
	public bool IsOnline { get; set; }
	public string ClientId => $"{ComputerName}_{UserName}";
}

public class Screenshot
{
	public int Id { get; set; }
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
	public bool IsFlagged { get; set; } = false;

	public string ClientId => $"{ComputerName}_{UserName}";
}

public class Activity
{
	public int Id { get; set; }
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
	public string ClientId => $"{ComputerName}_{UserName}";
}

public class ClientConfiguration
{
	public int Id { get; set; }
	public string? ComputerName { get; set; }
	public string? UserName { get; set; }
	public int ScreenshotInterval { get; set; } = 30;
	public int ActivityLogInterval { get; set; } = 5;
	public bool EnableProcessMonitoring { get; set; } = true;
	public bool EnableWebsiteTracking { get; set; } = true;
	public string BlockedProcesses { get; set; } = string.Empty;
	public string MonitoredProcesses { get; set; } = string.Empty;
	public int Priority { get; set; } = 1; // 1=User, 2=Computer, 3=Specific combination
	public DateTime CreatedAt { get; set; } = DateTime.Now;
	public DateTime UpdatedAt { get; set; } = DateTime.Now;

	public string GetIdentifier() =>
		!string.IsNullOrEmpty(ComputerName) && !string.IsNullOrEmpty(UserName)
			? $"{ComputerName}_{UserName}"
			: ComputerName ?? UserName ?? "Default";
}

// Новая модель для команд клиенту
public class ClientCommand
{
	public int Id { get; set; }
	public string ClientId { get; set; } = string.Empty;
	public string Command { get; set; } = string.Empty; // "shutdown", "restart", etc.
	public DateTime CreatedAt { get; set; } = DateTime.Now;
	public DateTime? ExecutedAt { get; set; }
	public bool IsExecuted { get; set; } = false;
}

// DTOs for API
public class SystemInfoDto
{
	public string ComputerName { get; set; } = string.Empty;
	public string UserName { get; set; } = string.Empty;
	public string Domain { get; set; } = string.Empty;
	public string OperatingSystem { get; set; } = string.Empty;
	public string ClientVersion { get; set; } = string.Empty;
	public DateTime LastSeen { get; set; }
}

public class ScreenshotDto
{
	public string ComputerName { get; set; } = string.Empty;
	public string UserName { get; set; } = string.Empty;
	public byte[] ImageData { get; set; } = Array.Empty<byte>();
	public DateTime Timestamp { get; set; }
	public int Width { get; set; }
	public int Height { get; set; }
	public string ActiveApplicationName { get; set; } = string.Empty;
	public string ActiveWindowTitle { get; set; } = string.Empty;
	public string ProcessName { get; set; } = string.Empty;
}

public class ActivityDto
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

public class HeartbeatDto
{
	public string ClientId { get; set; } = string.Empty;
	public DateTime Timestamp { get; set; }
}