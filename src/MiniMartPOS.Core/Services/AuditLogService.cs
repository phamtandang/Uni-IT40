using Microsoft.EntityFrameworkCore;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.Data;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;

namespace MiniMartPOS.Core.Services;

public interface IAuditLogService
{
    Task LogAsync(string action, string entityType, string entityId, string details);

    Task<IReadOnlyList<AuditLogDto>> GetLogsAsync(
        string? action = null,
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int page = 1,
        int pageSize = 50);
}

internal static class AuditLogWriter
{
    public static void AddEntry(
        MiniMartDbContext db,
        SessionContext session,
        string action,
        string entityType,
        string entityId,
        string details)
    {
        var user = session.CurrentUser;
        db.AuditLogs.Add(new AuditLog
        {
            UserId = user?.Id,
            Username = user?.Username ?? "system",
            Action = action.Trim().ToUpperInvariant(),
            EntityType = entityType.Trim(),
            EntityId = entityId.Trim(),
            Details = (details ?? string.Empty).Trim(),
            CreatedAt = VietnamClock.NowTimestamp
        });
    }
}

public sealed class AuditLogService : IAuditLogService
{
    private readonly IDbContextFactory<MiniMartDbContext> _dbFactory;
    private readonly SessionContext _session;

    public AuditLogService(IDbContextFactory<MiniMartDbContext> dbFactory, SessionContext session)
    {
        _dbFactory = dbFactory;
        _session = session;
    }

    public async Task LogAsync(string action, string entityType, string entityId, string details)
    {
        _session.RequireAuthenticated();
        if (string.IsNullOrWhiteSpace(action))
        {
            throw AppException.BadRequest("Mã hành động kiểm toán không được để trống");
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        AuditLogWriter.AddEntry(db, _session, action, entityType, entityId, details);
        await db.SaveChangesAsync().ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AuditLogDto>> GetLogsAsync(
        string? action = null,
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int page = 1,
        int pageSize = 50)
    {
        _session.RequireRead(AppFunction.USER_RACI_ADMIN);
        if (fromDate.HasValue && toDate.HasValue && fromDate.Value.Date > toDate.Value.Date)
        {
            throw AppException.BadRequest("Ngày bắt đầu không được lớn hơn ngày kết thúc");
        }

        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 1, 200);

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var query = db.AuditLogs.AsNoTracking().AsQueryable();

        var cleanAction = action?.Trim();
        if (!string.IsNullOrEmpty(cleanAction) && !string.Equals(cleanAction, "ALL", StringComparison.OrdinalIgnoreCase))
        {
            var upper = cleanAction.ToUpperInvariant();
            query = query.Where(a => a.Action == upper);
        }

        if (fromDate.HasValue)
        {
            var fromStr = fromDate.Value.Date.ToString("yyyy-MM-dd 00:00:00");
            query = query.Where(a => string.Compare(a.CreatedAt, fromStr) >= 0);
        }

        if (toDate.HasValue)
        {
            var toStr = toDate.Value.Date.ToString("yyyy-MM-dd 23:59:59");
            query = query.Where(a => string.Compare(a.CreatedAt, toStr) <= 0);
        }

        var list = await query
            .OrderByDescending(a => a.Id)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync()
            .ConfigureAwait(false);

        return list.Select(a => new AuditLogDto(
            a.Id,
            a.UserId,
            a.Username,
            a.Action,
            a.EntityType,
            a.EntityId,
            a.Details,
            a.CreatedAt)).ToList();
    }
}
