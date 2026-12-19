using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Client.ViewModels;

namespace Client.Views;

public partial class DownloadView : UserControl
{
    public DownloadView()
    {
        InitializeComponent();
        // The log scrolls itself to a new line; the request must stop there, or the page scrolls down to the log on
        // every line and the progress bar leaves the view
        LogList.AddHandler(RequestBringIntoViewEvent, (_, e) => e.Handled = true);
    }

    // The ViewModel is a singleton but this view is rebuilt on every page switch, so the handler must go when the view does
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (DataContext is DownloadViewModel vm)
            vm.Log.CollectionChanged += FollowNewLines;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (DataContext is DownloadViewModel vm)
            vm.Log.CollectionChanged -= FollowNewLines;
    }

    // New lines land below the visible part, so keep the newest one in view (R8)
    private void FollowNewLines(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add)
            LogList.ScrollIntoView(e.NewStartingIndex);
    }
}
