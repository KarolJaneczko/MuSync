namespace MuSync.Shared.Functionalities;

public sealed class FunctionalityOption(string name, Func<CancellationToken, Task>? runAsync = null)
{
    public string Name => name;
    public bool IsSelected { get; set; } = true;

    public Task RunAsync(CancellationToken cancellationToken) => runAsync?.Invoke(cancellationToken) ?? Task.CompletedTask;
}
