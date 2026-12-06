using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;
using MiniMartPOS.Core.Services;

namespace MiniMartPOS.Desktop.ViewModels;

public sealed partial class PosCartItemViewModel : ObservableObject
{
    public ProductDto Product { get; }

    [ObservableProperty]
    private int _quantity;

    public decimal LineTotal => Product.SalePrice * Quantity;

    public PosCartItemViewModel(ProductDto product, int quantity = 1)
    {
        Product = product;
        _quantity = quantity;
    }

    partial void OnQuantityChanged(int value)
    {
        OnPropertyChanged(nameof(LineTotal));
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
    public decimal TotalAmount => Math.Max(0m, Subtotal - DiscountAmount);
    public decimal ChangeAmount => SelectedPaymentMethod == PaymentMethod.CASH
        ? Math.Max(0m, AmountPaid - TotalAmount)
        : 0m;

    public bool IsCashPayment => SelectedPaymentMethod == PaymentMethod.CASH;
    public bool IsTransferPayment => SelectedPaymentMethod == PaymentMethod.TRANSFER;
    public bool IsMomoPayment => SelectedPaymentMethod == PaymentMethod.MOMO;
    public bool IsCardPayment => SelectedPaymentMethod == PaymentMethod.CARD;
    public int CartTotalQuantity => CartItems.Sum(x => x.Quantity);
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
        catch (AppException ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();
    partial void OnSelectedCategoryIdChanged(int? value) => ApplyFilter();
    partial void OnDiscountAmountChanged(decimal value) => NotifyTotals();
    partial void OnAmountPaidChanged(decimal value) => NotifyTotals();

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
                   (!string.IsNullOrEmpty(p.Barcode) && p.Barcode.Contains(term, StringComparison.OrdinalIgnoreCase));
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
    private async Task ScanBarcodeOrSearchAsync()
    {
        ErrorMessage = null;
        var code = SearchText.Trim();
        if (string.IsNullOrEmpty(code)) return;

        try
        {
            var exact = await _productService.FindByBarcodeOrSkuAsync(code);
            AddToCart(exact);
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
    }

    [RelayCommand]
    public void AddToCart(ProductDto? product)
    {
        if (product is null) return;
        ErrorMessage = null;
        StatusMessage = null;

        if (product.StockQty <= 0)
        {
            ErrorMessage = $"Sản phẩm \"{product.Name}\" đã hết hàng trong kho";
            return;
        }

        var existing = CartItems.FirstOrDefault(c => c.Product.Id == product.Id);
        if (existing is not null)
        {
            if (existing.Quantity + 1 > product.StockQty)
            {
                ErrorMessage = $"Sản phẩm \"{product.Name}\" chỉ còn {product.StockQty} {product.Unit}";
                return;
            }
            existing.Quantity++;
        }
        else
        {
            CartItems.Add(new PosCartItemViewModel(product, 1));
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
        if (item.Quantity + 1 > item.Product.StockQty)
        {
            ErrorMessage = $"Sản phẩm \"{item.Product.Name}\" chỉ còn {item.Product.StockQty} {item.Product.Unit}";
            return;
        }
        item.Quantity++;
        NotifyTotals();
    }

    [RelayCommand]
    private void DecreaseQty(PosCartItemViewModel? item)
    {
        if (item is null) return;
        ErrorMessage = null;
        if (item.Quantity <= 1)
        {
            CartItems.Remove(item);
        }
        else
        {
            item.Quantity--;
        }
        NotifyTotals();
    }

    [RelayCommand]
    private void RemoveFromCart(PosCartItemViewModel? item)
    {
        if (item is null) return;
        CartItems.Remove(item);
        NotifyTotals();
    }

    [RelayCommand]
    private void ClearCart()
    {
        CartItems.Clear();
        DiscountAmount = 0;
        AmountPaid = 0;
        Note = string.Empty;
        SelectedCustomer = null;
        ErrorMessage = null;
        NotifyTotals();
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
        if (decimal.TryParse(amountStr, out var denom))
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
        catch (AppException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    [RelayCommand]
    private async Task CheckoutAsync()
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
                Items: CartItems.Select(c => new CreateOrderItemInput(c.Product.Id, c.Quantity)).ToList());

            var result = await _orderService.CreateOrderAsync(req);

            ClearCart();
            await LoadAsync();
            StatusMessage = $"Thanh toán thành công hóa đơn {result.Order.OrderCode}";
            OrderCreated?.Invoke(result);
        }
        catch (AppException ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void NotifyTotals()
    {
        OnPropertyChanged(nameof(Subtotal));
        OnPropertyChanged(nameof(TotalAmount));
        OnPropertyChanged(nameof(ChangeAmount));
        OnPropertyChanged(nameof(CartTotalQuantity));
    }
}
