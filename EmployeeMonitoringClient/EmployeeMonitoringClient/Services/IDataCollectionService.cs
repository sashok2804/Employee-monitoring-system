namespace EmployeeMonitoringClient.Services;

public interface IDataCollectionService
{
	Task StartCollectionAsync(CancellationToken cancellationToken);
}