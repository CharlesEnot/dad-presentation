using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HarvestLink.Core.Models;
using HarvestLink.Core.Services;
using HarvestLink.Desktop.Services;

namespace HarvestLink.Desktop.ViewModels;

public partial class ChatViewModel : ObservableObject
{
    private readonly IChatService _chatService;
    private readonly UserSession _session;

    public ObservableCollection<User> ChatPartners { get; } = new();
    public ObservableCollection<ChatMessageDisplay> Messages { get; } = new();

    [ObservableProperty] private User? _selectedPartner;
    [ObservableProperty] private string _messageText = "";
    [ObservableProperty] private string _statusMessage = "Select a contact to start chatting";
    [ObservableProperty] private bool _isLoading;

    public ChatViewModel(IChatService chatService, UserSession session)
    {
        _chatService = chatService;
        _session = session;
    }

    public async Task RefreshAsync()
    {
        try
        {
            IsLoading = true;
            var partners = await _chatService.GetChatPartnersAsync(_session.Current?.Id ?? 0);
            ChatPartners.Clear();
            foreach (var partner in partners)
                ChatPartners.Add(partner);

            if (ChatPartners.Count == 0)
                StatusMessage = "No conversations yet. Start by messaging someone!";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error loading contacts: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    partial void OnSelectedPartnerChanged(User? value)
    {
        MessageText = "";
        Messages.Clear();
        if (value != null)
            _ = LoadConversationAsync();
    }

    private async Task LoadConversationAsync()
    {
        try
        {
            if (SelectedPartner == null || _session.Current == null)
                return;

            var messages = await _chatService.GetConversationAsync(_session.Current.Id, SelectedPartner.Id);
            Messages.Clear();
            foreach (var msg in messages)
                Messages.Add(new ChatMessageDisplay(msg.SenderName, msg.Message, msg.CreatedAt, msg.SenderName == _session.Current.DisplayName));

            StatusMessage = $"Chatting with {SelectedPartner.DisplayName}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error loading conversation: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task SendMessageAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(MessageText) || SelectedPartner == null || _session.Current == null)
                return;

            await _chatService.SendMessageAsync(_session.Current.Id, SelectedPartner.Id, MessageText.Trim());
            Messages.Add(new ChatMessageDisplay(_session.Current.DisplayName, MessageText, DateTime.Now, true));
            MessageText = "";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error sending message: {ex.Message}";
        }
    }
}

public record ChatMessageDisplay(string SenderName, string Message, DateTime CreatedAt, bool IsFromCurrentUser);

