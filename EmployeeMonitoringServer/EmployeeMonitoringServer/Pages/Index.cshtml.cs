using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace EmployeeMonitoringServer.Pages
{
	public class IndexModel : PageModel
	{
		public IActionResult OnGet()
		{
			// Перенаправляем на Dashboard
			return RedirectToPage("/Dashboard");
		}
	}
}