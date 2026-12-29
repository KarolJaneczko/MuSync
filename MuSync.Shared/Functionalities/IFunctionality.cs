namespace MuSync.Shared.Functionalities;

public interface IFunctionality
{
    string Name { get; }
    IReadOnlyList<FunctionalityOption> Options => [];

    Task RunAsync(CancellationToken cancellationToken);
}