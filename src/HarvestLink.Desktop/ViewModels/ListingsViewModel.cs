using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HarvestLink.Core.Models;
using HarvestLink.Core.Services;
using HarvestLink.Desktop.Services;

namespace HarvestLink.Desktop.ViewModels;

public partial class ListingsViewModel : ObservableObject
{
    private readonly IListingService _listings;
    private readonly IOrderService _orders;
    private readonly UserSession _session;

    public ObservableCollection<ListingRow> Items { get; } = new();
    public string[] Grades { get; } = Rules.Grades;
    public string[] GradeFilters { get; } = new[] { "Any grade" }.Concat(Rules.Grades).ToArray();
    public string[] PaymentTerms { get; } = Rules.PaymentTerms;

    [ObservableProperty] private bool _isGrower;
    [ObservableProperty] private bool _isBuyer;
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private ListingRow? _selectedListing;

    // Workflow 1 form (grower)
    [ObservableProperty] private string _quantityText = "";
    [ObservableProperty] private string? _selectedGrade = Rules.Grades[0];
    [ObservableProperty] private DateTime? _harvestDate = DateTime.Today.AddDays(7);
    [ObservableProperty] private string _priceText = "";

    // Browse filter (buyer)
    [ObservableProperty] private string _minKgText = "";
    [ObservableProperty] private string? _gradeFilter = "Any grade";

    // Workflow 2 order form (buyer)
    [ObservableProperty] private string _orderKgText = "";
    [ObservableProperty] private string _orderPriceText = "";
    [ObservableProperty] private DateTime? _deliveryDate = DateTime.Today.AddDays(8);
    [ObservableProperty] private string? _selectedPaymentTerms = Rules.PaymentTerms[0];
    [ObservableProperty] private string _notesText = "";

    public ListingsViewModel(IListingService listings, IOrderService orders, UserSession session)
    {
        _listings = listings;
        _orders = orders;
        _session = session;
        _session.Changed += OnSessionChanged;
    }

    private void OnSessionChanged()
    {
        IsGrower = _session.Current?.Role == UserRole.Grower;
        IsBuyer = _session.Current?.Role == UserRole.Buyer;
        Message = "";
        _ = RefreshAsync();
    }

    partial void OnSelectedListingChanged(ListingRow? value)
    {
        if (value is null || !IsBuyer) return;
        OrderPriceText = value.AskingPricePerKg.ToString("0.##", CultureInfo.InvariantCulture);
        DeliveryDate = value.HarvestDate < DateTime.Today ? DateTime.Today : value.HarvestDate;
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        var user = _session.Current;
        Items.Clear();
        if (user is null) return;
        try
        {
            IReadOnlyList<ListingRow> rows;
            if (user.Role == UserRole.Grower)
                rows = await _listings.GetByGrowerAsync(user.Id);
            else
            {
                var grade = GradeFilter is null or "Any grade" ? null : GradeFilter;
                rows = await _listings.BrowseAsync(new ListingFilter(Number(MinKgText) is var k and > 0 ? k : null, grade));
            }
            foreach (var r in rows) Items.Add(r);
            if (rows.Count == 0 && user.Role == UserRole.Buyer) Message = "No available listings match your filter.";
        }
        catch (Exception ex) { Message = "Could not load listings: " + ex.Message; }
    }

    [RelayCommand]
    private async Task CreateListingAsync()
    {
        var user = _session.Current;
        if (user is null) return;
        try
        {
            var result = await _listings.CreateAsync(new CreateListingRequest(
                user.Id, Number(QuantityText), SelectedGrade ?? "", HarvestDate ?? default, Number(PriceText)));
            Message = result.Message;
            if (result.Success)
            {
                QuantityText = "";
                PriceText = "";
                await RefreshAsync();
            }
        }
        catch (Exception ex) { Message = "Could not save the listing: " + ex.Message; }
    }

    [RelayCommand]
    private async Task CloseListingAsync()
    {
        var user = _session.Current;
        if (user is null || SelectedListing is null) { Message = "Select one of your listings first."; return; }
        try
        {
            var result = await _listings.CloseAsync(SelectedListing.Id, user.Id);
            Message = result.Message;
            await RefreshAsync();
        }
        catch (Exception ex) { Message = "Could not close the listing: " + ex.Message; }
    }

    [RelayCommand]
    private async Task PlaceOrderAsync()
    {
        var user = _session.Current;
        if (user is null) return;
        if (SelectedListing is null) { Message = "Select a listing to order from."; return; }
        try
        {
            var result = await _orders.PlaceOrderAsync(new PlaceOrderRequest(
                SelectedListing.Id, user.Id, Number(OrderKgText), Number(OrderPriceText),
                DeliveryDate ?? default, SelectedPaymentTerms ?? "", NotesText));
            Message = result.Message;
            if (result.Success)
            {
                OrderKgText = "";
                NotesText = "";
                await RefreshAsync();
            }
        }
        catch (Exception ex) { Message = "Could not send the order: " + ex.Message; }
    }

    // Returns NaN for text that is not a number so the service can reject it with a clear message.
    private static double Number(string? text) =>
        double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : double.NaN;
}
