namespace MinePortal.ViewModels;

public abstract class PageViewModelBase(string title) : ViewModelBase
{
    public override string Title { get; } = title;
}
