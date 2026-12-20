namespace MuSync.Shared.Constants;

public static class AppConstants
{
    public const string AppName = "MuSync";

    public static class AppSettings
    {
        public const string FunctionalitiesSectionName = "Functionalities";
        public const string GeneralSectionName = "General";
        public const string IntegrationsSectionName = "Integrations";
    }

    public static class Database
    {
        public const string FileName = "MuSync.db";

        // How long a write waits for a lock held by another connection before it fails. Never 0: Microsoft.Data.Sqlite reads that as no limit.
        public const int LockTimeoutSeconds = 10;
    }

    public static class Settings
    {
        public const string EnvironmentPrefix = "MUSYNC_";
        public const string FileName = "appsettings.json";
        public const string LocalFileName = "appsettings.local.json";
    }
}