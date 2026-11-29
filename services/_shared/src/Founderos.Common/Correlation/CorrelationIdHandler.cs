namespace Founderos.Common.Correlation;

/// <summary>
/// Adds the current correlation id to outgoing <see cref="HttpClient"/> requests (service-to-service calls).
/// Register with <c>services.AddHttpClient("x").AddCorrelationId()</c>.
/// </summary>
public sealed class CorrelationIdHandler : DelegatingHandler
{
    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var id = CorrelationId.Current;
        if (id is not null && !request.Headers.Contains(CorrelationId.HeaderName))
        {
            request.Headers.TryAddWithoutValidation(CorrelationId.HeaderName, id);
        }
        return base.SendAsync(request, cancellationToken);
    }
}
