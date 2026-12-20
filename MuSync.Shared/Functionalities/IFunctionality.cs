namespace MuSync.Shared.Functionalities;

public interface IFunctionality
{
    string Group { get; }
    string Name { get; }

    Task RunAsync(CancellationToken cancellationToken);
}