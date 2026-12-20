using System.Diagnostics.CodeAnalysis;
using MuSync.Shared.Constants;

namespace MuSync.Shared.Configuration;

[SuppressMessage("ReSharper", "AutoPropertyCanBeMadeGetOnly.Global")]
public sealed class GeneralSettings : ISettings
{
    public static string SectionName => AppConstants.AppSettings.GeneralSectionName;
    public string MainDataDirectory { get; set; } = string.Empty;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(MainDataDirectory))
        {
            throw new InvalidOperationException(
                $"No MainDataDirectory. Fill the \"{SectionName}\" section in appsettings.json with the data directory path.");
        }
    }
}