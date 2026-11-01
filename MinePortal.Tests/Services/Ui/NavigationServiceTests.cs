using Microsoft.Extensions.DependencyInjection;

namespace MinePortal.Tests.Services.Ui;

public sealed class NavigationServiceTests
{
    [Fact]
    public void CurrentViewModel_BeforeNavigate_ThrowsInvalidOperation()
    {
        var service = new NavigationService(new ServiceCollection().BuildServiceProvider());

        Assert.Throws<InvalidOperationException>(() => _ = service.CurrentViewModel);
    }

    [Fact]
    public void NavigateTo_ResolvesViewModelAndUpdatesCurrentViewModel()
    {
        var first = new FirstPageViewModel();
        var second = new SecondPageViewModel();
        var provider = new ServiceCollection()
            .AddSingleton(first)
            .AddSingleton(second)
            .BuildServiceProvider();
        var service = new NavigationService(provider);

        service.NavigateTo<FirstPageViewModel>();

        Assert.Same(first, service.CurrentViewModel);

        service.NavigateTo<SecondPageViewModel>();

        Assert.Same(second, service.CurrentViewModel);
    }

    [Fact]
    public void NavigateTo_WithConfigure_InvokesConfigureBeforePublishingCurrentViewModel()
    {
        var configuredTitle = string.Empty;
        var provider = new ServiceCollection()
            .AddTransient<FirstPageViewModel>()
            .BuildServiceProvider();
        var service = new NavigationService(provider);

        service.NavigateTo<FirstPageViewModel>(viewModel => configuredTitle = viewModel.Title);

        Assert.Equal("First", configuredTitle);
        Assert.Equal("First", service.CurrentViewModel.Title);
    }

    [Fact]
    public void NavigateTo_RaisesCurrentViewModelChanged()
    {
        var first = new FirstPageViewModel();
        var second = new SecondPageViewModel();
        var provider = new ServiceCollection()
            .AddSingleton(first)
            .AddSingleton(second)
            .BuildServiceProvider();
        var service = new NavigationService(provider);
        ViewModelBase? observed = null;
        service.CurrentViewModelChanged += (_, viewModel) => observed = viewModel;

        service.NavigateTo<FirstPageViewModel>();
        service.NavigateTo<SecondPageViewModel>();

        Assert.Same(second, observed);
    }

    [Fact]
    public void NavigateTo_DisposesPreviousDisposableViewModel()
    {
        var first = new DisposablePageViewModel("First");
        var second = new SecondPageViewModel();
        var provider = new ServiceCollection()
            .AddSingleton(first)
            .AddSingleton(second)
            .BuildServiceProvider();
        var service = new NavigationService(provider);

        service.NavigateTo<DisposablePageViewModel>();
        Assert.Same(first, service.CurrentViewModel);
        Assert.False(first.Disposed);

        service.NavigateTo<SecondPageViewModel>();

        Assert.True(first.Disposed);
        Assert.Same(second, service.CurrentViewModel);
    }

    [Fact]
    public void NavigateTo_SameReference_DoesNotRaiseChangedOrDispose()
    {
        var first = new DisposablePageViewModel("First");
        var provider = new ServiceCollection()
            .AddSingleton(first)
            .BuildServiceProvider();
        var service = new NavigationService(provider);
        var changeCount = 0;
        service.CurrentViewModelChanged += (_, _) => changeCount++;

        service.NavigateTo<DisposablePageViewModel>();
        service.NavigateTo<DisposablePageViewModel>();

        Assert.Equal(1, changeCount);
        Assert.False(first.Disposed);
    }

    private sealed class FirstPageViewModel() : PageViewModelBase("First");

    private sealed class SecondPageViewModel() : PageViewModelBase("Second");

    private sealed class DisposablePageViewModel(string title) : PageViewModelBase(title), IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }
}
