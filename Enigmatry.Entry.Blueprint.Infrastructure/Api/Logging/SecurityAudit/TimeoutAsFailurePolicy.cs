using Azure.Core;
using Azure.Core.Pipeline;

namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

// LogsIngestionClient ignores cancelled requests of a split upload, and Azure.Core reports a timeout as a cancellation.
internal sealed class TimeoutAsFailurePolicy : HttpPipelinePolicy
{
    public override void Process(HttpMessage message, ReadOnlyMemory<HttpPipelinePolicy> pipeline)
    {
        try
        {
            ProcessNext(message, pipeline);
        }
        catch (OperationCanceledException exception) when (!message.CancellationToken.IsCancellationRequested)
        {
            throw CreateTimeoutException(exception);
        }
    }

    public override async ValueTask ProcessAsync(HttpMessage message, ReadOnlyMemory<HttpPipelinePolicy> pipeline)
    {
        try
        {
            await ProcessNextAsync(message, pipeline);
        }
        catch (OperationCanceledException exception) when (!message.CancellationToken.IsCancellationRequested)
        {
            throw CreateTimeoutException(exception);
        }
    }

    private static TimeoutException CreateTimeoutException(OperationCanceledException exception) =>
        new("The Azure Monitor request timed out.", exception);
}
