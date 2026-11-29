using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using GymApp.Data;

namespace GymApp.Services;

/// <summary>When each account on this phone last saved a backup (0.28.0), for the sheet's "Last backup" and the
/// Settings row. Kept in <c>backups.json</c> in the data folder, so the app's database needs no migration. A missing or
/// damaged file just means "No backup yet".</summary>
public sealed class BackupHistory(string? folder = null)
{
    private string FilePath => Path.Combine(folder ?? AppDbContext.DataDirectory, "backups.json");

    /// <summary>The account's last backup (UTC), or null.</summary>
    public DateTime? LastBackup(int userId) =>
        Read().TryGetValue(userId.ToString(CultureInfo.InvariantCulture), out var s)
        && DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t)
            ? t
            : null;

    public void Record(int userId, DateTime utc)
    {
        var all = Read();
        all[userId.ToString(CultureInfo.InvariantCulture)] = utc.ToString("O", CultureInfo.InvariantCulture);
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(all));
    }

    private Dictionary<string, string> Read()
    {
        try
        {
            return File.Exists(FilePath)
                ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath)) ?? []
                : [];
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
