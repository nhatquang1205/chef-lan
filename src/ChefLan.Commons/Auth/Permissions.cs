namespace ChefLan.Commons.Auth;

public sealed record PermissionDefinition(string Code, string Name, string Group, int Sort);

/// <summary>
/// The function permissions staff can hold. Defined here, written to identity.permissions by migration.
/// A code is never renamed or reused once shipped; each one is also the name of its authorization policy.
/// </summary>
public static class Permissions
{
    public const string StaffManage = "staff.manage";
    public const string CoursesManage = "courses.manage";
    public const string CoursesViewAll = "courses.view_all";
    public const string CustomersManage = "customers.manage";
    public const string OrdersManage = "orders.manage";
    public const string StockCatalogManage = "stock.catalog.manage";
    public const string StockProductionWrite = "stock.production.write";
    public const string StockShiftOperate = "stock.shift.operate";
    public const string StockReportsRead = "stock.reports.read";

    public static readonly IReadOnlyList<PermissionDefinition> All =
    [
        new(StaffManage, "Quản lý nhân viên và phân quyền", "Nhân viên", 10),
        new(CoursesManage, "Quản lý khoá học", "Khoá học", 20),
        new(CoursesViewAll, "Xem tất cả khoá học trên website", "Khoá học", 30),
        new(CustomersManage, "Quản lý khách hàng và ghi danh", "Khách hàng", 40),
        new(OrdersManage, "Quản lý đơn hàng và thanh toán", "Đơn hàng", 50),
        new(StockCatalogManage, "Quản lý sản phẩm và ca làm", "Tồn kho", 60),
        new(StockProductionWrite, "Nhập mẻ bánh", "Tồn kho", 70),
        new(StockShiftOperate, "Duyệt mẻ, chốt ca và bàn giao", "Tồn kho", 80),
        new(StockReportsRead, "Xem báo cáo tồn kho", "Tồn kho", 90),
    ];
}
