using Microsoft.AspNetCore.Mvc.RazorPages;
using EmployeeMonitoringServer.Services;

namespace EmployeeMonitoringServer.Pages;

public class ActivitiesModel : PageModel
{
	private readonly IMonitoringService _monitoringService;

	public ActivitiesModel(IMonitoringService monitoringService)
	{
		_monitoringService = monitoringService;
	}

	public string? ClientId { get; set; }

	public async Task OnGetAsync(string? clientId)
	{
		ClientId = clientId;
	}
}