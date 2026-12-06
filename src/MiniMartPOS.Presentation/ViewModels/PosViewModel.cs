using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;
using MiniMartPOS.Core.Services;

namespace MiniMartPOS.Presentation.ViewModels;

public sealed record PosUnitOption(
    int? ProductUnitId,
    string UnitName,
    decimal ConversionFactor,
    decimal UnitSalePrice)
{
    public string DisplayLabel => ProductUnitId.HasValue
        ? $"{UnitName} (x{ConversionFactor:0.###})"
        : $"{UnitName} (Lẻ)";
}

public sealed partial class PosCartItemViewModel : ObservableObject
{
    public ProductDto Product { get; }
    public IReadOnlyList<PosUnitOption> UnitOptions { get; }

    [ObservableProperty]
    private PosUnitOption _selectedUnit;

    [ObservableProperty]
    private decimal _quantity;

    public string UnitName => SelectedUnit.UnitName;
    public decimal ConversionFactor => SelectedUnit.ConversionFactor;
    public decimal UnitPrice => SelectedUnit.UnitSalePrice;
    public decimal BaseUnitsRequired => Math.Round(Quantity * ConversionFactor, 3, MidpointRounding.AwayFromZero);
    public decimal LineTotal => Math.Round(UnitPrice * Quantity, 0, MidpointRounding.AwayFromZero);
    public bool HasMultipleUnits => UnitOptions.Count > 1;

    public event Action? ItemChanged;

    public PosCartItemViewModel(ProductDto product, decimal quantity = 1m, ProductUnitDto? matchedUnit = null)
    {
        Product = product;
        var options = new List<PosUnitOption>
        {
            new(null, product.Unit, 1m, product.SalePrice)
        };
        if (product.Units is not null)
        {
            foreach (var u in product.Units)
            {
                options.Add(new PosUnitOption(u.Id, u.UnitName, u.ConversionFactor, u.UnitSalePrice));
            }
        }
        UnitOptions = options;
        _selectedUnit = matchedUnit is not null
            ? options.FirstOrDefault(o => o.ProductUnitId == matchedUnit.Id) ?? options[0]
            : options[0];
        _quantity = Math.Round(quantity, 3, MidpointRounding.AwayFromZero);
    }

    partial void OnQuantityChanged(decimal value)
    {
        OnPropertyChanged(nameof(BaseUnitsRequired));
        OnPropertyChanged(nameof(LineTotal));
        ItemChanged?.Invoke();
    }

    partial void OnSelectedUnitChanged(PosUnitOption value)
    {
        OnPropertyChanged(nameof(UnitName));
        OnPropertyChanged(nameof(ConversionFactor));
        OnPropertyChanged(nameof(UnitPrice));
        OnPropertyChanged(nameof(BaseUnitsRequired));
        OnPropertyChanged(nameof(LineTotal));
        ItemChanged?.Invoke();
    }
}

public sealed partial class PosViewModel : ObservableObject
{
    private readonly IProductService _productService;
    private readonly ICategoryService _categoryService;
    private readonly ICustomerService _customerService;
    private readonly IOrderService _orderService;
    private readonly IStoreSettingsService _storeSettingsService;
    private readonly SessionContext _session;

    private List<ProductDto> _allProducts = [];
    private bool _isClampingPoints;
    public StoreInfo CurrentStoreInfo { get; private set; } = StoreConfig.Default;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private int? _selectedCategoryId;

    [ObservableProperty]
    private CustomerDto? _selectedCustomer;

    [ObservableProperty]
    private string _newCustomerName = string.Empty;

    [ObservableProperty]
    private string _newCustomerPhone = string.Empty;

    [ObservableProperty]
    private bool _showNewCustomerForm;

    [ObservableProperty]
    private decimal _discountAmount;

    [ObservableProperty]
    private int _pointsToRedeem;

    [ObservableProperty]
    private PaymentMethod _selectedPaymentMethod = PaymentMethod.CASH;

    [ObservableProperty]
    private decimal _amountPaid;

    [ObservableProperty]
    private string _note = string.Empty;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private string? _statusMessage;

    [ObservableProperty]
    private bool _isBusy;

    public ObservableCollection<CategoryDto> Categories { get; } = [];
    public ObservableCollection<ProductDto> FilteredProducts { get; } = [];
    public ObservableCollection<PosCartItemViewModel> CartItems { get; } = [];
    public ObservableCollection<CustomerDto> Customers { get; } = [];

    public decimal Subtotal => CartItems.Sum(x => x.LineTotal);
    public decimal PointsDiscountAmount => Math.Max(0, PointsToRedeem) * OrderService.PointRedeemValueVnd;
    public int MaxRedeemablePoints
    {
        get
        {
            if (SelectedCustomer is null || SelectedCustomer.Points <= 0) return 0;
            var maxBySubtotal = (int)Math.Floor(Math.Max(0m, Subtotal - DiscountAmount) / OrderService.PointRedeemValueVnd);
            return Math.Max(0, Math.Min(SelectedCustomer.Points, maxBySubtotal));
        }
    }
    public decimal TotalAmount => Math.Max(0m, Subtotal - DiscountAmount - PointsDiscountAmount);
    public decimal ChangeAmount => SelectedPaymentMethod == PaymentMethod.CASH
        ? Math.Max(0m, AmountPaid - TotalAmount)
        : 0m;

    public bool HasSelectedCustomer => SelectedCustomer is not null;
    public bool IsCashPayment => SelectedPaymentMethod == PaymentMethod.CASH;
    public bool IsTransferPayment => SelectedPaymentMethod == PaymentMethod.TRANSFER;
    public bool IsMomoPayment => SelectedPaymentMethod == PaymentMethod.MOMO;
    public bool IsCardPayment => SelectedPaymentMethod == PaymentMethod.CARD;
    public decimal CartTotalQuantity => Math.Round(CartItems.Sum(x => x.Quantity), 3, MidpointRounding.AwayFromZero);
    public bool CanReadCustomers => _session.HasReadAccess(AppFunction.CUSTOMER_LOYALTY);
    public bool CanCreateCustomers => _session.HasExecuteAccess(AppFunction.CUSTOMER_LOYALTY);

    public event Action<CreateOrderResult>? OrderCreated;

    public PosViewModel(
        IProductService productService,
        ICategoryService categoryService,
        ICustomerService customerService,
        IOrderService orderService,
        IStoreSettingsService storeSettingsService,
        SessionContext session)
    {
        _productService = productService;
        _categoryService = categoryService;
        _customerService = customerService;
        _orderService = orderService;
        _storeSettingsService = storeSettingsService;
        _session = session;
    }

    public async Task LoadAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            try
            {
                var settings = await _storeSettingsService.GetAsync();
                CurrentStoreInfo = settings.ToStoreInfo();
            }
            catch (AppException)
            {
                CurrentStoreInfo = StoreConfig.Default;
            }

            if (_session.HasReadAccess(AppFunction.PRODUCT_CATALOG))
            {
                var cats = await _categoryService.GetAllAsync();
                Categories.Clear();
                Categories.Add(new CategoryDto(0, "Tất cả", "", 0));
                foreach (var c in cats) Categories.Add(c);

                _allProducts = (await _productService.GetProductsAsync(activeOnly: true)).ToList();
                ApplyFilter();
            }

            if (CanReadCustomers)
            {
                try
                {
                    var custs = await _customerService.GetCustomersAsync();
                    Customers.Clear();
                    foreach (var cu in custs) Customers.Add(cu);
                }
                catch (AppException)
                {
                    // Customer lookup is optional when POS user lacks CUSTOMER_LOYALTY
                }
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi tải dữ liệu POS");
        }
        finally
        {
            IsBusy = false;
        }
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();
    partial void OnSelectedCategoryIdChanged(int? value) => ApplyFilter();
    partial void OnDiscountAmountChanged(decimal value) => NotifyTotals();
    partial void OnPointsToRedeemChanged(int value) => NotifyTotals();
    partial void OnAmountPaidChanged(decimal value) => NotifyTotals();

    partial void OnSelectedCustomerChanged(CustomerDto? value)
    {
        if (value is null)
        {
            PointsToRedeem = 0;
        }
        else if (PointsToRedeem > value.Points)
        {
            PointsToRedeem = value.Points;
        }
        OnPropertyChanged(nameof(HasSelectedCustomer));
        NotifyTotals();
    }

    partial void OnSelectedPaymentMethodChanged(PaymentMethod value)
    {
        if (value != PaymentMethod.CASH)
        {
            AmountPaid = TotalAmount;
        }
        OnPropertyChanged(nameof(IsCashPayment));
        OnPropertyChanged(nameof(IsTransferPayment));
        OnPropertyChanged(nameof(IsMomoPayment));
        OnPropertyChanged(nameof(IsCardPayment));
        NotifyTotals();
    }

    private void ApplyFilter()
    {
        var term = SearchText.Trim();
        var filtered = _allProducts.Where(p =>
        {
            var matchCat = !SelectedCategoryId.HasValue || SelectedCategoryId.Value == 0 || p.CategoryId == SelectedCategoryId.Value;
            if (!matchCat) return false;
            if (string.IsNullOrEmpty(term)) return true;
            return p.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                   p.Sku.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                   (!string.IsNullOrEmpty(p.Barcode) && p.Barcode.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                   (p.Units is not null && p.Units.Any(u => !string.IsNullOrEmpty(u.UnitBarcode) && u.UnitBarcode.Contains(term, StringComparison.OrdinalIgnoreCase)));
        });

        FilteredProducts.Clear();
        foreach (var p in filtered)
        {
            FilteredProducts.Add(p);
        }
    }

    [RelayCommand]
    private void SelectCategory(int categoryId)
    {
        SelectedCategoryId = categoryId == 0 ? null : categoryId;
    }

    [RelayCommand]
    public async Task ScanBarcodeOrSearchAsync()
    {
        ErrorMessage = null;
        var code = SearchText.Trim();
        if (string.IsNullOrEmpty(code)) return;

        try
        {
            var scan = await _productService.FindByBarcodeWithUnitAsync(code);
            AddProductWithUnitToCart(scan.Product, scan.MatchedUnit);
            SearchText = string.Empty;
        }
        catch (AppException)
        {
            if (FilteredProducts.Count > 0)
            {
                AddToCart(FilteredProducts[0]);
                SearchText = string.Empty;
            }
            else
            {
                ErrorMessage = $"Không tìm thấy sản phẩm với mã \"{code}\"";
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi quét mã sản phẩm");
        }
    }

    [RelayCommand]
    public void AddToCart(ProductDto? product)
    {
        if (product is null) return;
        AddProductWithUnitToCart(product, null);
    }

    public void AddProductWithUnitToCart(ProductDto product, ProductUnitDto? matchedUnit)
    {
        ErrorMessage = null;
        StatusMessage = null;

        if (product.StockQty <= 0m)
        {
            ErrorMessage = $"Sản phẩm \"{product.Name}\" đã hết hàng trong kho";
            return;
        }

        var unitId = matchedUnit?.Id;
        var factor = matchedUnit?.ConversionFactor ?? 1m;
        var currentBaseInCart = CartItems.Where(c => c.Product.Id == product.Id).Sum(c => c.BaseUnitsRequired);

        if (currentBaseInCart + factor > product.StockQty)
        {
            ErrorMessage = $"Sản phẩm \"{product.Name}\" chỉ còn {product.StockQty:0.###} {product.Unit}";
            return;
        }

        var existing = CartItems.FirstOrDefault(c => c.Product.Id == product.Id && c.SelectedUnit.ProductUnitId == unitId);
        if (existing is not null)
        {
            existing.Quantity += 1m;
        }
        else
        {
            var itemVm = new PosCartItemViewModel(product, 1m, matchedUnit);
            itemVm.ItemChanged += NotifyTotals;
            CartItems.Add(itemVm);
        }

        if (SelectedPaymentMethod == PaymentMethod.CASH && AmountPaid < TotalAmount)
        {
            AmountPaid = TotalAmount;
        }
        NotifyTotals();
    }

    [RelayCommand]
    private void IncreaseQty(PosCartItemViewModel? item)
    {
        if (item is null) return;
        ErrorMessage = null;
        var totalBase = CartItems.Where(c => c.Product.Id == item.Product.Id).Sum(c => c.BaseUnitsRequired);
        if (totalBase + item.ConversionFactor > item.Product.StockQty)
        {
            ErrorMessage = $"Sản phẩm \"{item.Product.Name}\" chỉ còn {item.Product.StockQty:0.###} {item.Product.Unit}";
            return;
        }
        item.Quantity = Math.Round(item.Quantity + 1m, 3, MidpointRounding.AwayFromZero);
        NotifyTotals();
    }

    [RelayCommand]
    private void DecreaseQty(PosCartItemViewModel? item)
    {
        if (item is null) return;
        ErrorMessage = null;
        if (item.Quantity <= 1m)
        {
            item.ItemChanged -= NotifyTotals;
            CartItems.Remove(item);
        }
        else
        {
            item.Quantity = Math.Round(item.Quantity - 1m, 3, MidpointRounding.AwayFromZero);
        }
        NotifyTotals();
    }

    [RelayCommand]
    private void RemoveFromCart(PosCartItemViewModel? item)
    {
        if (item is null) return;
        item.ItemChanged -= NotifyTotals;
        CartItems.Remove(item);
        NotifyTotals();
    }

    [RelayCommand]
    public void ClearCart()
    {
        foreach (var item in CartItems) item.ItemChanged -= NotifyTotals;
        CartItems.Clear();
        DiscountAmount = 0;
        PointsToRedeem = 0;
        AmountPaid = 0;
        Note = string.Empty;
        SelectedCustomer = null;
        ErrorMessage = null;
        NotifyTotals();
    }

    [RelayCommand]
    private void UseMaxPoints()
    {
        PointsToRedeem = MaxRedeemablePoints;
    }

    [RelayCommand]
    private void SetPaymentMethod(string methodName)
    {
        if (Enum.TryParse<PaymentMethod>(methodName, out var method))
        {
            SelectedPaymentMethod = method;
        }
    }

    [RelayCommand]
    private void SetExactCash()
    {
        SelectedPaymentMethod = PaymentMethod.CASH;
        AmountPaid = TotalAmount;
        NotifyTotals();
    }

    [RelayCommand]
    private void AddQuickCash(string amountStr)
    {
        if (decimal.TryParse(amountStr, NumberStyles.Number, CultureInfo.InvariantCulture, out var denom))
        {
            SelectedPaymentMethod = PaymentMethod.CASH;
            AmountPaid = denom;
            NotifyTotals();
        }
    }

    [RelayCommand]
    private void ToggleNewCustomerForm()
    {
        ShowNewCustomerForm = !ShowNewCustomerForm;
    }

    [RelayCommand]
    private async Task CreateCustomerAsync()
    {
        ErrorMessage = null;
        try
        {
            var created = await _customerService.CreateAsync(NewCustomerName, NewCustomerPhone);
            Customers.Insert(0, created);
            SelectedCustomer = created;
            NewCustomerName = string.Empty;
            NewCustomerPhone = string.Empty;
            ShowNewCustomerForm = false;
            StatusMessage = $"Đã thêm khách hàng {created.Name}";
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi tạo khách hàng");
        }
    }

    [RelayCommand]
    public async Task CheckoutAsync()
    {
        ErrorMessage = null;
        StatusMessage = null;

        if (CartItems.Count == 0)
        {
            ErrorMessage = "Giỏ hàng đang trống, vui lòng chọn sản phẩm";
            return;
        }

        IsBusy = true;
        try
        {
            var req = new CreateOrderRequest(
                CustomerId: SelectedCustomer?.Id,
                DiscountAmount: DiscountAmount,
                PaymentMethod: SelectedPaymentMethod,
                AmountPaid: SelectedPaymentMethod == PaymentMethod.CASH ? AmountPaid : TotalAmount,
                Note: Note,
                Items: CartItems.Select(c => new CreateOrderItemInput(c.Product.Id, c.Quantity, c.SelectedUnit.ProductUnitId)).ToList(),
                PointsToRedeem: PointsToRedeem);

            var result = await _orderService.CreateOrderAsync(req);

            ClearCart();
            await LoadAsync();
            StatusMessage = $"Thanh toán thành công hóa đơn {result.Order.OrderCode}";
            OrderCreated?.Invoke(result);
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi thanh toán");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void NotifyTotals()
    {
        if (!_isClampingPoints)
        {
            var clamped = Math.Clamp(PointsToRedeem, 0, MaxRedeemablePoints);
            if (clamped != PointsToRedeem)
            {
                _isClampingPoints = true;
                try
                {
                    PointsToRedeem = clamped;
                }
                finally
                {
                    _isClampingPoints = false;
                }
            }
        }

        OnPropertyChanged(nameof(Subtotal));
        OnPropertyChanged(nameof(PointsDiscountAmount));
        OnPropertyChanged(nameof(MaxRedeemablePoints));
        OnPropertyChanged(nameof(TotalAmount));
        OnPropertyChanged(nameof(ChangeAmount));
        OnPropertyChanged(nameof(CartTotalQuantity));
    }
}
