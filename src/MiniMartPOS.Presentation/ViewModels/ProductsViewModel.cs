using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;
using MiniMartPOS.Core.Services;

namespace MiniMartPOS.Presentation.ViewModels;

public sealed partial class ProductsViewModel : ObservableObject
{
    private readonly IProductService _productService;
    private readonly ICategoryService _categoryService;
    private readonly SessionContext _session;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private CategoryDto? _selectedFilterCategory;

    [ObservableProperty]
    private bool _lowStockOnly;

    [ObservableProperty]
    private ProductDto? _selectedProduct;

    [ObservableProperty]
    private int? _editingProductId;

    [ObservableProperty]
    private CategoryDto? _formCategory;

    [ObservableProperty]
    private string _formSku = string.Empty;

    [ObservableProperty]
    private string _formBarcode = string.Empty;

    [ObservableProperty]
    private string _formName = string.Empty;

    [ObservableProperty]
    private string _formUnit = "Cái";

    [ObservableProperty]
    private decimal _formCostPrice;

    [ObservableProperty]
    private decimal _formSalePrice;

    [ObservableProperty]
    private decimal _formStockQty;

    [ObservableProperty]
    private decimal _formMinStock = 5m;

    [ObservableProperty]
    private bool _formIsActive = true;

    // --- Category Manager ---
    [ObservableProperty]
    private string _newCategoryName = string.Empty;

    [ObservableProperty]
    private string _newCategoryDescription = string.Empty;

    [ObservableProperty]
    private CategoryDto? _selectedCategoryForEdit;

    [ObservableProperty]
    private bool _showCategoryManager;

    // --- Multi-Unit Conversion (ProductUnit) ---
    [ObservableProperty]
    private string _newUnitName = string.Empty;

    [ObservableProperty]
    private decimal _newUnitFactor = 24m;

    [ObservableProperty]
    private string _newUnitBarcode = string.Empty;

    [ObservableProperty]
    private decimal _newUnitSalePrice;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private string? _statusMessage;

    public bool CanEditProducts => _session.HasExecuteAccess(AppFunction.PRODUCT_CATALOG);
    public bool IsEditing => EditingProductId.HasValue;
    public bool CanEditStockQty => CanEditProducts && !IsEditing;
    public bool IsEditingCategory => SelectedCategoryForEdit is not null;
    public string FormHeading => IsEditing ? $"Chỉnh sửa sản phẩm (#{EditingProductId})" : "Thêm sản phẩm mới";

    public ObservableCollection<CategoryDto> FilterCategories { get; } = [];
    public ObservableCollection<CategoryDto> FormCategories { get; } = [];
    public ObservableCollection<ProductDto> Products { get; } = [];
    public ObservableCollection<ProductUnitDto> SelectedProductUnits { get; } = [];

    public ProductsViewModel(IProductService productService, ICategoryService categoryService, SessionContext session)
    {
        _productService = productService;
        _categoryService = categoryService;
        _session = session;
    }

    public async Task LoadAsync()
    {
        ErrorMessage = null;
        try
        {
            var cats = await _categoryService.GetAllAsync();

            var prevFilterId = SelectedFilterCategory?.Id ?? 0;
            FilterCategories.Clear();
            FilterCategories.Add(new CategoryDto(0, "Tất cả danh mục", "", 0));
            foreach (var c in cats) FilterCategories.Add(c);
            SelectedFilterCategory = FilterCategories.FirstOrDefault(c => c.Id == prevFilterId) ?? FilterCategories[0];

            var prevFormCatId = FormCategory?.Id;
            FormCategories.Clear();
            foreach (var c in cats) FormCategories.Add(c);
            FormCategory = FormCategories.FirstOrDefault(c => c.Id == prevFormCatId) ?? FormCategories.FirstOrDefault();

            await RefreshProductsAsync();
            if (SelectedProduct is null && Products.Count > 0)
            {
                SelectedProduct = Products[0];
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi tải danh mục & sản phẩm");
        }
    }

    [RelayCommand]
    public async Task RefreshProductsAsync()
    {
        ErrorMessage = null;
        try
        {
            var prevId = SelectedProduct?.Id;
            int? catId = SelectedFilterCategory is { Id: > 0 } ? SelectedFilterCategory.Id : null;
            var list = await _productService.GetProductsAsync(SearchText, catId, LowStockOnly, activeOnly: false);
            Products.Clear();
            foreach (var p in list) Products.Add(p);
            if (prevId.HasValue)
            {
                var updatedSel = Products.FirstOrDefault(p => p.Id == prevId.Value);
                if (updatedSel is not null) SelectedProduct = updatedSel;
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi tải danh sách sản phẩm");
        }
    }

    partial void OnSelectedProductChanged(ProductDto? value)
    {
        SelectedProductUnits.Clear();
        if (value is null) return;
        EditingProductId = value.Id;
        FormCategory = FormCategories.FirstOrDefault(c => c.Id == value.CategoryId);
        FormSku = value.Sku;
        FormBarcode = value.Barcode ?? string.Empty;
        FormName = value.Name;
        FormUnit = value.Unit;
        FormCostPrice = value.CostPrice;
        FormSalePrice = value.SalePrice;
        FormStockQty = value.StockQty;
        FormMinStock = value.MinStock;
        FormIsActive = value.IsActive;
        if (value.Units is not null)
        {
            foreach (var u in value.Units) SelectedProductUnits.Add(u);
        }
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(CanEditStockQty));
        OnPropertyChanged(nameof(FormHeading));
    }

    [RelayCommand]
    private void ResetForm()
    {
        SelectedProduct = null;
        EditingProductId = null;
        FormCategory = FormCategories.FirstOrDefault();
        FormSku = string.Empty;
        FormBarcode = string.Empty;
        FormName = string.Empty;
        FormUnit = "Cái";
        FormCostPrice = 0;
        FormSalePrice = 0;
        FormStockQty = 0;
        FormMinStock = 5;
        FormIsActive = true;
        SelectedProductUnits.Clear();
        ErrorMessage = null;
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(CanEditStockQty));
        OnPropertyChanged(nameof(FormHeading));
    }

    [RelayCommand]
    private async Task SaveProductAsync()
    {
        ErrorMessage = null;
        StatusMessage = null;
        if (FormCategory is null)
        {
            ErrorMessage = "Vui lòng chọn danh mục sản phẩm";
            return;
        }

        try
        {
            if (EditingProductId.HasValue)
            {
                var req = new UpdateProductRequest(
                    CategoryId: FormCategory.Id,
                    Sku: FormSku,
                    Barcode: FormBarcode,
                    ClearBarcode: string.IsNullOrWhiteSpace(FormBarcode),
                    Name: FormName,
                    Unit: FormUnit,
                    CostPrice: FormCostPrice,
                    SalePrice: FormSalePrice,
                    StockQty: null,
                    MinStock: FormMinStock,
                    IsActive: FormIsActive);
                var updated = await _productService.UpdateAsync(EditingProductId.Value, req);
                StatusMessage = $"Đã cập nhật sản phẩm {updated.Sku} - {updated.Name}";
            }
            else
            {
                var req = new CreateProductRequest(
                    CategoryId: FormCategory.Id,
                    Sku: FormSku,
                    Barcode: FormBarcode,
                    Name: FormName,
                    Unit: FormUnit,
                    CostPrice: FormCostPrice,
                    SalePrice: FormSalePrice,
                    StockQty: FormStockQty,
                    MinStock: FormMinStock,
                    IsActive: FormIsActive);
                var created = await _productService.CreateAsync(req);
                StatusMessage = $"Đã thêm sản phẩm mới {created.Sku} - {created.Name}";
                ResetForm();
            }

            await RefreshProductsAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi lưu sản phẩm");
        }
    }

    [RelayCommand]
    private async Task ToggleActiveAsync(ProductDto? product)
    {
        var target = product ?? SelectedProduct;
        if (target is null) return;
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            if (target.IsActive)
            {
                await _productService.SoftDeleteAsync(target.Id);
                StatusMessage = $"Đã ngừng kinh doanh \"{target.Name}\"";
            }
            else
            {
                await _productService.UpdateAsync(target.Id, new UpdateProductRequest(IsActive: true));
                StatusMessage = $"Đã khôi phục kinh doanh \"{target.Name}\"";
            }
            await RefreshProductsAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi đổi trạng thái sản phẩm");
        }
    }

    [RelayCommand]
    public async Task AddProductUnitAsync()
    {
        if (!EditingProductId.HasValue)
        {
            ErrorMessage = "Vui lòng chọn sản phẩm trước khi thêm đơn vị quy đổi";
            return;
        }
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            var created = await _productService.AddUnitAsync(
                EditingProductId.Value,
                new SaveProductUnitRequest(NewUnitName, NewUnitFactor, NewUnitBarcode, NewUnitSalePrice));
            NewUnitName = string.Empty;
            NewUnitBarcode = string.Empty;
            NewUnitSalePrice = 0m;
            StatusMessage = $"Đã thêm đơn vị quy đổi \"{created.UnitName}\" (x{created.ConversionFactor:0.###})";
            await RefreshProductsAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi thêm đơn vị quy đổi");
        }
    }

    [RelayCommand]
    public async Task DeleteProductUnitAsync(ProductUnitDto? unit)
    {
        if (unit is null) return;
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            await _productService.DeleteUnitAsync(unit.Id);
            StatusMessage = $"Đã xóa đơn vị quy đổi \"{unit.UnitName}\"";
            await RefreshProductsAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi xóa đơn vị quy đổi");
        }
    }

    partial void OnSelectedCategoryForEditChanged(CategoryDto? value)
    {
        if (value is not null)
        {
            NewCategoryName = value.Name;
            NewCategoryDescription = value.Description;
        }
        OnPropertyChanged(nameof(IsEditingCategory));
    }

    [RelayCommand]
    private void ToggleCategoryManager()
    {
        ShowCategoryManager = !ShowCategoryManager;
    }

    [RelayCommand]
    private void ResetCategoryForm()
    {
        SelectedCategoryForEdit = null;
        NewCategoryName = string.Empty;
        NewCategoryDescription = string.Empty;
        OnPropertyChanged(nameof(IsEditingCategory));
    }

    [RelayCommand]
    private async Task AddCategoryAsync()
    {
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            CategoryDto cat;
            if (SelectedCategoryForEdit is not null)
            {
                cat = await _categoryService.UpdateAsync(
                    SelectedCategoryForEdit.Id,
                    new SaveCategoryRequest(NewCategoryName, NewCategoryDescription));
                StatusMessage = $"Đã cập nhật danh mục \"{cat.Name}\"";
            }
            else
            {
                cat = await _categoryService.CreateAsync(NewCategoryName, NewCategoryDescription);
                StatusMessage = $"Đã thêm danh mục \"{cat.Name}\"";
            }

            ResetCategoryForm();
            await LoadAsync();
            FormCategory = FormCategories.FirstOrDefault(c => c.Id == cat.Id);
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi lưu danh mục");
        }
    }

    [RelayCommand]
    private async Task DeleteCategoryAsync(CategoryDto? category)
    {
        var target = category ?? SelectedCategoryForEdit;
        if (target is null) return;
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            await _categoryService.DeleteAsync(target.Id);
            StatusMessage = $"Đã xóa danh mục \"{target.Name}\"";
            ResetCategoryForm();
            await LoadAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = ViewModelErrorHelper.Format(ex, "Lỗi xóa danh mục");
        }
    }
}
