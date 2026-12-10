using MedFlow.Core.Interfaces;
using Microsoft.Extensions.Logging;

namespace MedFlow.Infrastructure.Maintenance;

public class StatusMaintenanceProcessor : IStatusMaintenance
{
    private readonly IInvoiceRepository _invoices;
    private readonly IPrescriptionRepository _prescriptions;
    private readonly ILogger<StatusMaintenanceProcessor> _logger;

    public StatusMaintenanceProcessor(IInvoiceRepository invoices, IPrescriptionRepository prescriptions,
        ILogger<StatusMaintenanceProcessor> logger)
    {
        _invoices = invoices; _prescriptions = prescriptions; _logger = logger;
    }

    public async Task<StatusMaintenanceResult> RunAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var overdue = await _invoices.UpdateOverdueStatusesAsync();
        ct.ThrowIfCancellationRequested();
        var rx = await _prescriptions.UpdateExpiryStatusesAsync();
        if (overdue > 0 || rx > 0)
            _logger.LogInformation("Status maintenance: {Overdue} invoices marked overdue, {Rx} prescriptions updated", overdue, rx);
        return new StatusMaintenanceResult(overdue, rx);
    }
}
