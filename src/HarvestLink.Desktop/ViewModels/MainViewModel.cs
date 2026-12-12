using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HarvestLink.Core.Data;
using HarvestLink.Core.Models;
using HarvestLink.Core.Services;
using HarvestLink.Desktop.Services;

namespace HarvestLink.Desktop.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly DatabaseInitializer _db;
    private readonly IUserService _users;
    private readonly UserSession _session;

    public ListingsViewModel Listings { get; }
    public OrdersViewModel Orders { get; }
    public NotificationsViewModel Notifications { get; }
    public ChatViewModel Chat { get; }
    public VerifyUsersViewModel VerifyUsers { get; }
    public AuthViewModel Auth { get; }

    public ObservableCollection<User> Users { get; } = new();

    [ObservableProperty] private User? _selectedUser;
    [ObservableProperty] private int _selectedTab;
    [ObservableProperty] private string _statusMessage = "Starting...";
    [ObservableProperty] private bool _isReady;
    [ObservableProperty] private bool _isAuthenticated;
    [ObservableProperty] private User? _currentUser;
    [ObservableProperty] private bool _isCurrentUserVerified;
    [ObservableProperty] private bool _isVerifier;

    public MainViewModel(DatabaseInitializer db, IUserService users, UserSession session,
        ListingsViewModel listings, OrdersViewModel orders, NotificationsViewModel notifications,
        ChatViewModel chat, VerifyUsersViewModel verifyUsers, AuthViewModel auth)
    {
        _db = db;
        _users = users;
        _session = session;
        Listings = listings;
        Orders = orders;
        Notifications = notifications;
        Chat = chat;
        VerifyUsers = verifyUsers;
        Auth = auth;
        Auth.AuthenticationSucceeded += OnAuthenticationSucceeded;
    }

    public async Task InitializeAsync()
    {
        try
        {
            await _db.InitializeAsync();
            IsReady = true;
            StatusMessage = "Welcome to HarvestLink";
        }
        catch (Exception ex)
        {
            IsReady = false;
            var msg = "The database could not be opened: " + ex.Message +
                      " Check Database:Path in appsettings.json.";
            StatusMessage = msg;
            Auth.ErrorMessage = msg;
        }
    }

    private void OnAuthenticationSucceeded(object? sender, AuthSuccessEventArgs e)
    {
        CurrentUser = e.User;
        IsCurrentUserVerified = e.User?.IsVerified ?? false;
        IsVerifier = e.User?.Role == UserRole.Verifier;
        IsAuthenticated = true;
        StatusMessage = $"Welcome, {CurrentUser?.DisplayName}!";
        SelectedTab = IsVerifier ? 4 : 0;
        VerifyUsers.SetAutoRefresh(IsVerifier);
        _ = RefreshAllDataAsync();
    }

    [RelayCommand]
    public void Logout()
    {
        VerifyUsers.SetAutoRefresh(false);
        IsAuthenticated = false;
        CurrentUser = null;
        IsCurrentUserVerified = false;
        IsVerifier = false;
        SelectedUser = null;
        _session.Set(null);
        StatusMessage = "Logged out successfully";
    }

    private async Task RefreshAllDataAsync()
    {
        try
        {
            await Listings.RefreshAsync();
            await Orders.RefreshAsync();
            await Notifications.RefreshAsync();
            await Chat.RefreshAsync();
            await VerifyUsers.RefreshAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error refreshing data: {ex.Message}";
        }
    }

    partial void OnSelectedUserChanged(User? value) => _session.Set(value);

    partial void OnSelectedTabChanged(int value)
    {
        VerifyUsers.SetAutoRefresh(IsAuthenticated && value == 4);
        // Refresh the tab being opened so data written by another workflow is visible.
        _ = value switch
        {
            0 => Listings.RefreshAsync(),
            1 => Orders.RefreshAsync(),
            2 => Notifications.RefreshAsync(),
            3 => Chat.RefreshAsync(),
            4 => VerifyUsers.RefreshAsync(),
            _ => Task.CompletedTask
        };
    }
}
