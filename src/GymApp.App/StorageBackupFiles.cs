using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using GymApp.App.ViewModels;

namespace GymApp.App;

/// <summary>Backup files through the system's save and open screens (0.28.0): Avalonia's storage provider, which is the
/// Files document picker on iOS and the Storage Access Framework on Android (iCloud Drive, Google Drive, Downloads). Shared
/// by every head; the window's provider comes from <see cref="GymApplication.Storage"/>.</summary>
public sealed class StorageBackupFiles(Func<IStorageProvider?> storage) : IBackupFiles
{
    public async Task<Stream?> CreateAsync(string suggestedName)
    {
        if (storage() is not { CanSave: true } provider) throw new NotSupportedException("This device can't save files.");
        var file = await provider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save backup",
            SuggestedFileName = suggestedName,
            DefaultExtension = Services.BackupService.Extension.TrimStart('.'),
            ShowOverwritePrompt = true,
        });
        return file is null ? null : await file.OpenWriteAsync();
    }

    public async Task<Stream?> OpenAsync()
    {
        if (storage() is not { CanOpen: true } provider) throw new NotSupportedException("This device can't open files.");
        // No file type filter: iOS doesn't know the .gainstreak type, and the file is checked when it's read anyway
        var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Restore from a file", AllowMultiple = false });
        return files.Count == 0 ? null : await files[0].OpenReadAsync();
    }
}
