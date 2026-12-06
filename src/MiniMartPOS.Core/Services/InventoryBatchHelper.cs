using Microsoft.EntityFrameworkCore;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.Data;
using MiniMartPOS.Core.Entities;

namespace MiniMartPOS.Core.Services;

internal static class InventoryBatchHelper
{
    public static decimal RoundQty(decimal qty) =>
        Math.Round(qty, 3, MidpointRounding.AwayFromZero);

    /// <summary>Deducts RemainingQty in FEFO order: earliest non-null ExpiryDate first, then earliest ReceivedAt.</summary>
    public static async Task DeductFefoAsync(MiniMartDbContext db, int productId, decimal baseQty)
    {
        var remainingToDeduct = RoundQty(baseQty);
        if (remainingToDeduct <= 0m) return;

        var batches = await db.ProductBatches
            .Where(b => b.ProductId == productId && b.RemainingQty > 0m)
            .ToListAsync()
            .ConfigureAwait(false);

        var ordered = batches
            .OrderBy(b => b.ExpiryDate.HasValue ? 0 : 1)
            .ThenBy(b => b.ExpiryDate ?? DateTime.MaxValue)
            .ThenBy(b => b.ReceivedAt, StringComparer.Ordinal)
            .ThenBy(b => b.Id)
            .ToList();

        foreach (var batch in ordered)
        {
            if (remainingToDeduct <= 0m) break;
            var take = RoundQty(Math.Min(batch.RemainingQty, remainingToDeduct));
            batch.RemainingQty = RoundQty(batch.RemainingQty - take);
            remainingToDeduct = RoundQty(remainingToDeduct - take);
        }
    }

    /// <summary>Restores returned/cancelled quantity to the latest batch, or creates a return batch if none exists.</summary>
    public static async Task RestoreBatchAsync(
        MiniMartDbContext db,
        int productId,
        decimal baseQty,
        decimal unitCost,
        string prefix)
    {
        var restoreQty = RoundQty(baseQty);
        if (restoreQty <= 0m) return;

        var batches = await db.ProductBatches
            .Where(b => b.ProductId == productId)
            .ToListAsync()
            .ConfigureAwait(false);

        var latest = batches
            .OrderByDescending(b => b.ExpiryDate ?? DateTime.MaxValue)
            .ThenByDescending(b => b.Id)
            .FirstOrDefault();

        if (latest is not null)
        {
            latest.RemainingQty = RoundQty(latest.RemainingQty + restoreQty);
            return;
        }

        db.ProductBatches.Add(new ProductBatch
        {
            ProductId = productId,
            BatchCode = $"{prefix}-{VietnamClock.TodayCodePart}",
            ExpiryDate = null,
            InitialQty = restoreQty,
            RemainingQty = restoreQty,
            UnitCost = Math.Round(unitCost, 0, MidpointRounding.AwayFromZero),
            ReceivedAt = VietnamClock.NowTimestamp
        });
    }
}
