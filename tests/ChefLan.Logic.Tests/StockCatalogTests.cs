using ChefLan.Commons.Results;
using ChefLan.Domain.Common;
using ChefLan.Domain.Stock.Entities;
using ChefLan.Logic.Abstractions;
using ChefLan.Logic.Stock.Contracts;
using ChefLan.Logic.Stock.Errors;
using ChefLan.Logic.Stock.Interfaces;
using ChefLan.Logic.Stock.Queries;
using ChefLan.Logic.Stock.Services;
using ChefLan.Logic.Stock.Validators;

namespace ChefLan.Logic.Tests;

public sealed class StockCatalogTests
{
    private readonly FakeStock _stock = new();

    private ProductService Products => new(_stock, _stock.CategoryRepository, _stock);

    private ProductCategoryService Categories => new(_stock.CategoryRepository, _stock);

    private ShiftService Shifts => new(_stock.ShiftRepository, _stock);

    private static ProductRequest Product(string? code = null, long? categoryId = null, string name = "Croissant") =>
        new(code, name, "cái", categoryId, 25_000, null);

    [Fact]
    public async Task Code_is_trimmed_and_upper_cased()
    {
        var created = await Products.CreateAsync(Product("  bm-01 "));

        Assert.Equal("BM-01", created.Value.Code);
    }

    [Fact]
    public async Task Empty_code_is_generated_skipping_codes_already_used()
    {
        await Products.CreateAsync(Product("sp000001"));
        await Products.CreateAsync(Product("SP000002"));

        var created = await Products.CreateAsync(Product("  "));

        Assert.Equal("SP000003", created.Value.Code);
    }

    [Fact]
    public async Task Update_with_an_empty_code_keeps_the_current_one()
    {
        var created = await Products.CreateAsync(Product());

        var updated = await Products.UpdateAsync(created.Value.Id, Product(name: "Baguette"));

        Assert.Equal(("SP000001", "Baguette"), (updated.Value.Code, updated.Value.Name));
    }

    [Fact]
    public async Task Duplicate_code_is_refused_without_using_a_number()
    {
        await Products.CreateAsync(Product("BM01"));
        var other = await Products.CreateAsync(Product("BM02"));

        Assert.Equal(StockErrors.ProductCodeTaken, (await Products.CreateAsync(Product("bm01"))).Error);
        Assert.Equal(StockErrors.ProductCodeTaken, (await Products.UpdateAsync(other.Value.Id, Product("BM01"))).Error);
        Assert.True((await Products.UpdateAsync(other.Value.Id, Product("BM02"))).IsSuccess);
        Assert.Equal("SP000001", (await Products.CreateAsync(Product())).Value.Code);
    }

    [Fact]
    public async Task Products_are_tracked_by_default_and_an_omitted_flag_is_kept()
    {
        var created = await Products.CreateAsync(Product());

        Assert.True(created.Value.TrackStock);

        var off = await Products.UpdateAsync(created.Value.Id, Product() with { TrackStock = false });
        var renamed = await Products.UpdateAsync(created.Value.Id, Product(name: "Baguette"));

        Assert.Equal((false, false), (off.Value.TrackStock, renamed.Value.TrackStock));
        Assert.True((await Products.UpdateAsync(created.Value.Id, Product() with { TrackStock = true })).Value.TrackStock);
    }

    [Fact]
    public async Task Image_url_is_trimmed_and_replaced_by_every_update()
    {
        var created = await Products.CreateAsync(Product() with { ImageUrl = "  https://example.com/a.webp " });

        Assert.Equal("https://example.com/a.webp", created.Value.ImageUrl);
        Assert.Null((await Products.UpdateAsync(created.Value.Id, Product())).Value.ImageUrl);

        await Products.UpdateAsync(created.Value.Id, Product() with { ImageUrl = "https://example.com/b.webp" });

        Assert.Null((await Products.UpdateAsync(created.Value.Id, Product() with { ImageUrl = "   " })).Value.ImageUrl);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("http://example.com/a.png", true)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("ftp://x", false)]
    [InlineData("/images/a.webp", false)]
    public void Product_image_url_must_be_http(string? url, bool valid) =>
        Assert.Equal(valid, new ProductRequestValidator().Validate(Product() with { ImageUrl = url }).IsValid);

    [Fact]
    public void Product_image_url_is_at_most_1000_characters()
    {
        const string prefix = "https://example.com/";
        var validator = new ProductRequestValidator();
        bool Valid(int length) =>
            validator.Validate(Product() with { ImageUrl = prefix + new string('a', length - prefix.Length) }).IsValid;

        Assert.True(Valid(1000));
        Assert.False(Valid(1001));
    }

    [Fact]
    public async Task List_filters_by_stock_tracking()
    {
        await Products.CreateAsync(Product("ON"));
        await Products.CreateAsync(Product("OFF") with { TrackStock = false });

        async Task<IEnumerable<string>> Codes(bool? trackStock) =>
            (await Products.ListAsync(null, null, trackStock)).Select(p => p.Code);

        Assert.Equal(["ON"], await Codes(true));
        Assert.Equal(["OFF"], await Codes(false));
        Assert.Equal(["ON", "OFF"], await Codes(null));
    }

    [Fact]
    public async Task Unknown_category_is_refused()
    {
        var result = await Products.CreateAsync(Product(categoryId: 99));

        Assert.Equal(("stock.unknown_category", ErrorType.Validation), (result.Error.Code, result.Error.Type));
        Assert.Empty(_stock.Items);
    }

    [Fact]
    public async Task Duplicate_category_name_is_refused()
    {
        await Categories.CreateAsync(new("Bánh mì", 1));
        var cakes = await Categories.CreateAsync(new("Bánh kem", 2));

        Assert.Equal(StockErrors.CategoryNameTaken, (await Categories.CreateAsync(new(" Bánh mì ", 3))).Error);
        Assert.Equal(StockErrors.CategoryNameTaken, (await Categories.UpdateAsync(cakes.Value.Id, new("Bánh mì", 2))).Error);
        Assert.True((await Categories.UpdateAsync(cakes.Value.Id, new("Bánh kem", 5))).IsSuccess);
    }

    [Fact]
    public async Task Category_in_use_cannot_be_deleted_until_its_products_are_gone()
    {
        var category = await Categories.CreateAsync(new("Bánh mì", 1));
        var product = await Products.CreateAsync(Product(categoryId: category.Value.Id));

        Assert.Equal(StockErrors.CategoryInUse, (await Categories.DeleteAsync(category.Value.Id)).Error);
        Assert.Equal(1, (await Categories.ListAsync()).Single().ProductCount);

        await Products.DeleteAsync(product.Value.Id);

        Assert.True((await Categories.DeleteAsync(category.Value.Id)).IsSuccess);
    }

    [Fact]
    public async Task Touching_shifts_are_allowed_and_overlapping_ones_are_not()
    {
        await Shifts.CreateAsync(new("Sáng", "06:00", "14:00"));
        var evening = await Shifts.CreateAsync(new("Chiều", "14:00", "22:00"));

        Assert.True(evening.IsSuccess);
        Assert.Equal(StockErrors.ShiftOverlap, (await Shifts.CreateAsync(new("Trưa", "13:59", "15:00"))).Error);
        Assert.Equal(StockErrors.ShiftOverlap, (await Shifts.CreateAsync(new("Cả ngày", "05:00", "23:00"))).Error);
        Assert.Equal(StockErrors.ShiftOverlap, (await Shifts.UpdateAsync(evening.Value.Id, new("Chiều", "13:00", "22:00"))).Error);

        // A shift does not overlap itself.
        var moved = await Shifts.UpdateAsync(evening.Value.Id, new("Chiều", "15:00", "21:00"));

        Assert.Equal(("15:00", "21:00"), (moved.Value.StartTime, moved.Value.EndTime));
    }

    [Fact]
    public async Task Duplicate_shift_name_is_refused()
    {
        await Shifts.CreateAsync(new("Sáng", "06:00", "10:00"));

        Assert.Equal(StockErrors.ShiftNameTaken, (await Shifts.CreateAsync(new("Sáng", "10:00", "14:00"))).Error);
    }

    [Fact]
    public async Task Shift_names_differing_only_in_case_are_duplicates()
    {
        await Shifts.CreateAsync(new("Ca Sáng", "06:00", "10:00"));

        Assert.Equal(StockErrors.ShiftNameTaken, (await Shifts.CreateAsync(new("CA SÁNG", "10:00", "14:00"))).Error);
    }

    [Theory]
    [InlineData("06:00", "14:00", true)]
    [InlineData("14:00", "06:00", false)]
    [InlineData("06:00", "06:00", false)]
    [InlineData("6:00", "14:00", false)]
    [InlineData("06:00", "24:00", false)]
    [InlineData("06:00:00", "14:00", false)]
    public void Shift_times_are_HH_mm_and_the_end_is_later(string start, string end, bool valid) =>
        Assert.Equal(valid, new ShiftRequestValidator().Validate(new ShiftRequest("Sáng", start, end)).IsValid);

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData(" sp.0_1-a ", true)]
    [InlineData("A B", false)]
    [InlineData("BÁNH", false)]
    [InlineData("A1234567890123456789012345678901234567890", false)]
    public void Product_code_format(string? code, bool valid) =>
        Assert.Equal(valid, new ProductRequestValidator().Validate(Product(code)).IsValid);

    [Fact]
    public void Product_fields_are_checked()
    {
        var validator = new ProductRequestValidator();

        var errors = validator
            .Validate(new ProductRequest(null, "  ", new string('x', 31), null, 1000.5m, 0))
            .Errors.Select(e => e.PropertyName).Distinct().Order().ToList();

        Assert.Equal(["Name", "SalePriceVnd", "ShelfLifeDays", "Unit"], errors);
        Assert.False(validator.Validate(Product() with { SalePriceVnd = -1 }).IsValid);
        Assert.True(validator.Validate(Product() with { SalePriceVnd = 0, ShelfLifeDays = 3 }).IsValid);
    }
}

/// <summary>The stock ports in memory; ids are assigned on save and removed rows disappear, as with the soft-delete filter.</summary>
internal sealed class FakeStock : IProductRepository, IUnitOfWork
{
    private readonly List<AuditableSoftDeletableEntity> _added = [];
    private long _nextId = 1;
    private long _codeNumber;

    public FakeStock()
    {
        CategoryRepository = new FakeCategories(this);
        ShiftRepository = new FakeShifts(this);
    }

    public List<Product> Items { get; } = [];

    public List<Product> DeletedItems { get; } = [];

    public List<ProductCategory> CategoryItems { get; } = [];

    public List<Shift> ShiftItems { get; } = [];

    public IProductCategoryRepository CategoryRepository { get; }

    public IShiftRepository ShiftRepository { get; }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        foreach (var entity in _added)
        {
            entity.Id = _nextId++;
        }

        var saved = _added.Count;
        _added.Clear();

        return Task.FromResult(saved);
    }

    public Task<Result<T>> InTransactionAsync<T>(Func<Task<Result<T>>> work, CancellationToken cancellationToken = default) =>
        work();

    public Task<IReadOnlyList<Product>> ListAsync(string? search, long? categoryId, bool? trackStock, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Product>>(
            trackStock is null ? Items : Items.AsQueryable().WithTrackStock(trackStock.Value).ToList());

    public Task<Product?> GetByIdAsync(long id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(p => p.Id == id));

    public Task<bool> CodeExistsAsync(string code, long? exceptId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.Any(p => p.Code == code && p.Id != exceptId));

    public Task<long> NextCodeNumberAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(++_codeNumber);

    public Task<long> PeekNextCodeNumberAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(_codeNumber + 1);

    public Task<IReadOnlyList<string>> ListCodesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<string>>(Items.Select(p => p.Code).ToList());

    public Task<IReadOnlyList<Product>> ListWithKiotVietCodeAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Product>>(Items.Where(p => p.KiotVietCode is not null).ToList());

    public Task<IReadOnlyList<string>> GetUnitsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<string>>(Items.Select(p => p.Unit).Distinct().ToList());

    public void Add(Product product)
    {
        Items.Add(product);
        _added.Add(product);
    }

    public void Remove(Product product)
    {
        Items.Remove(product);
        product.IsDeleted = true;
        DeletedItems.Add(product);
    }

    public Task<IReadOnlyList<Product>> GetByIdsIncludingDeletedAsync(
        IReadOnlyCollection<long> ids,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Product>>(Items.Concat(DeletedItems).Where(p => ids.Contains(p.Id)).ToList());

    private sealed class FakeCategories(FakeStock stock) : IProductCategoryRepository
    {
        public Task<IReadOnlyList<ProductCategory>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ProductCategory>>(stock.CategoryItems);

        public Task<IReadOnlyList<ProductCategory>> ListForUpdateAsync(CancellationToken cancellationToken = default) =>
            ListAsync(cancellationToken);

        public Task<ProductCategory?> GetByIdAsync(long id, CancellationToken cancellationToken = default) =>
            Task.FromResult(stock.CategoryItems.FirstOrDefault(c => c.Id == id));

        public Task<bool> NameExistsAsync(string name, long? exceptId, CancellationToken cancellationToken = default) =>
            Task.FromResult(stock.CategoryItems.Any(c => c.Name == name && c.Id != exceptId));

        public Task<IReadOnlyDictionary<long, int>> CountProductsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<long, int>>(stock.Items
                .Where(p => p.CategoryId is not null)
                .GroupBy(p => p.CategoryId!.Value)
                .ToDictionary(g => g.Key, g => g.Count()));

        public void Add(ProductCategory category)
        {
            stock.CategoryItems.Add(category);
            stock._added.Add(category);
        }

        public void Remove(ProductCategory category) => stock.CategoryItems.Remove(category);
    }

    private sealed class FakeShifts(FakeStock stock) : IShiftRepository
    {
        public Task<IReadOnlyList<Shift>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Shift>>(stock.ShiftItems.OrderBy(s => s.StartTime).ToList());

        public Task<Shift?> GetByIdAsync(long id, CancellationToken cancellationToken = default) =>
            Task.FromResult(stock.ShiftItems.FirstOrDefault(s => s.Id == id));

        public void Add(Shift shift)
        {
            stock.ShiftItems.Add(shift);
            stock._added.Add(shift);
        }

        public void Remove(Shift shift) => stock.ShiftItems.Remove(shift);
    }
}
