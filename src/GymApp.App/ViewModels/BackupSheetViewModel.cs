using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymApp.Core;
using GymApp.Services;

namespace GymApp.App.ViewModels;

/// <summary>Where a backup file is saved or opened from: the system's save and open screens (<see cref="StorageBackupFiles"/>).
/// Null when the user cancels.</summary>
public interface IBackupFiles
{
    Task<Stream?> CreateAsync(string suggestedName);
    Task<Stream?> OpenAsync();
}

/// <summary>
/// The Backup and restore sheet (0.28.0, phones; opened from Settings' Backup and restore row; the approved draft is
/// <c>docs/mockups/PHASE_28_backup_restore.html</c>). Back up now writes the account's backup, then hands it to the save
/// screen. Restore opens a file, checks it, and turns the sheet into a confirm step; a refusal shows in the same sheet.
/// </summary>
public partial class BackupSheetViewModel : ViewModelBase, IClosesOnBack
{
    public const string IntroText = "One file with everything in this account, for a new phone or a reinstall. ";
    public const string WarningText = "Everything in this account on this phone is replaced. Can't be undone.";
    public const string RestoringNote = "Keep GainStreak open until it's done.";
    public const string SaveFailedText = "Backup not saved. Try again, or pick another place.";

    public const string ExportFailedText = "Could not export your data.";
    public const string NothingToExportText = "Nothing to export yet.";

    private readonly BackupService _backup;
    private readonly CsvExportService? _export;
    private readonly IPlatform? _platform;
    private readonly BackupHistory _history;
    private readonly IBackupFiles _files;
    private readonly int _userId;
    private readonly Action _close;
    private readonly Func<string, Task> _restored;
    private BackupPreview? _preview;

    /// <param name="systemBackupName">"iCloud" or "Google" (<c>IPlatform.SystemBackupName</c>), or null.</param>
    /// <param name="restored">After a restore, with the "Restored …" line: reloads the account and shows the line.</param>
    public BackupSheetViewModel(BackupService backup, BackupHistory history, IBackupFiles files, int userId,
        string? systemBackupName, Action close, Func<string, Task> restored,
        CsvExportService? export = null, IPlatform? platform = null)
    {
        _export = export;
        _platform = platform;
        _backup = backup;
        _history = history;
        _files = files;
        _userId = userId;
        _close = close;
        _restored = restored;
        ContentsText = "Workouts, sets, PRs, splits, body data, calories and foods, badges and settings. Not your password. " +
                       "Works between iPhone and Android. Your phone's own " +
                       $"{(systemBackupName is null ? "" : systemBackupName + " ")}backup may already cover this phone.";
        ShowLastBackup();
        _ = LoadExportCountsAsync();
    }

    /// <summary>"What's in it?", which opens under the intro.</summary>
    public string ContentsText { get; }

    [ObservableProperty] public partial bool IsContentsOpen { get; private set; }

    [RelayCommand] private void ToggleContents() => IsContentsOpen = !IsContentsOpen;

    // ----- the main step

    [ObservableProperty] public partial string LastBackupText { get; private set; } = "";
    [ObservableProperty] public partial bool HasLastBackup { get; private set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(BackUpLabel), nameof(CanClose))]
    [NotifyCanExecuteChangedFor(nameof(BackUpNowCommand), nameof(RestoreFromFileCommand), nameof(CloseCommand), nameof(ReplaceCommand), nameof(ExportCsvCommand))]
    public partial bool IsBusy { get; private set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(BackUpLabel))]
    public partial bool IsBackingUp { get; private set; }

    public string BackUpLabel => IsBackingUp ? "Backing up…" : "Back up now";

    /// <summary>After a save: the file's name and size, until the sheet closes.</summary>
    [ObservableProperty] public partial string? SavedFileName { get; private set; }
    [ObservableProperty] public partial string? SavedSizeText { get; private set; }
    [ObservableProperty] public partial string? SaveError { get; private set; }

    // ----- the spreadsheet export

    /// <summary>The "Spreadsheet (CSV)" row (a failure shows in the sheet's red <see cref="SaveError"/> box): phones that can share files, with the export service.</summary>
    public bool ShowExport => _export is not null && _platform?.CanShareFiles == true;

    /// <summary>"38 workouts · 412 sets · can't be restored", or <see cref="NothingToExportText"/>.</summary>
    [ObservableProperty] public partial string ExportCountText { get; private set; } = "";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(ExportLabel))]
    public partial bool IsExporting { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCsvCommand))]
    public partial bool HasExportData { get; private set; }

    public string ExportLabel => IsExporting ? "Exporting…" : "Export";

    /// <summary>Reads the counts for the muted line. Until they arrive the button stays off.</summary>
    public async Task LoadExportCountsAsync()
    {
        if (!ShowExport) return;
        try
        {
            ShowExportCounts(await _export!.CountsAsync(_userId));
        }
        catch (Exception e) when (e is InvalidOperationException or Microsoft.EntityFrameworkCore.DbUpdateException)
        {
            SaveError = ExportFailedText;
        }
    }

    private void ShowExportCounts(CsvExportCounts counts)
    {
        HasExportData = counts.Sets > 0 || counts.Workouts > 0;
        ExportCountText = HasExportData
            ? $"{N(counts.Workouts)} {(counts.Workouts == 1 ? "workout" : "workouts")} · {N(counts.Sets)} {(counts.Sets == 1 ? "set" : "sets")} · can't be restored"
            : NothingToExportText;
    }

    private bool CanExport() => !IsBusy && HasExportData;

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportCsvAsync()
    {
        if (!ShowExport) return;
        SaveError = null;
        IsBusy = IsExporting = true;
        try
        {
            var result = await _export!.BuildAsync(_userId, AppClock.Today);
            ShowExportCounts(result.Counts);
            if (result.Files.Count == 0 || !HasExportData) return;
            await _platform!.ShareFilesAsync(result.Files);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException
                                   or Microsoft.EntityFrameworkCore.DbUpdateException)
        {
            SaveError = ExportFailedText;
        }
        finally
        {
            IsBusy = IsExporting = false;
        }
    }

    // ----- the confirm step

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsMain))] public partial bool IsConfirming { get; private set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsMain))] public partial bool IsRefused { get; private set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ReplaceLabel), nameof(CanClose))]
    [NotifyCanExecuteChangedFor(nameof(CloseCommand))]
    public partial bool IsRestoring { get; private set; }

    public bool IsMain => !IsConfirming && !IsRefused;
    public bool CanClose => !IsRestoring && !IsBusy;

    [ObservableProperty] public partial string BackupAccount { get; private set; } = "";
    [ObservableProperty] public partial string BackupMadeText { get; private set; } = "";
    [ObservableProperty] public partial string BackupWorkouts { get; private set; } = "";
    [ObservableProperty] public partial string BackupSets { get; private set; } = "";
    [ObservableProperty] public partial string BackupWeighIns { get; private set; } = "";
    [ObservableProperty] public partial string PhoneWorkouts { get; private set; } = "";
    [ObservableProperty] public partial string PhoneSets { get; private set; } = "";
    [ObservableProperty] public partial string PhoneWeighIns { get; private set; } = "";
    /// <summary>"34 workouts here aren't in the backup", or null.</summary>
    [ObservableProperty] public partial string? LostText { get; private set; }
    /// <summary>Nothing on the phone yet (a new phone): no warning, no "Back up first", and a plain Restore.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ReplaceLabel), nameof(HasDataToReplace))]
    public partial bool IsPhoneEmpty { get; private set; }
    public bool HasDataToReplace => !IsPhoneEmpty;
    [ObservableProperty] public partial bool BackUpFirst { get; set; } = true;
    [ObservableProperty] public partial string? RestoreError { get; private set; }

    public string ReplaceLabel => IsRestoring ? "Restoring…" : IsPhoneEmpty ? "Restore" : "Replace with backup";

    // ----- a refusal

    [ObservableProperty] public partial string RefusalTitle { get; private set; } = "";
    [ObservableProperty] public partial string RefusalText { get; private set; } = "";

    private void ShowLastBackup()
    {
        var last = _history.LastBackup(_userId);
        HasLastBackup = last is not null;
        LastBackupText = last is { } t ? DateText(t) : "No backup yet";
    }

    /// <summary>"Today", or "12 Nov 2026".</summary>
    public static string DateText(DateTime utc)
    {
        var local = DateOnly.FromDateTime(utc.ToLocalTime());
        return local == AppClock.Today ? "Today" : local.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
    }

    /// <summary>"2.4 MB", "820 KB".</summary>
    public static string SizeText(long bytes) => bytes >= 1024 * 1024
        ? (bytes / 1024d / 1024d).ToString("0.0", CultureInfo.InvariantCulture) + " MB"
        : Math.Max(1, (int)Math.Round(bytes / 1024d)).ToString(CultureInfo.InvariantCulture) + " KB";

    private static string N(int n) => n.ToString("N0", CultureInfo.InvariantCulture);

    private bool CanAct() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanAct))]
    private async Task BackUpNowAsync() => await SaveBackupAsync();

    /// <summary>Writes the backup and hands it to the save screen. True when a file was saved.</summary>
    /// <param name="beforeRestore">"Back up this phone first": a name of its own (<see cref="BackupService.BeforeRestoreFileName"/>).</param>
    private async Task<bool> SaveBackupAsync(bool beforeRestore = false)
    {
        SaveError = null;
        IsBusy = IsBackingUp = true;
        try
        {
            using var buffer = new MemoryStream();
            var written = await _backup.WriteAsync(_userId, buffer);
            var name = beforeRestore ? BackupService.BeforeRestoreFileName(written.FileName) : written.FileName;
            await using var target = await _files.CreateAsync(name);
            if (target is null) return false;   // cancelled in the save screen: nothing changed
            buffer.Position = 0;
            await buffer.CopyToAsync(target);
            await target.FlushAsync();
            _history.Record(_userId, written.CreatedAtUtc);
            SavedFileName = name;
            SavedSizeText = SizeText(written.Bytes);
            ShowLastBackup();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException)
        {
            SaveError = SaveFailedText;
            return false;
        }
        finally
        {
            IsBusy = IsBackingUp = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanAct))]
    private async Task RestoreFromFileAsync()
    {
        SaveError = null;
        IsBusy = true;
        try
        {
            await using var picked = await _files.OpenAsync();
            if (picked is null) return;
            using var file = new MemoryStream();
            await picked.CopyToAsync(file);
            file.Position = 0;
            var preview = await _backup.ReadAsync(_userId, file);
            if (preview.Check != BackupCheck.Ok) { Refuse(preview); return; }
            ShowConfirm(preview);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Refuse(new BackupPreview { Check = BackupCheck.NotABackup });
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ShowConfirm(BackupPreview p)
    {
        _preview = p;
        BackupAccount = p.Username ?? "";
        BackupMadeText = (p.CreatedAtUtc is { } t ? t.ToLocalTime().ToString("d MMM yyyy", CultureInfo.InvariantCulture) : "Unknown day") +
                         (p.AppVersion is { } v ? $" · GainStreak {v}" : "");
        (BackupWorkouts, BackupSets, BackupWeighIns) = (N(p.Backup.Workouts), N(p.Backup.Sets), N(p.Backup.WeighIns));
        (PhoneWorkouts, PhoneSets, PhoneWeighIns) = (N(p.Phone.Workouts), N(p.Phone.Sets), N(p.Phone.WeighIns));
        LostText = p.PhoneWorkoutsNotInBackup switch
        {
            0 => null,
            1 => "1 workout here isn't in the backup",
            var n => $"{N(n)} workouts here aren't in the backup",
        };
        IsPhoneEmpty = p.Phone is { Workouts: 0, Sets: 0, WeighIns: 0 };
        BackUpFirst = !IsPhoneEmpty;
        RestoreError = null;
        IsConfirming = true;
    }

    private void Refuse(BackupPreview p)
    {
        (RefusalTitle, RefusalText) = p.Check switch
        {
            BackupCheck.Newer => ("Update GainStreak first",
                $"This backup is from a newer version{(p.AppVersion is { } v ? $" ({v})" : "")}."),
            BackupCheck.OtherAccount => p.Username is { Length: > 0 } name
                ? ($"This is {name}'s backup", $"Sign in as {name}, or use an account with no workouts yet.")
                : ("This is another account's backup", "Sign in to that account, or use an account with no workouts yet."),
            BackupCheck.WorkoutInProgress => ("Finish your workout or cardio first", "Then restore."),
            _ => ("Can't restore this file", "This isn't a GainStreak backup."),
        };
        IsConfirming = false;
        IsRefused = true;
    }

    [RelayCommand]
    private void DismissRefusal() => IsRefused = false;

    [RelayCommand]
    private void CancelConfirm()
    {
        if (IsRestoring) return;
        _preview = null;
        IsConfirming = false;
    }

    [RelayCommand(CanExecute = nameof(CanAct))]
    private async Task ReplaceAsync()
    {
        if (_preview is not { } preview) return;
        RestoreError = null;
        // "Back up this phone first": the save screen first; cancelling it or a failed save stops here
        if (BackUpFirst && !IsPhoneEmpty && !await SaveBackupAsync(beforeRestore: true))
        {
            if (SaveError is not null) RestoreError = SaveError;
            return;
        }
        IsBusy = IsRestoring = true;
        try
        {
            var result = await _backup.RestoreAsync(_userId, preview);
            var made = result.CreatedAtUtc.ToLocalTime().ToString("d MMM yyyy", CultureInfo.InvariantCulture);
            IsBusy = IsRestoring = false;
            _close();
            await _restored(result.Workouts switch
            {
                0 => $"Restored your backup from {made}.",
                1 => $"Restored 1 workout from {made}.",
                var n => $"Restored {N(n)} workouts from {made}.",
            });
        }
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException or IOException
                                   or Microsoft.EntityFrameworkCore.DbUpdateException)
        {
            IsBusy = IsRestoring = false;
            _preview = null;
            RefusalTitle = "Can't restore this backup";
            RefusalText = "Part of it couldn't be read. Nothing was changed.";
            IsConfirming = false;
            IsRefused = true;
        }
    }

    [RelayCommand(CanExecute = nameof(CanClose))]
    private void Close() => _close();

    /// <summary>Android's back while a backup or restore runs does nothing; otherwise the shell closes the sheet.</summary>
    public bool CloseOnBack() => !CanClose;
}
