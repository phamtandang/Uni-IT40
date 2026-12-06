using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;
using MiniMartPOS.Core.Services;

namespace MiniMartPOS.Desktop.ViewModels;

public sealed record DraftReceiptLine(int ProductId, string Sku, string ProductName, string Unit, int Quantity, decimal UnitCost)
{
    public decimal LineTotal => Quantity * UnitCost;
}

public sealed record DraftCheckLine(int ProductId, string Sku, string ProductName, string Unit, int SystemQty, int ActualQty, string Reason)
{
    public int DiffQty => ActualQty - SystemQty;
}

public sealed record DraftIssueLine(int ProductId, string Sku, string ProductName, string Unit, int Quantity, decimal UnitCost)
{
    public decimal LineTotal => Quantity * UnitCost;
}

public sealed partial class InventoryViewModel : ObservableObject
{
    private readonly IInventoryService _inventoryService;
    private readonly IProductService _productService;
    private readonly SessionContext _session;

    [ObservableProperty]
    private int _selectedTabIndex;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private string? _statusMessage;

    // --- BM03 Receipt State ---
    [ObservableProperty]
    private string _supplierName = string.Empty;

    [ObservableProperty]
    private string _receiptNote = string.Empty;

    [ObservableProperty]
    private ProductDto? _receiptSelectedProduct;

    [ObservableProperty]
    private int _receiptQty = 10;

    [ObservableProperty]
    private decimal _receiptUnitCost;

    [ObservableProperty]
    private StockReceiptDto? _selectedReceipt;

    // --- BM04 Check State ---
    [ObservableProperty]
    private string _checkNote = string.Empty;

    [ObservableProperty]
    private ProductDto? _checkSelectedProduct;

    [ObservableProperty]
    private int _checkActualQty;

    [ObservableProperty]
    private string _checkReason = string.Empty;

    [ObservableProperty]
    private StockCheckDto? _selectedCheck;

    // --- BM05 Issue State ---
    [ObservableProperty]
    private StockIssueType _selectedIssueType = StockIssueType.EXPIRED;

    [ObservableProperty]
    private string _issueNote = string.Empty;

    [ObservableProperty]
    private ProductDto? _issueSelectedProduct;

    [ObservableProperty]
    private int _issueQty = 1;

    [ObservableProperty]
    private StockIssueDto? _selectedIssue;

    public ObservableCollection<ProductDto> Products { get; } = [];

    public ObservableCollection<DraftReceiptLine> DraftReceiptLines { get; } = [];
    public ObservableCollection<StockReceiptDto> Receipts { get; } = [];

    public ObservableCollection<DraftCheckLine> DraftCheckLines { get; } = [];
    public ObservableCollection<StockCheckDto> StockChecks { get; } = [];

    public ObservableCollection<DraftIssueLine> DraftIssueLines { get; } = [];
    public ObservableCollection<StockIssueDto> StockIssues { get; } = [];

    public IReadOnlyList<StockIssueType> IssueTypes { get; } = Enum.GetValues<StockIssueType>();

    public decimal DraftReceiptTotal => DraftReceiptLines.Sum(x => x.LineTotal);
    public decimal DraftIssueTotal => DraftIssueLines.Sum(x => x.LineTotal);

    public bool CanReadReceipts => _session.HasReadAccess(AppFunction.STOCK_RECEIPT);
    public bool CanCreateReceipts => _session.HasExecuteAccess(AppFunction.STOCK_RECEIPT);
    public bool CanReadChecks => _session.HasReadAccess(AppFunction.STOCK_CHECK);
    public bool CanCreateChecks => _session.HasAccountableAccess(AppFunction.STOCK_CHECK);
    public bool CanReadIssues => _session.HasReadAccess(AppFunction.STOCK_ISSUE);
    public bool CanCreateIssues => _session.HasExecuteAccess(AppFunction.STOCK_ISSUE);

    public InventoryViewModel(IInventoryService inventoryService, IProductService productService, SessionContext session)
    {
        _inventoryService = inventoryService;
        _productService = productService;
        _session = session;
    }

    public async Task LoadAsync()
    {
        ErrorMessage = null;
        var errors = new List<string>();

        if (_session.HasReadAccess(AppFunction.PRODUCT_CATALOG))
        {
            try
            {
                var prevReceiptProdId = ReceiptSelectedProduct?.Id;
                var prevCheckProdId = CheckSelectedProduct?.Id;
                var prevIssueProdId = IssueSelectedProduct?.Id;

                var prods = await _productService.GetProductsAsync(activeOnly: true);
                Products.Clear();
                foreach (var p in prods) Products.Add(p);

                ReceiptSelectedProduct = Products.FirstOrDefault(p => p.Id == prevReceiptProdId) ?? Products.FirstOrDefault();
                CheckSelectedProduct = Products.FirstOrDefault(p => p.Id == prevCheckProdId) ?? Products.FirstOrDefault();
                IssueSelectedProduct = Products.FirstOrDefault(p => p.Id == prevIssueProdId) ?? Products.FirstOrDefault();
            }
            catch (AppException ex)
            {
                errors.Add(ex.Message);
            }
        }

        if (CanReadReceipts)
        {
            try
            {
                var receipts = await _inventoryService.GetReceiptsAsync();
                Receipts.Clear();
                foreach (var r in receipts) Receipts.Add(r);
                SelectedReceipt = Receipts.FirstOrDefault();
            }
            catch (AppException ex)
            {
                errors.Add(ex.Message);
            }
        }

        if (CanReadChecks)
        {
            try
            {
                var checks = await _inventoryService.GetStockChecksAsync();
                StockChecks.Clear();
                foreach (var c in checks) StockChecks.Add(c);
                SelectedCheck = StockChecks.FirstOrDefault();
            }
            catch (AppException ex)
            {
                errors.Add(ex.Message);
            }
        }

        if (CanReadIssues)
        {
            try
            {
                var issues = await _inventoryService.GetStockIssuesAsync();
                StockIssues.Clear();
                foreach (var i in issues) StockIssues.Add(i);
                SelectedIssue = StockIssues.FirstOrDefault();
            }
            catch (AppException ex)
            {
                errors.Add(ex.Message);
            }
        }

        if (errors.Count > 0)
        {
            ErrorMessage = string.Join(" | ", errors);
        }
    }

    partial void OnReceiptSelectedProductChanged(ProductDto? value)
    {
        if (value is not null) ReceiptUnitCost = value.CostPrice;
    }

    partial void OnCheckSelectedProductChanged(ProductDto? value)
    {
        if (value is not null) CheckActualQty = value.StockQty;
    }

    // --- BM03 Commands ---
    [RelayCommand]
    public void AddReceiptLine()
    {
        ErrorMessage = null;
        if (ReceiptSelectedProduct is null) return;
        if (ReceiptQty <= 0)
        {
            ErrorMessage = "Số lượng nhập phải > 0";
            return;
        }
        if (ReceiptUnitCost < 0)
        {
            ErrorMessage = "Đơn giá nhập phải >= 0";
            return;
        }

        DraftReceiptLines.Add(new DraftReceiptLine(
            ReceiptSelectedProduct.Id,
            ReceiptSelectedProduct.Sku,
            ReceiptSelectedProduct.Name,
            ReceiptSelectedProduct.Unit,
            ReceiptQty,
            ReceiptUnitCost));
        OnPropertyChanged(nameof(DraftReceiptTotal));
    }

    [RelayCommand]
    private void RemoveReceiptLine(DraftReceiptLine? line)
    {
        if (line is null) return;
        DraftReceiptLines.Remove(line);
        OnPropertyChanged(nameof(DraftReceiptTotal));
    }

    [RelayCommand]
    private async Task SaveReceiptAsync()
    {
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            var req = new CreateStockReceiptRequest(
                SupplierName,
                ReceiptNote,
                DraftReceiptLines.Select(l => new CreateStockReceiptItemInput(l.ProductId, l.Quantity, l.UnitCost)).ToList());

            var created = await _inventoryService.CreateReceiptAsync(req);
            DraftReceiptLines.Clear();
            SupplierName = string.Empty;
            ReceiptNote = string.Empty;
            OnPropertyChanged(nameof(DraftReceiptTotal));
            StatusMessage = $"Đã lưu phiếu nhập kho {created.ReceiptCode} và cập nhật tồn kho";
            await LoadAsync();
        }
        catch (AppException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    // --- BM04 Commands ---
    [RelayCommand]
    public void AddCheckLine()
    {
        ErrorMessage = null;
        if (CheckSelectedProduct is null) return;
        if (CheckActualQty < 0)
        {
            ErrorMessage = "Số lượng thực tế phải >= 0";
            return;
        }

        var existing = DraftCheckLines.FirstOrDefault(x => x.ProductId == CheckSelectedProduct.Id);
        if (existing is not null) DraftCheckLines.Remove(existing);

        DraftCheckLines.Add(new DraftCheckLine(
            CheckSelectedProduct.Id,
            CheckSelectedProduct.Sku,
            CheckSelectedProduct.Name,
            CheckSelectedProduct.Unit,
            CheckSelectedProduct.StockQty,
            CheckActualQty,
            CheckReason));
        CheckReason = string.Empty;
    }

    [RelayCommand]
    private void RemoveCheckLine(DraftCheckLine? line)
    {
        if (line is null) return;
        DraftCheckLines.Remove(line);
    }

    [RelayCommand]
    private async Task SaveStockCheckAsync()
    {
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            var req = new CreateStockCheckRequest(
                CheckNote,
                DraftCheckLines.Select(l => new CreateStockCheckItemInput(l.ProductId, l.ActualQty, l.Reason)).ToList());

            var created = await _inventoryService.CreateStockCheckAsync(req);
            DraftCheckLines.Clear();
            CheckNote = string.Empty;
            StatusMessage = $"Đã lưu phiếu kiểm kho {created.CheckCode} và cân bằng tồn thực tế";
            await LoadAsync();
        }
        catch (AppException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    // --- BM05 Commands ---
    [RelayCommand]
    public void AddIssueLine()
    {
        ErrorMessage = null;
        if (IssueSelectedProduct is null) return;
        if (IssueQty <= 0)
        {
            ErrorMessage = "Số lượng xuất phải > 0";
            return;
        }

        DraftIssueLines.Add(new DraftIssueLine(
            IssueSelectedProduct.Id,
            IssueSelectedProduct.Sku,
            IssueSelectedProduct.Name,
            IssueSelectedProduct.Unit,
            IssueQty,
            IssueSelectedProduct.CostPrice));
        OnPropertyChanged(nameof(DraftIssueTotal));
    }

    [RelayCommand]
    private void RemoveIssueLine(DraftIssueLine? line)
    {
        if (line is null) return;
        DraftIssueLines.Remove(line);
        OnPropertyChanged(nameof(DraftIssueTotal));
    }

    [RelayCommand]
    private async Task SaveStockIssueAsync()
    {
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            var req = new CreateStockIssueRequest(
                SelectedIssueType,
                IssueNote,
                DraftIssueLines.Select(l => new CreateStockIssueItemInput(l.ProductId, l.Quantity)).ToList());

            var created = await _inventoryService.CreateStockIssueAsync(req);
            DraftIssueLines.Clear();
            IssueNote = string.Empty;
            OnPropertyChanged(nameof(DraftIssueTotal));
            StatusMessage = $"Đã lưu phiếu xuất hàng {created.IssueCode} và trừ tồn kho";
            await LoadAsync();
        }
        catch (AppException ex)
        {
            ErrorMessage = ex.Message;
        }
    }
}
