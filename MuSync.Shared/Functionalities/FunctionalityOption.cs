namespace MuSync.Shared.Functionalities;

public sealed class FunctionalityOption(string name, Func<CancellationToken, Task<string>> runAsync)
{
    public string Name => name;
    public bool IsSelected { get; set; } = true;

    /// <returns>What the run changed, as the message that ends its log.</returns>
    public Task<string> RunAsync(CancellationToken cancellationToken) => runAsync(cancellationToken);
}
