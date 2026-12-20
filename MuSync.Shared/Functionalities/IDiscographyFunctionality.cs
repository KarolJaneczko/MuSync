namespace MuSync.Shared.Functionalities;

public interface IDiscographyFunctionality : IFunctionality
{
    Task<DiscographyBoard> GetBoardAsync(CancellationToken cancellationToken);

    Task MarkCheckedAsync(int tidalDiscographyId, CancellationToken cancellationToken);

    Task RecheckArtistAsync(int tidalDiscographyId, CancellationToken cancellationToken);
}