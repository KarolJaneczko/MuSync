namespace MuSync.Shared.Functionalities;

public interface IFunctionality
{
    string Group { get; }
    string Name { get; }
    IReadOnlyList<FunctionalityOption> Options => [];

    Task RunAsync(CancellationToken cancellationToken);
}