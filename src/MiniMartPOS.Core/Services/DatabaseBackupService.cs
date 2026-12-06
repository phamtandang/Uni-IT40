using System.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.Data;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;
using MiniMartPOS.Core.Security;

namespace MiniMartPOS.Core.Services;

public interface IDatabaseBackupService
{
    Task<DatabaseBackupResult> CreateBackupAsync(string targetFilePath);
}

public sealed class DatabaseBackupService : IDatabaseBackupService
{
    private readonly IDbContextFactory<MiniMartDbContext> _dbFactory;
    private readonly SessionContext _session;

    public DatabaseBackupService(IDbContextFactory<MiniMartDbContext> dbFactory, SessionContext session)
    {
        _dbFactory = dbFactory;
        _session = session;
    }

    public async Task<DatabaseBackupResult> CreateBackupAsync(string targetFilePath)
    {
        _session.RequireAccountable(AppFunction.USER_RACI_ADMIN);

        var rawPath = (targetFilePath ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(rawPath))
        {
            throw AppException.BadRequest("Đường dẫn tệp sao lưu CSDL không được để trống");
        }

        var fullPath = Path.GetFullPath(rawPath);
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        await using var db = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false);
        var conn = db.Database.GetDbConnection();
        var shouldClose = conn.State != ConnectionState.Open;
        if (shouldClose)
        {
            await db.Database.OpenConnectionAsync().ConfigureAwait(false);
        }

        try
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "VACUUM INTO $target;";
            var param = cmd.CreateParameter();
            param.ParameterName = "$target";
            param.Value = fullPath;
            cmd.Parameters.Add(param);
            await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
        }
        finally
        {
            if (shouldClose)
            {
                await db.Database.CloseConnectionAsync().ConfigureAwait(false);
            }
        }

        // Verify the created SQLite snapshot via a fresh read-only connection
        bool integrityOk;
        var verifyConnStr = new SqliteConnectionStringBuilder
        {
            DataSource = fullPath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        }.ToString();

        await using (var verifyConn = new SqliteConnection(verifyConnStr))
        {
            await verifyConn.OpenAsync().ConfigureAwait(false);
            await using var checkCmd = verifyConn.CreateCommand();
            checkCmd.CommandText = "PRAGMA integrity_check;";
            var scalar = await checkCmd.ExecuteScalarAsync().ConfigureAwait(false);
            integrityOk = string.Equals(scalar?.ToString(), "ok", StringComparison.OrdinalIgnoreCase);
        }

        var sizeBytes = new FileInfo(fullPath).Length;
        var createdAt = VietnamClock.NowTimestamp;

        await using (var logDb = await _dbFactory.CreateDbContextAsync().ConfigureAwait(false))
        {
            AuditLogWriter.AddEntry(
                logDb,
                _session,
                "DB_BACKUP",
                "Database",
                Path.GetFileName(fullPath),
                $"Sao lưu SQLite WAL (VACUUM INTO): {sizeBytes:N0} bytes · integrity_check={(integrityOk ? "OK" : "FAILED")}");
            await logDb.SaveChangesAsync().ConfigureAwait(false);
        }

        return new DatabaseBackupResult(
            FilePath: fullPath,
            SizeBytes: sizeBytes,
            IntegrityOk: integrityOk,
            CreatedAt: createdAt);
    }
}
