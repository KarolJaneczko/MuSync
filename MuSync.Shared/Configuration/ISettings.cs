namespace MuSync.Shared.Configuration;

public interface ISettings
{
    static abstract string SectionName { get; }

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when a required value is missing or wrong.
    /// Optional: a class with nothing required leaves this as is.
    /// </summary>
    void Validate()
    {
    }
}