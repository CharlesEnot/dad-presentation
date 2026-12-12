using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HarvestLink.Core.Models;
using HarvestLink.Core.Services;
using HarvestLink.Desktop.Services;

namespace HarvestLink.Desktop.ViewModels;

public partial class VerifyUsersViewModel : ObservableObject
{
    private readonly IUserService _users;
    private readonly UserSession _session;
    private readonly DispatcherTimer _refreshTimer;

    public ObservableCollection<User> OtherUsers { get; } = new();

    [ObservableProperty] private User? _selectedUser;
    [ObservableProperty] private string _selectedDetails = "Select an account to review whether they are valid to be a Grower or Buyer.";
    [ObservableProperty] private string _statusMessage = "";
    [ObservableProperty] private bool _canCurrentUserVerify;
    [ObservableProperty] private bool _canVerifySelected;
    [ObservableProperty] private bool _canUnverifySelected;

    public VerifyUsersViewModel(IUserService users, UserSession session)
    {
        _users = users;
        _session = session;
        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _refreshTimer.Tick += async (_, _) => await RefreshInternalAsync(preserveStatus: true);
    }

    public void SetAutoRefresh(bool enabled)
    {
        if (enabled)
            _refreshTimer.Start();
        else
            _refreshTimer.Stop();
    }

    [RelayCommand]
    public Task RefreshAsync() => RefreshInternalAsync(preserveStatus: false);

    private async Task RefreshInternalAsync(bool preserveStatus)
    {
        var current = _session.Current;
        CanCurrentUserVerify = current?.Role == UserRole.Verifier && current.IsVerified;

        var selectedId = SelectedUser?.Id;
        var all = await _users.GetAllAsync();

        var ordered = all
            .Where(u => u.Role != UserRole.Verifier && (current == null || u.Id != current.Id))
            .OrderBy(u => u.VerificationStatus switch
            {
                AccountVerificationStatus.Pending => 0,
                AccountVerificationStatus.Unverified => 1,
                _ => 2
            })
            .ThenBy(u => u.Role)
            .ThenBy(u => u.Name)
            .ToList();

        OtherUsers.Clear();
        foreach (var u in ordered)
            OtherUsers.Add(u);

        SelectedUser = selectedId.HasValue
            ? OtherUsers.FirstOrDefault(u => u.Id == selectedId.Value) ?? OtherUsers.FirstOrDefault()
            : OtherUsers.FirstOrDefault();

        UpdateSelectionState();

        if (!CanCurrentUserVerify)
            StatusMessage = "Only verified members can verify or unverify other Grower/Buyer accounts.";
        else if (OtherUsers.Count == 0)
            StatusMessage = "No other accounts found.";
        else if (!preserveStatus)
            StatusMessage = "";
    }

    partial void OnSelectedUserChanged(User? value) => UpdateSelectionState();

    private void UpdateSelectionState()
    {
        if (SelectedUser == null)
        {
            SelectedDetails = "Select an account to review whether they are valid to be a Grower or Buyer.";
            CanVerifySelected = false;
            CanUnverifySelected = false;
            return;
        }

        var business = string.IsNullOrWhiteSpace(SelectedUser.BusinessName) ? "(none)" : SelectedUser.BusinessName;
        var location = string.IsNullOrWhiteSpace(SelectedUser.Location) ? "(none)" : SelectedUser.Location;

        SelectedDetails =
            $"Account: {SelectedUser.Name}\n" +
            $"Requested Role: {SelectedUser.Role}\n" +
            $"Business Name: {business}\n" +
            $"Location: {location}\n" +
            $"Status: {SelectedUser.VerificationLabel}";

        CanVerifySelected = CanCurrentUserVerify && SelectedUser.VerificationStatus != AccountVerificationStatus.Verified;
        CanUnverifySelected = CanCurrentUserVerify && SelectedUser.VerificationStatus != AccountVerificationStatus.Unverified;
    }

    [RelayCommand]
    public async Task VerifySelectedAsync()
    {
        if (_session.Current == null || SelectedUser == null)
            return;

        var res = await _users.VerifyUserAsync(SelectedUser.Id, _session.Current.Id, true);
        await RefreshInternalAsync(preserveStatus: true);
        StatusMessage = res.Message;
    }

    [RelayCommand]
    public async Task UnverifySelectedAsync()
    {
        if (_session.Current == null || SelectedUser == null)
            return;

        var res = await _users.VerifyUserAsync(SelectedUser.Id, _session.Current.Id, false);
        await RefreshInternalAsync(preserveStatus: true);
        StatusMessage = res.Message;
    }
}
