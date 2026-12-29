using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Data.Models;
using GymApp.Services;

namespace GymApp.Tests;

/// <summary>Backup and restore, part 2: the Backup and restore sheet.</summary>
public class BackupSheetViewModelTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"gymapp-backup-vm-{Guid.NewGuid():N}");
    private readonly FakeFiles _files = new();
    private readonly int _alex;
    private bool _closed;
    private string? _restored;

    public BackupSheetViewModelTests() => _alex = _db.AddUser("alex");

    public void Dispose()
    {
        _db.Dispose();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private BackupService Service() => new(_db, "0.28.0");

    private BackupSheetViewModel Sheet(int? userId = null, string? systemBackup = "iCloud") =>
        new(Service(), new BackupHistory(_dir), _files, userId ?? _alex, systemBackup, () => _closed = true,
            message => { _restored = message; return Task.CompletedTask; });

    private void Workout(int userId, DateOnly date)
    {
        using var db = _db.CreateDbContext();
        db.WorkoutLogs.Add(new WorkoutLog { UserId = userId, Date = date });
        db.SaveChanges();
    }

    private async Task<byte[]> BackupOfAsync(int userId)
    {
        var ms = new MemoryStream();
        await Service().WriteAsync(userId, ms);
        return ms.ToArray();
    }

    [Fact] public void ItStarts_WithNoBackupYet_AndNamesThePhonesOwnBackup()
    {
        var vm = Sheet();
        Assert.True(vm.IsMain);
        Assert.False(vm.HasLastBackup);
        Assert.Equal("No backup yet", vm.LastBackupText);
        Assert.False(vm.IsContentsOpen);
        vm.ToggleContentsCommand.Execute(null);
        Assert.True(vm.IsContentsOpen);
        Assert.Contains("Not your password.", vm.ContentsText);
        Assert.Contains("Your phone's own iCloud backup", vm.ContentsText);
        Assert.Contains("Your phone's own backup", Sheet(systemBackup: null).ContentsText);
    }

    [Fact] public async Task BackUpNow_SavesTheFile_AndShowsItsNameAndSize()
    {
        Workout(_alex, new DateOnly(2026, 11, 10));
        var vm = Sheet();
        await vm.BackUpNowCommand.ExecuteAsync(null);

        Assert.Matches(@"^GainStreak-alex-\d{4}-\d{2}-\d{2}-\d{4}\.gainstreak$", _files.SavedName);
        Assert.Equal(vm.SavedFileName, _files.SavedName);
        Assert.EndsWith("KB", vm.SavedSizeText);
        Assert.Equal(("Today", true), (vm.LastBackupText, vm.HasLastBackup));
        Assert.NotNull(new BackupHistory(_dir).LastBackup(_alex));
        Assert.NotEmpty(_files.Saved.ToArray());
        Assert.False(vm.IsBusy);
    }

    [Fact] public async Task Back_IsSwallowedWhileABackupRuns_AndLeftToTheShellOtherwise()
    {
        var vm = Sheet();
        Assert.False(vm.CloseOnBack());
        bool? during = null;
        _files.WhileSaving = () => during = vm.CloseOnBack();
        await vm.BackUpNowCommand.ExecuteAsync(null);
        Assert.True(during);
        Assert.False(vm.CloseOnBack());
        Assert.False(_closed);
    }

    [Fact] public async Task CancellingTheSaveScreen_ChangesNothing()
    {
        _files.CancelSave = true;
        var vm = Sheet();
        await vm.BackUpNowCommand.ExecuteAsync(null);
        Assert.Null(vm.SavedFileName);
        Assert.Null(vm.SaveError);
        Assert.Null(new BackupHistory(_dir).LastBackup(_alex));
    }

    [Fact] public async Task AFailedSave_SaysSo()
    {
        _files.FailSave = true;
        var vm = Sheet();
        await vm.BackUpNowCommand.ExecuteAsync(null);
        Assert.Equal(BackupSheetViewModel.SaveFailedText, vm.SaveError);
        Assert.Null(new BackupHistory(_dir).LastBackup(_alex));
    }

    [Fact] public async Task Restore_ShowsTheConfirm_WithBothSidesCounts()
    {
        Workout(_alex, new DateOnly(2026, 11, 10));
        _files.ToOpen = await BackupOfAsync(_alex);
        Workout(_alex, new DateOnly(2026, 11, 12));   // logged after the backup

        var vm = Sheet();
        await vm.RestoreFromFileCommand.ExecuteAsync(null);
        Assert.True(vm.IsConfirming);
        Assert.False(vm.IsMain);
        Assert.Equal("alex", vm.BackupAccount);
        Assert.Matches(@"^\d{1,2} \w{3} \d{4} · GainStreak 0\.28\.0$", vm.BackupMadeText);
        Assert.Equal(("1", "2"), (vm.BackupWorkouts, vm.PhoneWorkouts));
        Assert.Equal("1 workout here isn't in the backup", vm.LostText);
        Assert.True(vm.HasDataToReplace);
        Assert.True(vm.BackUpFirst);
        Assert.Equal("Replace with backup", vm.ReplaceLabel);

        vm.CancelConfirmCommand.Execute(null);
        Assert.True(vm.IsMain);
    }

    [Fact] public async Task Replace_BacksUpFirst_ThenRestores_AndCloses()
    {
        Workout(_alex, new DateOnly(2026, 11, 10));
        _files.ToOpen = await BackupOfAsync(_alex);
        Workout(_alex, new DateOnly(2026, 11, 12));

        var vm = Sheet();
        await vm.RestoreFromFileCommand.ExecuteAsync(null);
        await vm.ReplaceCommand.ExecuteAsync(null);

        Assert.EndsWith("-before-restore.gainstreak", _files.SavedName);   // the phone's data was saved first, under its own name
        Assert.True(_closed);
        Assert.StartsWith("Restored 1 workout from ", _restored);
        using var db = _db.CreateDbContext();
        Assert.Single(db.WorkoutLogs.Where(w => w.UserId == _alex));
    }

    [Fact] public async Task CancellingTheBackUpFirst_StopsTheRestore()
    {
        Workout(_alex, new DateOnly(2026, 11, 10));
        _files.ToOpen = await BackupOfAsync(_alex);
        Workout(_alex, new DateOnly(2026, 11, 12));
        _files.CancelSave = true;

        var vm = Sheet();
        await vm.RestoreFromFileCommand.ExecuteAsync(null);
        await vm.ReplaceCommand.ExecuteAsync(null);

        Assert.False(_closed);
        Assert.Null(_restored);
        Assert.True(vm.IsConfirming);
        using var db = _db.CreateDbContext();
        Assert.Equal(2, db.WorkoutLogs.Count(w => w.UserId == _alex));
    }

    [Fact] public async Task OnAnEmptyAccount_ItsAPlainRestore()
    {
        var other = _db.AddUser("sam");
        Workout(other, new DateOnly(2026, 11, 10));
        _files.ToOpen = await BackupOfAsync(other);

        var vm = Sheet();   // alex has nothing yet
        await vm.RestoreFromFileCommand.ExecuteAsync(null);
        Assert.True(vm.IsPhoneEmpty);
        Assert.False(vm.HasDataToReplace);
        Assert.Equal("Restore", vm.ReplaceLabel);
        Assert.Null(vm.LostText);

        await vm.ReplaceCommand.ExecuteAsync(null);
        Assert.Null(_files.SavedName);   // nothing to back up first
        Assert.True(_closed);
        Assert.StartsWith("Restored 1 workout from ", _restored);
    }

    [Fact] public async Task AnEmptyBackup_SaysItWasRestored_WithoutAZero()
    {
        _files.ToOpen = await BackupOfAsync(_alex);
        var vm = Sheet();
        await vm.RestoreFromFileCommand.ExecuteAsync(null);
        await vm.ReplaceCommand.ExecuteAsync(null);
        Assert.StartsWith("Restored your backup from ", _restored);
    }

    [Fact] public async Task AnotherAccountsBackup_IsRefused_InTheSheet()
    {
        var sam = _db.AddUser("sam");
        Workout(sam, new DateOnly(2026, 11, 10));
        _files.ToOpen = await BackupOfAsync(sam);
        Workout(_alex, new DateOnly(2026, 11, 11));

        var vm = Sheet();
        await vm.RestoreFromFileCommand.ExecuteAsync(null);
        Assert.True(vm.IsRefused);
        Assert.False(vm.IsConfirming);
        Assert.Equal(("This is sam's backup", "Sign in as sam, or use an account with no workouts yet."), (vm.RefusalTitle, vm.RefusalText));

        vm.DismissRefusalCommand.Execute(null);
        Assert.True(vm.IsMain);
    }

    [Fact] public async Task AFileThatIsntABackup_IsRefused()
    {
        _files.ToOpen = "hello"u8.ToArray();
        var vm = Sheet();
        await vm.RestoreFromFileCommand.ExecuteAsync(null);
        Assert.Equal(("Can't restore this file", "This isn't a GainStreak backup."), (vm.RefusalTitle, vm.RefusalText));
    }

    [Fact] public async Task CancellingTheOpenScreen_ChangesNothing()
    {
        var vm = Sheet();
        await vm.RestoreFromFileCommand.ExecuteAsync(null);
        Assert.True(vm.IsMain);
        Assert.False(vm.IsRefused);
    }

    [Theory]
    [InlineData(800, "1 KB")]
    [InlineData(820_000, "801 KB")]
    [InlineData(2_516_582, "2.4 MB")]
    public void Sizes_ReadNaturally(long bytes, string text) => Assert.Equal(text, BackupSheetViewModel.SizeText(bytes));

    private sealed class FakeFiles : IBackupFiles
    {
        public bool CancelSave, FailSave;
        public string? SavedName;
        public MemoryStream Saved { get; } = new();
        public Action? WhileSaving;
        public byte[]? ToOpen;

        public Task<Stream?> CreateAsync(string suggestedName)
        {
            WhileSaving?.Invoke();
            if (FailSave) throw new IOException("disk full");
            if (CancelSave) return Task.FromResult<Stream?>(null);
            SavedName = suggestedName;
            return Task.FromResult<Stream?>(new KeepOpen(Saved));
        }

        public Task<Stream?> OpenAsync() => Task.FromResult<Stream?>(ToOpen is null ? null : new MemoryStream(ToOpen));
    }

    /// <summary>The sheet disposes the target; the test still reads it.</summary>
    private sealed class KeepOpen(Stream inner) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }
        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
    }
}
