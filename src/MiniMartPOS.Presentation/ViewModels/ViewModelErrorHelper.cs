using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniMartPOS.Core.Security;

namespace MiniMartPOS.Presentation.ViewModels;

internal static class ViewModelErrorHelper
{
    public static string Format(Exception ex, string context = "Thao tác thất bại") => ex switch
    {
        AppException appEx => appEx.Message,
        DbUpdateException dbEx => $"Lỗi cập nhật CSDL: {dbEx.InnerException?.Message ?? dbEx.Message}",
        SqliteException sqlEx => $"Lỗi SQLite ({sqlEx.SqliteErrorCode}): {sqlEx.Message}",
        _ => $"{context}: {ex.Message}"
    };
}
