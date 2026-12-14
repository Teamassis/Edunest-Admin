using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EduNestAdmin.Services
{
    /// <summary>
    /// Background worker ដែលពិនិត្យ និង Clear ប្រវត្តិ Report ដែលមានអាយុគ្រប់ ១ ឆ្នាំរៀងរាល់ 24 ម៉ោងម្ដង។
    /// </summary>
    public class ReportHistoryCleanupService : BackgroundService
    {
        private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(24);
        private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(10);

        private readonly ReportFlaggingService _reportFlaggingService;
        private readonly ILogger<ReportHistoryCleanupService> _logger;

        public ReportHistoryCleanupService(
            ReportFlaggingService reportFlaggingService,
            ILogger<ReportHistoryCleanupService> logger)
        {
            _reportFlaggingService = reportFlaggingService;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                await Task.Delay(StartupDelay, stoppingToken);
                await RunCleanupSafeAsync();

                using var timer = new PeriodicTimer(CleanupInterval);
                while (await timer.WaitForNextTickAsync(stoppingToken))
                {
                    await RunCleanupSafeAsync();
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Graceful shutdown
            }
        }

        private async Task RunCleanupSafeAsync()
        {
            try
            {
                int cleared = await _reportFlaggingService.ClearExpiredReportHistoriesAsync();
                if (cleared > 0)
                {
                    _logger.LogInformation("Auto-cleared 1-year report history for {Count} account(s).", cleared);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while running 1-year report history cleanup.");
            }
        }
    }
}
