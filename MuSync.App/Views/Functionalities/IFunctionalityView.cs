namespace MuSync.Views.Functionalities;

public interface IFunctionalityView
{
    event Action<bool>? RunningChanged;

    void SetRunEnabled(bool enabled);

    Task StopAsync(TimeSpan timeout);
}