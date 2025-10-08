using Azure;
using Azure.Storage.Blobs;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Helpdesk.Server.Storage;

public sealed class BlobServiceHealthCheck(BlobServiceClient? client) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            if (client is null)
            {
                return HealthCheckResult.Healthy("Blob service not configured");
            }
            // Lightweight call to validate connectivity and auth
            await client.GetPropertiesAsync(cancellationToken: cancellationToken);
            return HealthCheckResult.Healthy("Blob service reachable");
        }
        catch (RequestFailedException ex)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, ex.Message);
        }
        catch (Exception ex)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, ex.Message);
        }
    }
}
