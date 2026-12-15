using System;
using System.Net.Http;
using Client.Enums;
using Client.Factories;
using Client.Interfaces;
using Client.ViewModels;
using Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Client.Helpers;

public static class ServiceCollectionExtensions
{
    public static void AddServices(this IServiceCollection collection)
    {
        collection.AddSingleton<MainWindowViewModel>();

        // One HttpClient for the whole app; the container disposes it on exit.
        // The cap: a site picks the thumbnail URL, which could point at a 2 GB file read into memory (Q3).
        // It only limits what is read whole (thumbnails, SHA2-256SUMS); the yt-dlp zip is streamed.
        collection.AddSingleton(_ => new HttpClient { MaxResponseContentBufferSize = 10 * 1024 * 1024 });
        collection.AddSingleton<YtDlpService>();
        collection.AddSingleton<YtDlpManager>();
        collection.AddSingleton<FetchService>();
        collection.AddSingleton<DownloadService>();
        collection.AddSingleton<IPageViewFactory, PageViewFactory>();

        // Singleton: a running download must survive switching to Settings and back
        collection.AddSingleton<DownloadViewModel>();
        collection.AddTransient<SettingsViewModel>();

        collection.AddSingleton<Func<PageViewsEnum, ViewModelBase>>(c => page => page switch
        {
            PageViewsEnum.Download => c.GetRequiredService<DownloadViewModel>(),
            PageViewsEnum.Settings => c.GetRequiredService<SettingsViewModel>(),
            _ => throw new InvalidOperationException($"No ViewModel registered for page {page}")
        });
    }
}
