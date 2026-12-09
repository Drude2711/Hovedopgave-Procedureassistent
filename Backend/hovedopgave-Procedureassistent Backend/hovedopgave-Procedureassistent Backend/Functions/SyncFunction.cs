using Common;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace hovedopgave_Procedureassistent_Backend.Functions;

// Kører hver nat og holder Storage opdateret med procedurerne i SharePoint
public class SyncFunction
{
    private readonly ILogger<SyncFunction> _logger;

    public SyncFunction(ILogger<SyncFunction> logger)
    {
        _logger = logger;
    }

    // "0 0 1 * * *" = kl. 01:00 
    [Function("sync")]
    public async Task Run([TimerTrigger("0 0 1 * * *")] TimerInfo timer)
    {
        _logger.LogInformation("Synkronisering startet");
        await new CommonServices(_logger).SyncAsync();
    }
}
