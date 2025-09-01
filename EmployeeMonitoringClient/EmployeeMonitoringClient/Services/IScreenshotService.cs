using EmployeeMonitoringClient.Models;

namespace EmployeeMonitoringClient.Services;

public interface IScreenshotService
{
	Task<ScreenshotData> CaptureScreenshotAsync();
}