using MuSync.Shared.Configuration;
using MuSync.Shared.Constants;

namespace MuSync.Integrations.Tidal.Configuration;

public sealed class SyncCollectionSettings : ISettings
{
    public static string SectionName => $"{AppConstants.AppSettings.FunctionalitiesSectionName}:Sync_Collection";

    public bool RemoveFromTidalCollection { get; set; }
}