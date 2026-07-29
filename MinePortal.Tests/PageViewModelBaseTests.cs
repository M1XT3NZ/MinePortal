using MinePortal.ViewModels;

namespace MinePortal.Tests;

public sealed class PageViewModelBaseTests
{
    [Fact]
    public void ErrorState_CanBeReportedAndDismissed()
    {
        var viewModel = new TestPageViewModel();

        viewModel.ShowError("Something failed.");

        Assert.True(viewModel.HasError);
        Assert.Equal("Something failed.", viewModel.ErrorMessage);

        viewModel.DismissErrorCommand.Execute(null);

        Assert.False(viewModel.HasError);
        Assert.Empty(viewModel.ErrorMessage);
    }

    private sealed class TestPageViewModel() : PageViewModelBase("Test")
    {
        public void ShowError(string message) => ReportError(message);
    }
}
