using Microsoft.AspNetCore.Mvc.RazorPages;
using EmployeeMonitoringServer.Services;

namespace EmployeeMonitoringServer.Pages;

public class ConfigurationModel : PageModel
{
	private readonly IConfigurationService _configurationService;

	public ConfigurationModel(IConfigurationService configurationService)
	{
		_configurationService = configurationService;
	}

	public string? ClientId { get; set; }

	public async Task OnGetAsync(string? clientId)
	{
		ClientId = clientId;
	}
}