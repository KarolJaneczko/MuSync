using System.Net;

namespace MuSync.Integrations.Tidal.Exceptions;

public sealed class TidalApiException(string message) : Exception(message)
{
    private const int MaxBodyLength = 800;

    public HttpStatusCode? StatusCode { get; init; }

    public static TidalApiException FromResponse(string what, HttpStatusCode statusCode, string? body)
    {
        var details = string.IsNullOrWhiteSpace(body)
            ? string.Empty
            : $" Response: {body[..Math.Min(body.Length, MaxBodyLength)]}";

        return new TidalApiException($"{what} finished with an error {(int)statusCode} ({statusCode}).{details}")
        {
            StatusCode = statusCode,
        };
    }
}