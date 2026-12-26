using System.Globalization;
using ChefLan.Commons.Results;
using ChefLan.Domain.Stock.Entities;
using ChefLan.Infrastructure.Services.Spreadsheets;
using ChefLan.Logic.Stock.Contracts;
using ChefLan.Logic.Stock.Errors;
using ChefLan.Logic.Stock.Interfaces;
using ChefLan.Logic.Stock.Services;
using Microsoft.Extensions.Logging.Abstractions;
using MiniExcelLibs;

namespace ChefLan.Logic.Tests;

public sealed class KiotVietImportTests
{
    private static readonly string[] Header =
        ["Type of dish", " item CODE ", "Dish name", "Dish Group (3 Levels)", "Selling price"];

    private readonly FakeStock _stock = new();
    private readonly FakeReader _reader = new();

    private ProductImportService Imports => new(_reader, _stock, _stock.CategoryRepository, _stock);

    private static string[] Row(string code, string name = "Croissant", string group = "Bánh", string price = "25000.0000") =>
        ["Food", code, name, group, price];

    private void File(params string[][] rows) =>
        _reader.Sheet = new Spreadsheet(Header, rows.Select((r, i) => new SpreadsheetRow(i + 2, r)).ToList());

    private async Task<ProductImportPreview> PreviewAsync() => (await Imports.PreviewAsync([1])).Value;

    private async Task<ProductImportResult> ApplyAsync(params string[] tracked) =>
        (await Imports.ApplyAsync([1], tracked)).Value;

    private Product Product(string kiotVietCode) => _stock.Items.Single(p => p.KiotVietCode == kiotVietCode);

    private ProductCategory Category(string name) => _stock.CategoryItems.Single(c => c.Name == name);

    [Fact]
    public async Task New_rows_are_created_with_the_kiotviet_code_and_defaults()
    {
        File(Row(" sp000034 ", " Vegan panini ", "Breakfast", "172800.0000"));

        var row = (await PreviewAsync()).Rows.Single();

        Assert.Equal(
            (2, "SP000034", "Vegan panini", "Breakfast", 172800m, ProductImportAction.Create, "SP000034"),
            (row.RowNumber, row.KiotVietCode, row.Name, row.Group, row.SalePriceVnd!.Value, row.Action, row.Code));
        Assert.Null(row.ProductId);
        Assert.Empty(_stock.Items);
        Assert.Empty(_stock.CategoryItems);

        Assert.Equal(new ProductImportResult(1, 0, 0, 0, 1), await ApplyAsync());

        var product = Product("SP000034");
        Assert.Equal(
            ("SP000034", "Vegan panini", "cái", 172800m, false),
            (product.Code, product.Name, product.Unit, product.SalePriceVnd, product.TrackStock));
        Assert.Equal(Category("Breakfast").Id, product.CategoryId);
        Assert.Null(product.ShelfLifeDays);
        Assert.Null(product.ImageUrl);
    }

    [Theory]
    [InlineData("Bagel", "Bánh", "25000", "name")]
    [InlineData("Croissant", "Cake", "25000", "category")]
    [InlineData("Croissant", "", "25000", "category")]
    [InlineData("Croissant", "Bánh", "30000", "salePrice")]
    [InlineData("Bagel", "Cake", "30000", "name,category,salePrice")]
    [InlineData("Croissant", " bánh ", "25000.0000", "")]
    public async Task A_matched_product_is_compared_field_by_field(string name, string group, string price, string changes)
    {
        File(Row("A1"));
        await ApplyAsync("Bánh");
        var product = Product("A1");
        product.Code = "MINE";
        product.Unit = "hộp";
        product.ShelfLifeDays = 2;
        product.ImageUrl = "https://example.com/a.webp";

        File(Row("A1", name, group, price));
        var row = (await PreviewAsync()).Rows.Single();

        Assert.Equal(changes.Split(',', StringSplitOptions.RemoveEmptyEntries), row.Changes);
        Assert.Equal(changes.Length == 0 ? ProductImportAction.Unchanged : ProductImportAction.Update, row.Action);
        Assert.Equal((product.Id, "MINE"), (row.ProductId!.Value, row.Code));

        var result = await ApplyAsync(group);

        Assert.Equal(changes.Length == 0 ? (0, 1) : (1, 0), (result.Updated, result.Unchanged));
        Assert.Single(_stock.Items);
        Assert.Equal((name, decimal.Parse(price, CultureInfo.InvariantCulture)), (product.Name, product.SalePriceVnd));
        Assert.Equal(
            group.Trim().Length == 0 ? null : _stock.CategoryItems.Single(c => c.Name.Equals(group.Trim(), StringComparison.OrdinalIgnoreCase)).Id,
            product.CategoryId);

        // Never taken from the file (tracking follows the ticks, not the file).
        Assert.Equal(("MINE", "hộp", 2, true, "https://example.com/a.webp"),
            (product.Code, product.Unit, product.ShelfLifeDays!.Value, product.TrackStock, product.ImageUrl));
    }

    [Fact]
    public async Task Every_row_error_is_reported_and_skipped()
    {
        var longText = new string('x', 201);
        File(
            Row(" "),
            Row("BÁNH"),
            Row(new string('A', 41)),
            Row("D1"),
            Row(" d1 ", price: "nope"),
            Row("N1", name: "  "),
            Row("N2", name: longText),
            Row("G1", group: longText),
            Row("P1", price: ""),
            Row("P2", price: "abc"),
            Row("P3", price: "-1"),
            Row("P4", price: "12000.5"),
            Row("P5", price: "1000000000000"),
            Row("P6", price: "172,800"),
            Row("OK", price: "999999999999"));

        var preview = await PreviewAsync();

        Assert.Equal(
            [
                "missing_code", "invalid_code", "invalid_code", "duplicate_code", "duplicate_code", "missing_name",
                "name_too_long", "group_too_long", "invalid_price", "invalid_price", "invalid_price", "invalid_price",
                "invalid_price", "invalid_price", null,
            ],
            preview.Rows.Select(r => r.Error));
        Assert.Equal(new ProductImportCounts(1, 0, 0, 14), preview.Counts);
        Assert.All(preview.Rows.Where(r => r.Error is not null), r =>
            Assert.Equal((ProductImportAction.Error, (string?)null, (long?)null), (r.Action, r.Code, r.ProductId)));
        Assert.Equal(("Bánh", 1), (preview.Groups.Single().Name, preview.Groups.Single().RowCount));

        Assert.Equal(new ProductImportResult(1, 0, 0, 14, 1), await ApplyAsync());
        Assert.Equal("OK", _stock.Items.Single().KiotVietCode);
    }

    [Fact]
    public async Task A_taken_code_gets_a_generated_one_and_the_preview_uses_up_no_number()
    {
        _stock.Items.Add(new Product { Id = 100, Code = "SP000007", Name = "By hand" });
        _stock.Items.Add(new Product { Id = 101, Code = "SP000002", Name = "By hand too" });

        // SP000001 is claimed by a later row, SP000002 by a product: the generated code steps over both.
        File(Row("SP000007"), Row("SP000001"), Row("BM1"));

        Assert.Equal(["SP000003", "SP000001", "BM1"], (await PreviewAsync()).Rows.Select(r => r.Code));
        Assert.Equal(["SP000003", "SP000001", "BM1"], (await PreviewAsync()).Rows.Select(r => r.Code));

        await ApplyAsync();

        Assert.Equal("SP000003", Product("SP000007").Code);
        Assert.Equal("SP000001", Product("SP000001").Code);
    }

    [Fact]
    public async Task A_deleted_product_is_created_again()
    {
        File(Row("A1"));
        await ApplyAsync();
        _stock.Remove(Product("A1"));

        var preview = await PreviewAsync();

        Assert.Equal((ProductImportAction.Create, "A1"), (preview.Rows.Single().Action, preview.Rows.Single().Code));
        Assert.Empty(preview.NotInFile);
    }

    [Fact]
    public async Task Groups_keep_file_order_and_remember_their_ticks()
    {
        await new ProductCategoryService(_stock.CategoryRepository, _stock).CreateAsync(new("Cake", 4));
        await new ProductCategoryService(_stock.CategoryRepository, _stock).CreateAsync(new("Untouched", 2));
        Category("Untouched").TrackStockOnImport = true;

        File(Row("A1", group: "Bread"), Row("A2", group: "cake"), Row("A3", group: "BREAD"), Row("A4", group: ""));

        var groups = (await PreviewAsync()).Groups;

        Assert.Equal(
            [("Bread", 2, (long?)null, false), ("cake", 1, Category("Cake").Id, false)],
            groups.Select(g => (g.Name, g.RowCount, g.CategoryId, g.TrackStock)));

        var result = await ApplyAsync(" bread ", "Nothing like it");

        Assert.Equal(1, result.CategoriesCreated);
        Assert.Equal(["Cake", "Untouched", "Bread"], _stock.CategoryItems.Select(c => c.Name));
        Assert.Equal(5, Category("Bread").SortOrder);
        Assert.Equal(
            (true, false, true),
            (Category("Bread").TrackStockOnImport, Category("Cake").TrackStockOnImport, Category("Untouched").TrackStockOnImport));
        Assert.Equal(
            [true, false, true, false],
            new[] { "A1", "A2", "A3", "A4" }.Select(c => Product(c).TrackStock));
        Assert.Null(Product("A4").CategoryId);
        Assert.Equal([true, false], (await PreviewAsync()).Groups.Select(g => g.TrackStock));

        // New ticks apply to existing products too; one without a group keeps its value.
        Product("A4").TrackStock = true;

        Assert.Equal(new ProductImportResult(0, 3, 1, 0, 0), await ApplyAsync("Cake"));
        Assert.Equal(
            (false, true),
            (Category("Bread").TrackStockOnImport, Category("Cake").TrackStockOnImport));
        Assert.Equal(
            [false, true, false, true],
            new[] { "A1", "A2", "A3", "A4" }.Select(c => Product(c).TrackStock));
    }

    [Fact]
    public async Task A_tracking_only_change_counts_as_updated_and_products_not_in_the_file_keep_theirs()
    {
        File(Row("A1"), Row("A2"), Row("A3"));
        await ApplyAsync("Bánh");

        File(Row("A1"), Row("A2", name: "Bagel"));

        Assert.Equal(new ProductImportResult(0, 2, 0, 0, 0), await ApplyAsync());
        Assert.Equal(
            [false, false, true],
            new[] { "A1", "A2", "A3" }.Select(c => Product(c).TrackStock));
        Assert.Equal(new ProductImportResult(0, 0, 2, 0, 0), await ApplyAsync());
        Assert.Equal(new ProductImportResult(0, 2, 0, 0, 0), await ApplyAsync("bánh"));
        Assert.True(Product("A1").TrackStock);
    }

    [Fact]
    public async Task Preview_rows_carry_the_current_tracking_of_matched_products()
    {
        File(Row("A1"), Row("A2"));
        await ApplyAsync("Bánh");
        Product("A2").TrackStock = false;

        File(Row("A1"), Row("A2", name: "Bagel"), Row("A3"), Row("A4", price: "x"));
        var preview = await PreviewAsync();

        Assert.Equal([true, false, null, null], preview.Rows.Select(r => r.TrackStock));
        Assert.Equal(new ProductImportCounts(1, 1, 1, 1), preview.Counts);
    }

    [Fact]
    public async Task Products_missing_from_the_file_are_listed_and_left_alone()
    {
        File(Row("A1"), Row("A2"), Row("A3"));
        await ApplyAsync();
        _stock.Remove(Product("A3"));
        _stock.Items.Add(new Product { Id = 100, Code = "HAND", Name = "By hand" });

        // A row in error still counts as being in the file.
        File(Row("A1", price: "x"));
        var missing = (await PreviewAsync()).NotInFile.Single();

        Assert.Equal((Product("A2").Id, "A2", "Croissant", "A2"), (missing.ProductId, missing.Code, missing.Name, missing.KiotVietCode));

        await ApplyAsync();

        Assert.Equal(3, _stock.Items.Count);
    }

    [Fact]
    public async Task Missing_columns_are_named()
    {
        _reader.Sheet = new Spreadsheet(["Item code", "Dish name"], []);

        var error = (await Imports.PreviewAsync([1])).Error;

        Assert.Equal(("stock.import_missing_columns", ErrorType.Validation), (error.Code, error.Type));
        Assert.Equal("Missing columns: Dish Group (3 Levels), Selling price.", error.Message);
        Assert.Equal(error, (await Imports.ApplyAsync([1], [])).Error);
    }

    [Fact]
    public async Task Too_large_files_and_unreadable_ones_are_refused()
    {
        File(Enumerable.Range(1, ProductImportLimits.MaxRows).Select(i => Row($"C{i}")).ToArray());
        Assert.True((await Imports.PreviewAsync([1])).IsSuccess);

        File(Enumerable.Range(1, ProductImportLimits.MaxRows + 1).Select(i => Row($"C{i}")).ToArray());
        Assert.Equal(StockErrors.ImportTooLarge, (await Imports.PreviewAsync([1])).Error);
        Assert.Equal(StockErrors.ImportTooLarge, (await Imports.PreviewAsync(new byte[ProductImportLimits.MaxFileBytes + 1])).Error);

        var reader = new MiniExcelSpreadsheetReader(NullLogger<MiniExcelSpreadsheetReader>.Instance);
        Assert.Equal(StockErrors.ImportInvalidFile, reader.Read("Item code,Dish name"u8.ToArray(), 10).Error);
        Assert.Equal(StockErrors.ImportInvalidFile, reader.Read([], 10).Error);
    }

    [Fact]
    public void The_xlsx_reader_writes_numbers_invariantly_and_keeps_row_numbers()
    {
        var reader = new MiniExcelSpreadsheetReader(NullLogger<MiniExcelSpreadsheetReader>.Instance);
        var stream = new MemoryStream();
        stream.SaveAs(
            new[]
            {
                new Dictionary<string, object?> { ["Item code"] = "SP1", ["Selling price"] = 12000.5 },
                new Dictionary<string, object?> { ["Item code"] = null, ["Selling price"] = null },
                new Dictionary<string, object?> { ["Item code"] = 8936000000001d, ["Selling price"] = 172800 },
            });
        var culture = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("vi-VN");
            var sheet = reader.Read(stream.ToArray(), 10).Value;

            Assert.Equal(["Item code", "Selling price"], sheet.Header);
            Assert.Equal([2, 4], sheet.Rows.Select(r => r.Number));
            Assert.Equal(["SP1", "12000.5"], sheet.Rows[0].Cells);
            Assert.Equal(["8936000000001", "172800"], sheet.Rows[1].Cells);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    private sealed class FakeReader : ISpreadsheetReader
    {
        public Spreadsheet Sheet { get; set; } = new([], []);

        public Result<Spreadsheet> Read(byte[] content, int maxRows) => Sheet;
    }
}
