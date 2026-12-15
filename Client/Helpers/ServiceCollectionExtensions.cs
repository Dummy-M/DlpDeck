using System;
using Client.Enums;
using Client.Factories;
using Client.Interfaces;
using Client.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Client.Helpers;

public static class ServiceCollectionExtensions
{
    public static void AddServices(this IServiceCollection collection)
    {
        collection.AddSingleton<MainWindowViewModel>();
        collection.AddSingleton<IPageViewFactory, PageViewFactory>();

        // Singleton: a running download must survive switching to Settings and back
        collection.AddSingleton<DownloadViewModel>();
        collection.AddTransient<SettingsViewModel>();

        // ValidateOnBuild can't see inside this switch: click every page once when adding one
        collection.AddSingleton<Func<PageViewsEnum, ViewModelBase>>(c => page => page switch
        {
            PageViewsEnum.Download => c.GetRequiredService<DownloadViewModel>(),
            PageViewsEnum.Settings => c.GetRequiredService<SettingsViewModel>(),
            _ => throw new InvalidOperationException($"No ViewModel registered for page {page}")
        });
    }
}
