namespace MuSync.Shared.Functionalities;

public sealed record DiscographyBoardRow(int TidalDiscographyId, string Name)
{
    public override string ToString() => Name;
}