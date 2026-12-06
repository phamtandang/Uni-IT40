using Microsoft.EntityFrameworkCore;

namespace MiniMartPOS.Core.Data;

public static class DatabaseInitializer
{
    private const string InitPragmaSql =
        "PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL; PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 5000;";

    public static void Initialize(MiniMartDbContext db, string? sqliteFilePath = null)
    {
        EnsureDirectory(sqliteFilePath);
        db.Database.EnsureCreated();
        db.Database.ExecuteSqlRaw(InitPragmaSql);
        DatabaseSeeder.Seed(db);
    }

    public static async Task InitializeAsync(MiniMartDbContext db, string? sqliteFilePath = null)
    {
        EnsureDirectory(sqliteFilePath);
        await db.Database.EnsureCreatedAsync().ConfigureAwait(false);
        await db.Database.ExecuteSqlRawAsync(InitPragmaSql).ConfigureAwait(false);
        DatabaseSeeder.Seed(db);
    }

    public static async Task InitializeAsync(IDbContextFactory<MiniMartDbContext> dbFactory, string? sqliteFilePath = null)
    {
        EnsureDirectory(sqliteFilePath);
        await using var db = await dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        await InitializeAsync(db, sqliteFilePath).ConfigureAwait(false);
    }

    private static void EnsureDirectory(string? sqliteFilePath)
    {
        if (!string.IsNullOrWhiteSpace(sqliteFilePath))
        {
            var dir = Path.GetDirectoryName(sqliteFilePath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }
        }
    }
}
