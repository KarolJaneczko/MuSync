namespace MuSync.Shared.Functionalities;

public sealed record DiscographyBoard(
    IReadOnlyList<DiscographyBoardRow> ToCheck,
    IReadOnlyList<DiscographyBoardRow> UpToDate,
    IReadOnlyList<DiscographyBoardRow> Updated);