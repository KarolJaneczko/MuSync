using Microsoft.Extensions.Logging;

namespace MuSync.Shared.Logging;

public sealed record LogEntry(
    DateTime Timestamp,
    LogLevel Level,
    string Category,
    string Message,
    Exception? Exception);