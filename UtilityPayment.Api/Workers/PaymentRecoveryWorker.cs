using UtilityPayment.Api.Payments;

namespace UtilityPayment.Api.Workers;

public sealed class PaymentRecoveryWorker(IServiceScopeFactory scopeFactory, ILogger<PaymentRecoveryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var service = scope.ServiceProvider.GetRequiredService<PaymentService>();
                var count = await service.RecoverAsync(stoppingToken);
                if (count > 0) logger.LogInformation("Recovered {Count} interrupted payments.", count);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "Payment recovery iteration failed."); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
