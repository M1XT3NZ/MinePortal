using CommunityToolkit.Mvvm.ComponentModel;

namespace MinePortal.ViewModels;

public abstract class ViewModelBase : ObservableObject
{
    public virtual string Title => GetType().Name.Replace("ViewModel", string.Empty, StringComparison.Ordinal);
}
