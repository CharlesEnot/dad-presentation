using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using HarvestLink.Core.Data;
using HarvestLink.Core.Services;
using HarvestLink.Desktop.Services;
using HarvestLink.Desktop.ViewModels;
using HarvestLink.Desktop.Views;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HarvestLink.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var config = new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.json", optional: true)
                .Build();

            var provider = BuildServices(config);
            var main = provider.GetRequiredService<MainViewModel>();
            desktop.MainWindow = new MainWindow { DataContext = main };
            desktop.MainWindow.Opened += async (_, _) => await main.InitializeAsync();
        }
        base.OnFrameworkInitializationCompleted();
    }

    private static ServiceProvider BuildServices(IConfiguration config)
    {
        var raw = config["Database:Path"];
        var dbPath = Environment.ExpandEnvironmentVariables(
            string.IsNullOrWhiteSpace(raw) ? "harvestlink.db" : raw);
        var dir = Path.GetDirectoryName(Path.GetFullPath(dbPath));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var services = new ServiceCollection();
        services.AddDbContextFactory<HarvestLinkDbContext>(o => o.UseSqlite($"Data Source={dbPath}"));
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IWriteFault, NoWriteFault>();
        services.AddSingleton<DatabaseInitializer>();
        services.AddSingleton<IUserService, UserService>();
        services.AddSingleton<IListingService, ListingService>();
        services.AddSingleton<IOrderService, OrderService>();
        services.AddSingleton<INotificationService, NotificationService>();
        services.AddSingleton<IChatService, ChatService>();
        services.AddSingleton<UserSession>();
        services.AddSingleton<AuthViewModel>();
        services.AddSingleton<ListingsViewModel>();
        services.AddSingleton<OrdersViewModel>();
        services.AddSingleton<NotificationsViewModel>();
        services.AddSingleton<ChatViewModel>();
        services.AddSingleton<VerifyUsersViewModel>();
        services.AddSingleton<MainViewModel>();
        return services.BuildServiceProvider();
    }
}
