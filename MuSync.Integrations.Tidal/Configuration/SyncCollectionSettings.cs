using System.Diagnostics.CodeAnalysis;
using MuSync.Shared.Configuration;
using MuSync.Shared.Constants;

namespace MuSync.Integrations.Tidal.Configuration;

[SuppressMessage("ReSharper", "UnusedAutoPropertyAccessor.Global")]
public sealed class SyncCollectionSettings : ISettings
{
    public static string SectionName => $"{AppConstants.AppSettings.FunctionalitiesSectionName}:Sync_Collection";

    public bool RemoveFromTidalCollection { get; set; }
}