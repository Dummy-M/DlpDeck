using Client.Enums;
using Client.Interfaces;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Client.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    private readonly IPageViewFactory _pageViewFactory;

    [ObservableProperty]
    public partial ViewModelBase CurrentView { get; set; }

    public MainWindowViewModel(IPageViewFactory pageViewFactory)
    {
        _pageViewFactory = pageViewFactory;
        CurrentView = _pageViewFactory.LoadPageViewModel(PageViewsEnum.Download);
    }

    [RelayCommand]
    private void GoToDownload() => CurrentView = _pageViewFactory.LoadPageViewModel(PageViewsEnum.Download);

    [RelayCommand]
    private void GoToSettings() => CurrentView = _pageViewFactory.LoadPageViewModel(PageViewsEnum.Settings);
}
