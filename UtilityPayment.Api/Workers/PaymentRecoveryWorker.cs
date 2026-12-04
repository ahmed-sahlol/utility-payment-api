using UtilityPayment.Api.Payments;

namespace UtilityPayment.Api.Workers;

public sealed class PaymentRecoveryWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<PaymentRecoveryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var service = scope.ServiceProvider.GetRequiredService<PaymentService>();
                var recovered = await service.RecoverAsync(stoppingToken);
                if (recovered > 0) logger.LogInformation("Recovered {Count} interrupted payments.", recovered);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception) { logger.LogError(exception, "Payment recovery failed."); }
        }
    }
}
