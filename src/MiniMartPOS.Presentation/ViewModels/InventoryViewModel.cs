using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Export;
using MiniMartPOS.Core.Security;
using MiniMartPOS.Core.Services;

namespace MiniMartPOS.Presentation.ViewModels;

public sealed record DraftPoLine(int ProductId, string Sku, string ProductName, string Unit, decimal OrderedQty, decimal EstimatedUnitCost)
{
    public decimal LineTotal => Math.Round(OrderedQty * EstimatedUnitCost, 0, MidpointRounding.AwayFromZero);
}

public sealed record DraftReceiptLine(
    int ProductId,
    string Sku,
    string ProductName,
    string Unit,
    decimal Quantity,
    decimal UnitCost,
    string? BatchCode = null,
    DateTime? ExpiryDate = null)
{
    public decimal LineTotal => Math.Round(Quantity * UnitCost, 0, MidpointRounding.AwayFromZero);
    public string ExpiryDisplay => ExpiryDate.HasValue ? ExpiryDate.Value.ToString("yyyy-MM-dd") : "—";
}

public sealed record DraftCheckLine(int ProductId, string Sku, string ProductName, string Unit, decimal SystemQty, decimal ActualQty, string Reason)
{
    public decimal DiffQty => Math.Round(ActualQty - SystemQty, 3, MidpointRounding.AwayFromZero);
}

public sealed record DraftIssueLine(int ProductId, string Sku, string ProductName, string Unit, decimal Quantity, decimal UnitCost, string Reason = "")
{
    public decimal LineTotal => Math.Round(Quantity * UnitCost, 0, MidpointRounding.AwayFromZero);
}

public sealed partial class InventoryViewModel : ObservableObject
{
    private readonly IInventoryService _inventoryService;
    private readonly IProductService _productService;
    private readonly ISupplierService _supplierService;
    private readonly IStoreSettingsService _storeSettingsService;
    private readonly SessionContext _session;

    private StoreInfo _storeInfo = StoreConfig.Default;

    [ObservableProperty]
    private int _selectedTabIndex;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private string? _statusMessage;

    // --- BM02 Purchase Order State ---
    [ObservableProperty]
    private SupplierDto? _poSelectedSupplier;

    [ObservableProperty]
    private string _poSupplierName = string.Empty;

    [ObservableProperty]
    private string _poExpectedDate = string.Empty;

    [ObservableProperty]
    private string _poNote = string.Empty;

    [ObservableProperty]
    private ProductDto? _poSelectedProduct;

    [ObservableProperty]
    private decimal _poQty = 20m;

    [ObservableProperty]
    private decimal _poEstimatedCost;

    [ObservableProperty]
    private PurchaseOrderDto? _selectedPurchaseOrder;

    // --- BM03 Receipt State ---
    [ObservableProperty]
    private PurchaseOrderDto? _selectedReceiptPo;

    [ObservableProperty]
    private SupplierDto? _receiptSelectedSupplier;

    [ObservableProperty]
    private string _supplierName = string.Empty;

    [ObservableProperty]
    private string _receiptNote = string.Empty;

    [ObservableProperty]
    private ProductDto? _receiptSelectedProduct;

    [ObservableProperty]
    private decimal _receiptQty = 10m;

    [ObservableProperty]
    private decimal _receiptUnitCost;

    [ObservableProperty]
    private string _receiptBatchCode = string.Empty;

    [ObservableProperty]
    private string _receiptExpiryDateText = string.Empty;

    [ObservableProperty]
    private StockReceiptDto? _selectedReceipt;

    // --- BM04 Check State ---
    [ObservableProperty]
    private string _checkNote = string.Empty;

    [ObservableProperty]
    private ProductDto? _checkSelectedProduct;

    [ObservableProperty]
    private decimal _checkActualQty;

    [ObservableProperty]
    private string _checkReason = string.Empty;

    [ObservableProperty]
    private StockCheckDto? _selectedCheck;

    // --- BM05 Issue State ---
    [ObservableProperty]
    private StockIssueType _selectedIssueType = StockIssueType.EXPIRED;

    [ObservableProperty]
    private SupplierDto? _issueSelectedSupplier;

    [ObservableProperty]
    private string _issueSupplierName = string.Empty;

    [ObservableProperty]
    private string _issueNote = string.Empty;

    [ObservableProperty]
    private ProductDto? _issueSelectedProduct;

    [ObservableProperty]
    private decimal _issueQty = 1m;

    [ObservableProperty]
    private string _issueLineReason = string.Empty;

    [ObservableProperty]
    private StockIssueDto? _selectedIssue;

    // --- FEFO Expiring Batches ---
    [ObservableProperty]
    private int _expiringWithinDays = 30;

    public ObservableCollection<ProductDto> Products { get; } = [];
    public ObservableCollection<SupplierDto> Suppliers { get; } = [];
    public ObservableCollection<ProductBatchDto> ExpiringBatches { get; } = [];

    public ObservableCollection<DraftPoLine> DraftPoLines { get; } = [];
    public ObservableCollection<PurchaseOrderDto> PurchaseOrders { get; } = [];
    public ObservableCollection<PurchaseOrderDto> ApprovedPurchaseOrders { get; } = [];

    public ObservableCollection<DraftReceiptLine> DraftReceiptLines { get; } = [];
    public ObservableCollection<StockReceiptDto> Receipts { get; } = [];

    public ObservableCollection<DraftCheckLine> DraftCheckLines { get; } = [];
    public ObservableCollection<StockCheckDto> StockChecks { get; } = [];

    public ObservableCollection<DraftIssueLine> DraftIssueLines { get; } = [];
    public ObservableCollection<StockIssueDto> StockIssues { get; } = [];

    public IReadOnlyList<StockIssueType> IssueTypes { get; } = Enum.GetValues<StockIssueType>();

    public decimal DraftPoTotal => DraftPoLines.Sum(x => x.LineTotal);
    public decimal DraftReceiptTotal => DraftReceiptLines.Sum(x => x.LineTotal);
    public decimal DraftIssueTotal => DraftIssueLines.Sum(x => x.LineTotal);
    public int ExpiringCount => ExpiringBatches.Count;
    public bool HasExpiringBatches => ExpiringBatches.Count > 0;

    public bool CanReadReceipts => _session.HasReadAccess(AppFunction.STOCK_RECEIPT);
    public bool CanCreateReceipts => _session.HasExecuteAccess(AppFunction.STOCK_RECEIPT);
    public bool CanApprovePo => _session.HasAccountableAccess(AppFunction.STOCK_RECEIPT);
    public bool CanReadChecks => _session.HasReadAccess(AppFunction.STOCK_CHECK);
    public bool CanCreateChecks => _session.HasAccountableAccess(AppFunction.STOCK_CHECK);
    public bool CanReadIssues => _session.HasReadAccess(AppFunction.STOCK_ISSUE);
    public bool CanCreateIssues => _session.HasExecuteAccess(AppFunction.STOCK_ISSUE);

    public bool CanApproveSelectedPo => CanApprovePo && SelectedPurchaseOrder?.Status == PurchaseOrderStatus.DRAFT;
    public bool CanCancelSelectedPo => CanApprovePo && SelectedPurchaseOrder is { Status: PurchaseOrderStatus.DRAFT or PurchaseOrderStatus.APPROVED };

    public InventoryViewModel(
        IInventoryService inventoryService,
        IProductService productService,
        ISupplierService supplierService,
        IStoreSettingsService storeSettingsService,
        SessionContext session)
    {
        _inventoryService = inventoryService;
        _productService = productService;
        _supplierService = supplierService;
        _storeSettingsService = storeSettingsService;
        _session = session;
    }

    public async Task LoadAsync()
    {
        ErrorMessage = null;
        var errors = new List<string>();

        try
        {
            _storeInfo = (await _storeSettingsService.GetAsync()).ToStoreInfo();
        }
        catch (Exception)
        {
            _storeInfo = StoreConfig.Default;
        }

        if (_session.HasReadAccess(AppFunction.PRODUCT_CATALOG))
        {
            try
            {
                var prevPoProdId = PoSelectedProduct?.Id;
                var prevReceiptProdId = ReceiptSelectedProduct?.Id;
                var prevCheckProdId = CheckSelectedProduct?.Id;
                var prevIssueProdId = IssueSelectedProduct?.Id;

                var prods = await _productService.GetProductsAsync(activeOnly: true);
                Products.Clear();
                foreach (var p in prods) Products.Add(p);

                PoSelectedProduct = Products.FirstOrDefault(p => p.Id == prevPoProdId) ?? Products.FirstOrDefault();
                ReceiptSelectedProduct = Products.FirstOrDefault(p => p.Id == prevReceiptProdId) ?? Products.FirstOrDefault();
                CheckSelectedProduct = Products.FirstOrDefault(p => p.Id == prevCheckProdId) ?? Products.FirstOrDefault();
                IssueSelectedProduct = Products.FirstOrDefault(p => p.Id == prevIssueProdId) ?? Products.FirstOrDefault();
            }
            catch (Exception ex)
            {
                errors.Add(ViewModelErrorHelper.Format(ex));
            }
        }

        if (CanReadReceipts)
        {
            try
            {
                var sups = await _supplierService.GetAllAsync(activeOnly: true);
                Suppliers.Clear();
                foreach (var s in sups) Suppliers.Add(s);

                var prevPoId = SelectedPurchaseOrder?.Id;
                var pos = await _inventoryService.GetPurchaseOrdersAsync();
                PurchaseOrders.Clear();
                ApprovedPurchaseOrders.Clear();
                foreach (var po in pos)
                {
                    PurchaseOrders.Add(po);
                    if (po.Status == PurchaseOrderStatus.APPROVED)
                    {
                        ApprovedPurchaseOrders.Add(po);
                    }
                }
                SelectedPurchaseOrder = PurchaseOrders.FirstOrDefault(x => x.Id == prevPoId) ?? PurchaseOrders.FirstOrDefault();

                var receipts = await _inventoryService.GetReceiptsAsync();
                Receipts.Clear();
                foreach (var r in receipts) Receipts.Add(r);
                SelectedReceipt = Receipts.FirstOrDefault();
            }
            catch (Exception ex)
            {
                errors.Add(ViewModelErrorHelper.Format(ex));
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
            catch (Exception ex)
            {
                errors.Add(ViewModelErrorHelper.Format(ex));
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
            catch (Exception ex)
            {
                errors.Add(ViewModelErrorHelper.Format(ex));
            }
        }

        await RefreshExpiringBatchesAsync();

        if (errors.Count > 0)
        {
            ErrorMessage = string.Join(" | ", errors);
        }
    }

    [RelayCommand]
    public async Task RefreshExpiringBatchesAsync()
    {
        try
        {
            var batches = await _inventoryService.GetExpiringBatchesAsync(ExpiringWithinDays);
            ExpiringBatches.Clear();
            foreach (var b in batches) ExpiringBatches.Add(b);
            OnPropertyChanged(nameof(ExpiringCount));
            OnPropertyChanged(nameof(HasExpiringBatches));
        }
        catch (Exception)
        {
            ExpiringBatches.Clear();
            OnPropertyChanged(nameof(ExpiringCount));
            OnPropertyChanged(nameof(HasExpiringBatches));
        }
    }

    partial void OnPoSelectedSupplierChanged(SupplierDto? value)
    {
        if (value is not null) PoSupplierName = value.Name;
    }

    partial void OnReceiptSelectedSupplierChanged(SupplierDto? value)
    {
        if (value is not null) SupplierName = value.Name;
    }

    partial void OnIssueSelectedSupplierChanged(SupplierDto? value)
    {
        if (value is not null) IssueSupplierName = value.Name;
    }

    partial void OnPoSelectedProductChanged(ProductDto? value)
    {
        if (value is not null) PoEstimatedCost = value.CostPrice;
    }

    partial void OnSelectedPurchaseOrderChanged(PurchaseOrderDto? value)
    {
        OnPropertyChanged(nameof(CanApproveSelectedPo));
        OnPropertyChanged(nameof(CanCancelSelectedPo));
    }

    partial void OnSelectedReceiptPoChanged(PurchaseOrderDto? value)
    {
        if (value is null) return;
        SupplierName = value.SupplierName;
        ReceiptSelectedSupplier = Suppliers.FirstOrDefault(s => s.Id == value.SupplierId);
        ReceiptNote = $"Nhập theo đơn đặt {value.OrderCode}";
        DraftReceiptLines.Clear();
        foreach (var item in value.Items)
        {
            DraftReceiptLines.Add(new DraftReceiptLine(
                item.ProductId,
                item.Sku,
                item.ProductName,
                item.Unit,
                item.OrderedQty,
                item.EstimatedUnitCost));
        }
        OnPropertyChanged(nameof(DraftReceiptTotal));
    }

    partial void OnReceiptSelectedProductChanged(ProductDto? value)
    {
        if (value is not null) ReceiptUnitCost = value.CostPrice;
    }

    partial void OnCheckSelectedProductChanged(ProductDto? value)
    {
        if (value is not null) CheckActualQty = value.StockQty;
    }

    // --- BM02 Commands ---
    [RelayCommand]
    public void LoadLowStockIntoPo()
    {
        ErrorMessage = null;
        var lowStock = Products.Where(p => p.StockQty <= p.MinStock).ToList();
        if (lowStock.Count == 0)
        {
            StatusMessage = "Hiện không có mặt hàng nào dưới định mức tồn tối thiểu.";
            return;
        }

        DraftPoLines.Clear();
        foreach (var p in lowStock)
        {
            var suggestedQty = Math.Max(10m, (p.MinStock * 2m) - p.StockQty);
            DraftPoLines.Add(new DraftPoLine(p.Id, p.Sku, p.Name, p.Unit, suggestedQty, p.CostPrice));
        }
        OnPropertyChanged(nameof(DraftPoTotal));
        StatusMessage = $"Đã nạp {lowStock.Count} mặt hàng sắp hết vào Đơn đặt nhập (BM02).";
    }

    [RelayCommand]
    public void AddPoLine()
    {
        ErrorMessage = null;
        if (PoSelectedProduct is null) return;
        if (PoQty <= 0m)
        {
            ErrorMessage = "Số lượng đặt phải > 0";
            return;
        }
        if (PoEstimatedCost < 0m)
        {
            ErrorMessage = "Đơn giá dự kiến phải >= 0";
            return;
        }

        DraftPoLines.Add(new DraftPoLine(
            PoSelectedProduct.Id,
            PoSelectedProduct.Sku,
            PoSelectedProduct.Name,
            PoSelectedProduct.Unit,
            PoQty,
            PoEstimatedCost));
        OnPropertyChanged(nameof(DraftPoTotal));
    }

    [RelayCommand]
    private void RemovePoLine(DraftPoLine? line)
    {
        if (line is null) return;
        DraftPoLines.Remove(line);
        OnPropertyChanged(nameof(DraftPoTotal));
    }

    [RelayCommand]
    private async Task SavePoAsync()
    {
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            var req = new CreatePurchaseOrderRequest(
                PoSupplierName,
                string.IsNullOrWhiteSpace(PoExpectedDate) ? null : PoExpectedDate.Trim(),
                PoNote,
                DraftPoLines.Select(l => new CreatePurchaseOrderItemInput(l.ProductId, l.OrderedQty, l.EstimatedUnitCost)).ToList(),
                SupplierId: PoSelectedSupplier?.Id);

            var created = await _inventoryService.CreatePurchaseOrderAsync(req);
            DraftPoLines.Clear();
            PoSelectedSupplier = null;
            PoSupplierName = string.Empty;
            PoExpectedDate = string.Empty;
            PoNote = string.Empty;
            OnPropertyChanged(nameof(DraftPoTotal));
            StatusMessage = $"Đã lập Đơn đặt nhập hàng {created.OrderCode} (Trạng thái: Nháp)";
            await LoadAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi lập Đơn đặt BM02");
        }
    }

    [RelayCommand]
    private async Task ApprovePoAsync()
    {
        if (SelectedPurchaseOrder is null) return;
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            var updated = await _inventoryService.UpdatePurchaseOrderStatusAsync(SelectedPurchaseOrder.Id, PurchaseOrderStatus.APPROVED);
            StatusMessage = $"Đã duyệt Đơn đặt {updated.OrderCode} (APPROVED)";
            await LoadAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi duyệt Đơn đặt");
        }
    }

    [RelayCommand]
    private async Task CancelPoAsync()
    {
        if (SelectedPurchaseOrder is null) return;
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            var updated = await _inventoryService.UpdatePurchaseOrderStatusAsync(SelectedPurchaseOrder.Id, PurchaseOrderStatus.CANCELLED);
            StatusMessage = $"Đã hủy Đơn đặt {updated.OrderCode}";
            await LoadAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi hủy Đơn đặt");
        }
    }

    [RelayCommand]
    private void ExportPoHtml()
    {
        if (SelectedPurchaseOrder is null) return;
        var html = DocumentExportHelper.ExportPurchaseOrderHtml(SelectedPurchaseOrder, _storeInfo);
        SaveExportedHtml("BM02", SelectedPurchaseOrder.OrderCode, html);
    }

    // --- BM03 Commands ---
    [RelayCommand]
    private void ClearReceiptPoSelection()
    {
        SelectedReceiptPo = null;
    }

    [RelayCommand]
    public void AddReceiptLine()
    {
        ErrorMessage = null;
        if (ReceiptSelectedProduct is null) return;
        if (ReceiptQty <= 0m)
        {
            ErrorMessage = "Số lượng nhập phải > 0";
            return;
        }
        if (ReceiptUnitCost < 0m)
        {
            ErrorMessage = "Đơn giá nhập phải >= 0";
            return;
        }

        DateTime? parsedExpiry = null;
        var cleanExpiry = ReceiptExpiryDateText?.Trim();
        if (!string.IsNullOrEmpty(cleanExpiry))
        {
            if (!DateTime.TryParseExact(cleanExpiry, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            {
                ErrorMessage = "Hạn sử dụng (HSD) phải có định dạng yyyy-MM-dd (VD: 2027-06-30)";
                return;
            }
            parsedExpiry = dt;
        }

        var cleanBatch = string.IsNullOrWhiteSpace(ReceiptBatchCode) ? null : ReceiptBatchCode.Trim();
        DraftReceiptLines.Add(new DraftReceiptLine(
            ReceiptSelectedProduct.Id,
            ReceiptSelectedProduct.Sku,
            ReceiptSelectedProduct.Name,
            ReceiptSelectedProduct.Unit,
            ReceiptQty,
            ReceiptUnitCost,
            cleanBatch,
            parsedExpiry));
        ReceiptBatchCode = string.Empty;
        ReceiptExpiryDateText = string.Empty;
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
                DraftReceiptLines.Select(l => new CreateStockReceiptItemInput(
                    l.ProductId, l.Quantity, l.UnitCost, l.BatchCode, l.ExpiryDate)).ToList(),
                PurchaseOrderId: SelectedReceiptPo?.Id,
                SupplierId: ReceiptSelectedSupplier?.Id);

            var created = await _inventoryService.CreateReceiptAsync(req);
            DraftReceiptLines.Clear();
            SelectedReceiptPo = null;
            ReceiptSelectedSupplier = null;
            SupplierName = string.Empty;
            ReceiptNote = string.Empty;
            OnPropertyChanged(nameof(DraftReceiptTotal));
            StatusMessage = $"Đã lưu phiếu nhập kho {created.ReceiptCode}, tạo lô FEFO và cập nhật giá vốn bình quân";
            await LoadAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi lưu phiếu nhập BM03");
        }
    }

    [RelayCommand]
    private void ExportReceiptHtml()
    {
        if (SelectedReceipt is null) return;
        var html = DocumentExportHelper.ExportStockReceiptHtml(SelectedReceipt, _storeInfo);
        SaveExportedHtml("BM03", SelectedReceipt.ReceiptCode, html);
    }

    // --- BM04 Commands ---
    [RelayCommand]
    public void AddCheckLine()
    {
        ErrorMessage = null;
        if (CheckSelectedProduct is null) return;
        if (CheckActualQty < 0m)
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
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi lưu phiếu kiểm kho BM04");
        }
    }

    [RelayCommand]
    private void ExportCheckHtml()
    {
        if (SelectedCheck is null) return;
        var html = DocumentExportHelper.ExportStockCheckHtml(SelectedCheck, _storeInfo);
        SaveExportedHtml("BM04", SelectedCheck.CheckCode, html);
    }

    // --- BM05 Commands ---
    [RelayCommand]
    public void AddIssueLine()
    {
        ErrorMessage = null;
        if (IssueSelectedProduct is null) return;
        if (IssueQty <= 0m)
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
            IssueSelectedProduct.CostPrice,
            IssueLineReason.Trim()));
        IssueLineReason = string.Empty;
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
                DraftIssueLines.Select(l => new CreateStockIssueItemInput(l.ProductId, l.Quantity, string.IsNullOrWhiteSpace(l.Reason) ? null : l.Reason)).ToList(),
                SupplierName: string.IsNullOrWhiteSpace(IssueSupplierName) ? null : IssueSupplierName.Trim(),
                SupplierId: IssueSelectedSupplier?.Id);

            var created = await _inventoryService.CreateStockIssueAsync(req);
            DraftIssueLines.Clear();
            IssueSelectedSupplier = null;
            IssueSupplierName = string.Empty;
            IssueNote = string.Empty;
            OnPropertyChanged(nameof(DraftIssueTotal));
            StatusMessage = $"Đã lưu phiếu xuất hàng {created.IssueCode} và trừ kho theo FEFO";
            await LoadAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi lưu phiếu xuất BM05");
        }
    }

    [RelayCommand]
    private void ExportIssueHtml()
    {
        if (SelectedIssue is null) return;
        var html = DocumentExportHelper.ExportStockIssueHtml(SelectedIssue, _storeInfo);
        SaveExportedHtml("BM05", SelectedIssue.IssueCode, html);
    }

    private void SaveExportedHtml(string formCode, string docCode, string html)
    {
        ErrorMessage = null;
        try
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "exports");
            Directory.CreateDirectory(dir);
            var outPath = Path.Combine(dir, $"{formCode}_{docCode}.html");
            File.WriteAllText(outPath, html, Encoding.UTF8);
            StatusMessage = $"Đã xuất chứng từ {formCode} ({docCode}) sẵn sàng in: {outPath}";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Lỗi xuất chứng từ {formCode}: {ex.Message}";
        }
    }
}
