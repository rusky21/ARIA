using System.Security.Cryptography;
using Aria.Additive.Contracts;

namespace Aria.Additive.Core;

public sealed class ReferenceArtifactExporter(RunCoordinator runs)
{
    // Destination is chosen by a host SaveFileDialog (or the built-in synthetic smoke), never renderer input.
    public async Task<SliceArtifact> SaveAsync(ExportArtifactRequest request, string destination, CancellationToken cancellationToken)
    {
        if (!Path.IsPathFullyQualified(destination) || destination.StartsWith(@"\\", StringComparison.Ordinal) ||
            destination[Path.GetPathRoot(destination)!.Length..].Contains(':') ||
            !destination.EndsWith(".gcode", StringComparison.OrdinalIgnoreCase) ||
            new DriveInfo(Path.GetPathRoot(destination)!).DriveType == DriveType.Network)
            throw new PolicyException("PATH_DENIED", "Выберите локальный файл .gcode.");
        for (var directory = new DirectoryInfo(Path.GetDirectoryName(destination)!); directory is not null; directory = directory.Parent)
            if (!directory.Exists || (directory.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new PolicyException("PATH_DENIED", "Каталог экспорта содержит ссылку или недоступен.");
        if (File.Exists(destination) && (File.GetAttributes(destination) & FileAttributes.ReparsePoint) != 0)
            throw new PolicyException("PATH_DENIED", "Экспорт по ссылке запрещён.");
        var snapshot = runs.CopyForExport(request);
        var temporary = Path.Combine(Path.GetDirectoryName(destination)!, ".aria-export-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            if (Convert.ToHexStringLower(SHA256.HashData(snapshot.Bytes)) != snapshot.Metadata.Sha256)
                throw new PolicyException("HASH_MISMATCH", "Нарушена целостность артефакта.");
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, useAsync: true))
            {
                await file.WriteAsync(snapshot.Bytes, cancellationToken).ConfigureAwait(false);
                await file.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
            cancellationToken.ThrowIfCancellationRequested();
            runs.CommitExport(request, () => File.Move(temporary, destination, overwrite: true));
            return snapshot.Metadata;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(snapshot.Bytes);
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
