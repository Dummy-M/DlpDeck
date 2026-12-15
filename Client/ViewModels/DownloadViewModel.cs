using CommunityToolkit.Mvvm.ComponentModel;

namespace Client.ViewModels;

public partial class DownloadViewModel : ViewModelBase
{
    [ObservableProperty]
    public partial string Url { get; set; } = "";
}
