using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HarvestLink.Core.Services;
using HarvestLink.Desktop.Services;

namespace HarvestLink.Desktop.ViewModels;

public partial class NotificationsViewModel : ObservableObject
{
    private readonly INotificationService _notes;
    private readonly UserSession _session;

    public ObservableCollection<NotificationRow> Items { get; } = new();
    [ObservableProperty] private string _message = "";

    public NotificationsViewModel(INotificationService notes, UserSession session)
    {
        _notes = notes;
        _session = session;
        _session.Changed += () => _ = RefreshAsync();
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        Items.Clear();
        if (_session.Current is null) return;
        try
        {
            foreach (var n in await _notes.GetForUserAsync(_session.Current.Id)) Items.Add(n);
            Message = Items.Count == 0 ? "No notifications yet." : "";
        }
        catch (Exception ex) { Message = "Could not load notifications: " + ex.Message; }
    }
}
