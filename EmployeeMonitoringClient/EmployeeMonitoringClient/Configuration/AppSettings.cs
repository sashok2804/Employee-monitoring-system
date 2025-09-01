namespace EmployeeMonitoringClient.Configuration;

public class AppSettings
{
	public string ServerUrl { get; set; } = "http://46.0.24.207:5000";
	public int DefaultScreenshotInterval { get; set; } = 30; // seconds
	public int ConfigurationRefreshInterval { get; set; } = 300; // seconds
	public string ClientVersion { get; set; } = "1.0.0";
}