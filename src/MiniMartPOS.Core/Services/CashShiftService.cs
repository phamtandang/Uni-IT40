using Microsoft.EntityFrameworkCore;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.Data;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;

namespace MiniMartPOS.Core.Services;

public interface ICashShiftService
{
    Task<CashShiftDto?> GetCurrentOpenShiftAsync();
    Task<CashShiftDto> OpenShiftAsync(OpenShiftRequest request);
    Task<CashShiftDto> CloseShiftAsync(CloseShiftRequest request);

    Task<IReadOnlyList<CashShiftDto>> GetShiftHistoryAsync(
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int page = 1,
        int pageSize = 50);
}

public sealed class CashShiftService : ICashShiftService
{
    private readonly IDbContextFactory<MiniMartDbContext> _dbFactory;
    private readonly SessionContext _session;

    public CashShiftService(IDbContextFactory<MiniMartDbContext> dbFactory, SessionContext session)
    {
        _dbFactory = dbFactory;
        _session = session;
    }

    public async Task<CashShiftDto?> GetCurrentOpenShiftAsync()
    {
        RequireShiftReadAccess();
        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var shift = await db.CashShifts.AsNoTracking()
            .Include(s => s.Opener)
            .Include(s => s.Closer)
            .FirstOrDefaultAsync(s => s.Status == ShiftStatus.OPEN)
            .ConfigureAwait(false);

        if (shift is null) return null;

        var liveTotals = await ComputeShiftTotalsAsync(db, shift).ConfigureAwait(false);
        return ToDto(shift, liveTotals);
    }

    public async Task<CashShiftDto> OpenShiftAsync(OpenShiftRequest request)
    {
        var user = _session.RequireExecute(AppFunction.POS_SALES);
        if (request.OpeningCash < 0m)
        {
            throw AppException.BadRequest("Tiền mặt đầu ca phải >= 0");
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        return await db.ExecuteInImmediateTransactionAsync(async () =>
        {
            if (await db.CashShifts.AnyAsync(s => s.Status == ShiftStatus.OPEN).ConfigureAwait(false))
            {
                throw AppException.Conflict("Hiện đang có ca làm việc chưa đóng. Vui lòng chốt ca trước khi mở ca mới.");
            }

            var prefix = $"CA-{VietnamClock.TodayCodePart}-";
            var existingCodes = await db.CashShifts.AsNoTracking()
                .Where(s => EF.Functions.Like(s.ShiftCode, prefix + "%"))
                .Select(s => s.ShiftCode)
                .ToListAsync()
                .ConfigureAwait(false);

            var maxSeq = 0;
            foreach (var code in existingCodes)
            {
                if (code.Length > prefix.Length &&
                    int.TryParse(code.AsSpan(prefix.Length), out var seq) &&
                    seq > maxSeq)
                {
                    maxSeq = seq;
                }
            }

            var openingCash = Math.Round(request.OpeningCash, 0, MidpointRounding.AwayFromZero);
            var shift = new CashShift
            {
                ShiftCode = $"{prefix}{(maxSeq + 1):D2}",
                OpenedBy = user.Id,
                OpenedAt = VietnamClock.NowTimestamp,
                OpeningCash = openingCash,
                ExpectedCash = openingCash,
                Note = (request.Note ?? string.Empty).Trim(),
                Status = ShiftStatus.OPEN
            };

            db.CashShifts.Add(shift);
            AuditLogWriter.AddEntry(
                db,
                _session,
                "SHIFT_OPEN",
                "CashShift",
                shift.ShiftCode,
                $"Mở ca {shift.ShiftCode} · Tiền đầu ca: {openingCash:N0} đ");
            await db.SaveChangesAsync().ConfigureAwait(false);

            var created = await db.CashShifts.AsNoTracking()
                .Include(s => s.Opener)
                .Include(s => s.Closer)
                .FirstAsync(s => s.Id == shift.Id)
                .ConfigureAwait(false);
            return ToDto(created);
        }).ConfigureAwait(false);
    }

    public async Task<CashShiftDto> CloseShiftAsync(CloseShiftRequest request)
    {
        var user = _session.RequireExecute(AppFunction.POS_SALES);
        if (request.ActualCash < 0m)
        {
            throw AppException.BadRequest("Tiền mặt thực kiểm cuối ca phải >= 0");
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        return await db.ExecuteInImmediateTransactionAsync(async () =>
        {
            CashShift? shift;
            if (request.ShiftId.HasValue)
            {
                shift = await db.CashShifts
                    .FirstOrDefaultAsync(s => s.Id == request.ShiftId.Value)
                    .ConfigureAwait(false);
            }
            else
            {
                shift = await db.CashShifts
                    .FirstOrDefaultAsync(s => s.Status == ShiftStatus.OPEN)
                    .ConfigureAwait(false);
            }

            if (shift is null)
            {
                throw AppException.NotFound("Không tìm thấy ca làm việc đang mở để chốt ca");
            }
            if (shift.Status == ShiftStatus.CLOSED)
            {
                throw AppException.Conflict("Ca làm việc này đã được đóng trước đó");
            }

            var totals = await ComputeShiftTotalsAsync(db, shift).ConfigureAwait(false);
            var actualCash = Math.Round(request.ActualCash, 0, MidpointRounding.AwayFromZero);
            var expectedCash = Math.Round(shift.OpeningCash + totals.CashSales - totals.CashRefunds, 0, MidpointRounding.AwayFromZero);
            var varianceCash = actualCash - expectedCash;

            shift.TotalCashSales = totals.CashSales;
            shift.TotalNonCashSales = totals.NonCashSales;
            shift.TotalCashRefunds = totals.CashRefunds;
            shift.OrderCount = totals.OrderCount;
            shift.ExpectedCash = expectedCash;
            shift.ActualCash = actualCash;
            shift.VarianceCash = varianceCash;
            shift.ClosedBy = user.Id;
            shift.ClosedAt = VietnamClock.Now;
            shift.Status = ShiftStatus.CLOSED;

            if (!string.IsNullOrWhiteSpace(request.Note))
            {
                var closeNote = request.Note.Trim();
                shift.Note = string.IsNullOrWhiteSpace(shift.Note) ? closeNote : $"{shift.Note} | {closeNote}";
            }

            AuditLogWriter.AddEntry(
                db,
                _session,
                "SHIFT_CLOSE",
                "CashShift",
                shift.ShiftCode,
                $"Chốt ca {shift.ShiftCode} · Kỳ vọng: {expectedCash:N0} đ · Thực kiểm: {actualCash:N0} đ · Chênh lệch: {varianceCash:+#,##0;-#,##0;0} đ");

            await db.SaveChangesAsync().ConfigureAwait(false);

            var closed = await db.CashShifts.AsNoTracking()
                .Include(s => s.Opener)
                .Include(s => s.Closer)
                .FirstAsync(s => s.Id == shift.Id)
                .ConfigureAwait(false);
            return ToDto(closed);
        }).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<CashShiftDto>> GetShiftHistoryAsync(
        DateTime? fromDate = null,
        DateTime? toDate = null,
        int page = 1,
        int pageSize = 50)
    {
        RequireShiftReadAccess();
        if (fromDate.HasValue && toDate.HasValue && fromDate.Value.Date > toDate.Value.Date)
        {
            throw AppException.BadRequest("Ngày bắt đầu không được lớn hơn ngày kết thúc");
        }

        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 1, 200);

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var query = db.CashShifts.AsNoTracking()
            .Include(s => s.Opener)
            .Include(s => s.Closer)
            .AsQueryable();

        if (fromDate.HasValue)
        {
            var fromStr = fromDate.Value.Date.ToString("yyyy-MM-dd 00:00:00");
            query = query.Where(s => string.Compare(s.OpenedAt, fromStr) >= 0);
        }
        if (toDate.HasValue)
        {
            var toStr = toDate.Value.Date.ToString("yyyy-MM-dd 23:59:59");
            query = query.Where(s => string.Compare(s.OpenedAt, toStr) <= 0);
        }

        var list = await query
            .OrderByDescending(s => s.Id)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync()
            .ConfigureAwait(false);

        var result = new List<CashShiftDto>(list.Count);
        foreach (var s in list)
        {
            if (s.Status == ShiftStatus.OPEN)
            {
                var live = await ComputeShiftTotalsAsync(db, s).ConfigureAwait(false);
                result.Add(ToDto(s, live));
            }
            else
            {
                result.Add(ToDto(s));
            }
        }
        return result;
    }

    private void RequireShiftReadAccess()
    {
        _session.RequireAuthenticated();
        if (!_session.HasReadAccess(AppFunction.POS_SALES) &&
            !_session.HasReadAccess(AppFunction.REPORTS_ANALYTICS))
        {
            throw AppException.Forbidden("Tài khoản chưa được cấp quyền xem thông tin Ca làm việc (cần quyền POS hoặc Báo cáo)");
        }
    }

    private static async Task<(decimal CashSales, decimal NonCashSales, decimal CashRefunds, int OrderCount)> ComputeShiftTotalsAsync(
        MiniMartDbContext db,
        CashShift shift)
    {
        var orders = await db.Orders.AsNoTracking()
            .Where(o => o.CashShiftId == shift.Id && o.Status == OrderStatus.COMPLETED)
            .Select(o => new { o.PaymentMethod, o.TotalAmount })
            .ToListAsync()
            .ConfigureAwait(false);

        var cashSales = orders.Where(o => o.PaymentMethod == PaymentMethod.CASH).Sum(o => o.TotalAmount);
        var nonCashSales = orders.Where(o => o.PaymentMethod != PaymentMethod.CASH).Sum(o => o.TotalAmount);

        var prevClosed = await db.CashShifts.AsNoTracking()
            .Where(s => s.Id < shift.Id && s.Status == ShiftStatus.CLOSED)
            .OrderByDescending(s => s.Id)
            .Select(s => new { s.Id, s.ClosedAt })
            .FirstOrDefaultAsync()
            .ConfigureAwait(false);

        var prevClosedId = prevClosed?.Id;
        var prevClosedAtStr = prevClosed?.ClosedAt?.ToString("yyyy-MM-dd HH:mm:ss");

        var candidateRefunds = await db.OrderReturns.AsNoTracking()
            .Where(r => r.RefundMethod == PaymentMethod.CASH &&
                        ((r.Order != null && r.Order.CashShiftId == shift.Id) ||
                         string.Compare(r.CreatedAt, shift.OpenedAt) >= 0))
            .Select(r => new
            {
                r.RefundAmount,
                r.CreatedAt,
                OrderShiftId = r.Order != null ? r.Order.CashShiftId : null
            })
            .ToListAsync()
            .ConfigureAwait(false);

        decimal cashRefundTotal = 0m;
        foreach (var r in candidateRefunds)
        {
            if (r.OrderShiftId == shift.Id)
            {
                cashRefundTotal += r.RefundAmount;
                continue;
            }
            // Exclude refunds already settled inside the previous closed shift (including same-second shift handover)
            if (prevClosedId.HasValue &&
                r.OrderShiftId == prevClosedId.Value &&
                prevClosedAtStr is not null &&
                string.Compare(r.CreatedAt, prevClosedAtStr, StringComparison.Ordinal) <= 0)
            {
                continue;
            }
            cashRefundTotal += r.RefundAmount;
        }

        return (cashSales, nonCashSales, cashRefundTotal, orders.Count);
    }

    private static CashShiftDto ToDto(
        CashShift s,
        (decimal CashSales, decimal NonCashSales, decimal CashRefunds, int OrderCount)? liveOverride = null)
    {
        var cashSales = liveOverride?.CashSales ?? s.TotalCashSales;
        var nonCashSales = liveOverride?.NonCashSales ?? s.TotalNonCashSales;
        var cashRefunds = liveOverride?.CashRefunds ?? s.TotalCashRefunds;
        var orderCount = liveOverride?.OrderCount ?? s.OrderCount;
        var expectedCash = liveOverride.HasValue
            ? Math.Round(s.OpeningCash + cashSales - cashRefunds, 0, MidpointRounding.AwayFromZero)
            : s.ExpectedCash;

        return new CashShiftDto(
            s.Id,
            s.ShiftCode,
            s.OpenedBy,
            s.Opener?.FullName ?? string.Empty,
            s.OpenedAt,
            s.OpeningCash,
            s.ClosedBy,
            s.Closer?.FullName,
            s.ClosedAt,
            expectedCash,
            s.ActualCash,
            s.VarianceCash,
            cashSales,
            nonCashSales,
            cashRefunds,
            orderCount,
            s.Note,
            s.Status);
    }
}
