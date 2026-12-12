using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HarvestLink.Core.Models;
using HarvestLink.Core.Services;
using HarvestLink.Desktop.Services;

namespace HarvestLink.Desktop.ViewModels;

public partial class OrdersViewModel : ObservableObject
{
    private readonly IOrderService _orders;
    private readonly UserSession _session;

    public ObservableCollection<OrderRow> Items { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Details), nameof(CanAccept), nameof(CanDecline), nameof(CanCounter), nameof(CanCancel), nameof(CanDeliver))]
    private OrderRow? _selectedOrder;

    [ObservableProperty] private string _message = "";
    [ObservableProperty] private string _counterKgText = "";
    [ObservableProperty] private string _counterPriceText = "";

    public string Details => SelectedOrder?.Details ?? "Select an order to see its terms.";

    private int Uid => _session.Current?.Id ?? 0;
    public bool CanAccept => SelectedOrder is { } o &&
        ((o.GrowerId == Uid && o.Status == OrderStatus.Pending) || (o.BuyerId == Uid && o.Status == OrderStatus.Countered));
    public bool CanDecline => CanAccept;
    public bool CanCounter => SelectedOrder is { } o && o.GrowerId == Uid && o.Status == OrderStatus.Pending;
    public bool CanCancel => SelectedOrder is { } o && o.BuyerId == Uid && o.Status == OrderStatus.Pending;
    public bool CanDeliver => SelectedOrder is { } o && o.GrowerId == Uid && o.Status == OrderStatus.Agreed;

    public OrdersViewModel(IOrderService orders, UserSession session)
    {
        _orders = orders;
        _session = session;
        _session.Changed += () => { Message = ""; _ = RefreshAsync(); };
    }

    partial void OnSelectedOrderChanged(OrderRow? value)
    {
        if (value is null) return;
        CounterKgText = value.AgreedKg.ToString("0.##", CultureInfo.InvariantCulture);
        CounterPriceText = value.AgreedPricePerKg.ToString("0.##", CultureInfo.InvariantCulture);
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        var keep = SelectedOrder?.Id;
        Items.Clear();
        if (_session.Current is null) return;
        try
        {
            foreach (var o in await _orders.GetForUserAsync(Uid)) Items.Add(o);
            SelectedOrder = Items.FirstOrDefault(o => o.Id == keep);
            OnPropertyChanged(nameof(CanAccept));
        }
        catch (Exception ex) { Message = "Could not load orders: " + ex.Message; }
    }

    [RelayCommand] private Task AcceptAsync() => Act(id => _orders.AcceptAsync(id, Uid));
    [RelayCommand] private Task DeclineAsync() => Act(id => _orders.DeclineAsync(id, Uid));
    [RelayCommand] private Task CancelAsync() => Act(id => _orders.CancelAsync(id, Uid));
    [RelayCommand] private Task DeliveredAsync() => Act(id => _orders.MarkDeliveredAsync(id, Uid));

    [RelayCommand]
    private Task CounterAsync() => Act(id => _orders.CounterOfferAsync(id, Uid, Parse(CounterKgText), Parse(CounterPriceText)));

    private async Task Act(Func<int, Task<OperationResult>> action)
    {
        if (SelectedOrder is null) { Message = "Select an order first."; return; }
        try
        {
            var result = await action(SelectedOrder.Id);
            Message = result.Message;
            await RefreshAsync();
        }
        catch (Exception ex) { Message = "The action failed: " + ex.Message; }
    }

    private static double Parse(string? t) =>
        double.TryParse(t?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : double.NaN;
}
