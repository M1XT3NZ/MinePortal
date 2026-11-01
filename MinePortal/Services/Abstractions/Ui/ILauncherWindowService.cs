namespace MinePortal.Services.Abstractions.Ui;

public interface ILauncherWindowService
{
    void Shutdown();

    void Minimize();

    void Restore();
}
