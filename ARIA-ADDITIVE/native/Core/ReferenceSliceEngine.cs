using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using Aria.Additive.Contracts;

namespace Aria.Additive.Core;

// A real CLI integration restricted to one public synthetic model and one immutable reference profile.
// User/industrial models must wait for restricted identity, egress policy and approved equipment profiles.
public sealed class ReferenceSliceEngine(SessionModels models, ReferenceArtifactStore artifacts,
    ContainedProcessRunner runner, string slicerRoot, string manifestPath, string profilePath, string jobsRoot) : ISliceEngine
{
    public const string SlicerVersion = "2.9.6";
    public const string ModelSha256 = "1f51b10e42b397aa96eb77bb3ed5c99a92cc24df7dfd166d24b27b59df746c86";
    public const string ProfileSha256 = "df2702c8561cea10674b9a2894b285212c3202dbc0e22a9db4525a9c0bdc67b3";
    public const string ManifestSha256 = "cc6c7dbde778c83babe27a261c23b6a0438e84a8473230f5f34299ce10aa92e0";
    private readonly SemaphoreSlim _active = new(1, 1);

    public Task<SliceArtifact> SliceAsync(SliceRequest request, CancellationToken cancellationToken) =>
        SliceAsync(request, null, cancellationToken);

    public async Task<SliceArtifact> SliceAsync(SliceRequest request, IProgress<ReferenceSliceProgress>? progress, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Windows reference bench only.");
        if (!await _active.WaitAsync(0, cancellationToken).ConfigureAwait(false))
            throw new PolicyException("SLICE_BUSY", "Стендовый слайсер уже занят.");
        byte[]? input = null;
        byte[]? output = null;
        byte[]? profile = null;
        string? job = null;
        try
        {
            progress?.Report(new(5, "Проверка учебной модели и фиксированного профиля"));
            var owned = models.GetGeometry(request.Model.ModelId);
            if (request.RunId == Guid.Empty || request.Model.Sha256 != ModelSha256 || owned.Sha256 != ModelSha256 ||
                request.Model.Geometry.ModelId != owned.ModelId || request.Model.Geometry.Sha256 != owned.Sha256)
                throw new PolicyException("REFERENCE_MODEL_ONLY", "Настоящий CLI пока разрешён только для учебного flange.stl.");
            if (request.Profile.Id != "reference-fff" || request.Profile.Sha256 != ProfileSha256 ||
                request.Profile.PrinterId != "reference-fff" || request.Profile.MaterialId != "reference-pla" ||
                !string.Equals(request.Profile.InternalPath, profilePath, StringComparison.OrdinalIgnoreCase))
                throw new PolicyException("REFERENCE_PROFILE_ONLY", "Разрешён только фиксированный стендовый профиль.");
            RequireLocalDirectory(slicerRoot);
            RequireLocalDirectory(Path.GetDirectoryName(profilePath)!);
            RequireLocalDirectory(Path.GetDirectoryName(manifestPath)!);
            var manifestFile = ProcessPolicy.RequireRegularFile(Path.GetDirectoryName(manifestPath)!, manifestPath);
            using var manifestStream = new FileStream(manifestFile, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (manifestStream.Length > 512 * 1024) throw new PolicyException("MANIFEST_INCOMPLETE", "Лимит манифеста.");
            await ProcessPolicy.VerifyHashAsync(manifestFile, ManifestSha256, cancellationToken).ConfigureAwait(false);
            var manifest = await JsonSerializer.DeserializeAsync<Dictionary<string, string>>(manifestStream,
                cancellationToken: cancellationToken).ConfigureAwait(false) ?? throw new PolicyException("MANIFEST_INCOMPLETE", "Нет манифеста.");
            var executable = Path.Combine(slicerRoot, "prusa-slicer-console.exe");
            var expectedFiles = manifest.Keys.Select(path => Path.GetFullPath(Path.Combine(slicerRoot, path)))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            // Reject additional local DLLs/resources; this is integrity checking, not a system-DLL sandbox.
            foreach (var path in EnumerateTree(slicerRoot))
            {
                if (File.Exists(path) && !expectedFiles.Contains(path))
                    throw new PolicyException("BUNDLE_EXTRA_FILE", "В комплекте слайсера есть посторонний файл.");
            }
            using var binaryLease = await ProgramLease.OpenAsync(new(executable, manifest), manifest.Keys, cancellationToken).ConfigureAwait(false);
            progress?.Report(new(25, "Целостность комплекта PrusaSlicer проверена"));
            var trustedProfile = ProcessPolicy.RequireRegularFile(Path.GetDirectoryName(profilePath)!, profilePath);
            using var profileStream = new FileStream(trustedProfile, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (profileStream.Length is 0 or > 16 * 1024) throw new PolicyException("REFERENCE_PROFILE_ONLY", "Лимит профиля.");
            profile = new byte[checked((int)profileStream.Length)];
            await profileStream.ReadExactlyAsync(profile, cancellationToken).ConfigureAwait(false);
            if (Convert.ToHexStringLower(SHA256.HashData(profile)) != ProfileSha256)
                throw new PolicyException("HASH_MISMATCH", "Стендовый профиль изменён.");
            input = models.CopyContent(owned.ModelId);
            if (Convert.ToHexStringLower(SHA256.HashData(input)) != ModelSha256)
                throw new PolicyException("HASH_MISMATCH", "Учебная модель изменена.");
            RequireLocalDirectory(Path.GetDirectoryName(jobsRoot)!);
            Directory.CreateDirectory(jobsRoot);
            RequireLocalDirectory(jobsRoot);
            ProtectDirectory(jobsRoot);
            job = Path.Combine(jobsRoot, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(job);
            ProtectDirectory(job);
            var config = Path.Combine(job, "config");
            Directory.CreateDirectory(config);
            var inputPath = Path.Combine(job, "model.stl");
            var stagedProfile = Path.Combine(job, "profile.ini");
            var outputPath = Path.Combine(job, "result.gcode");
            await File.WriteAllBytesAsync(inputPath, input, cancellationToken).ConfigureAwait(false);
            await File.WriteAllBytesAsync(stagedProfile, profile, cancellationToken).ConfigureAwait(false);
            // Hold the staged inputs against write/delete, including throughout execution.
            using (await ProgramLease.OpenAsync(new(inputPath, new Dictionary<string, string> {
                ["model.stl"] = ModelSha256, ["profile.ini"] = ProfileSha256
            }), ["model.stl", "profile.ini"], cancellationToken).ConfigureAwait(false))
            {
                progress?.Report(new(45, "PrusaSlicer CLI: расчёт траекторий"));
                var basic = ProcessPolicy.SlicerCommand(executable, job, inputPath, stagedProfile, outputPath);
                var launch = basic with { Arguments = ["--datadir", config, "--config-compatibility", "disable", "--threads", "2", .. basic.Arguments] };
                var result = await runner.RunAsync(launch, new(TimeSpan.FromSeconds(90)), cancellationToken).ConfigureAwait(false);
                try
                {
                    if (result.ExitCode != 0) throw new PolicyException("SLICER_EXIT", "PrusaSlicer завершился с ошибкой; артефакт не опубликован.");
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(result.StandardOutput);
                    CryptographicOperations.ZeroMemory(result.StandardError);
                }
                progress?.Report(new(75, "CLI завершён; проверка G-кода"));
                ProcessPolicy.RequireRegularFile(job, outputPath);
                using var outputStream = new FileStream(outputPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (outputStream.Length is 0 or > ReferenceGcodeValidator.MaximumBytes)
                    throw new PolicyException("GCODE_REJECTED", "Лимит G-кода.");
                output = new byte[checked((int)outputStream.Length)];
                await outputStream.ReadExactlyAsync(output, cancellationToken).ConfigureAwait(false);
                ReferenceGcodeValidator.Inspect(output);
            }
            DeleteJob(jobsRoot, job);
            job = null;
            progress?.Report(new(95, "G-код проверен; временные файлы удалены"));
            cancellationToken.ThrowIfCancellationRequested();
            return artifacts.Add(request.RunId, owned.ModelId, owned.Sha256, output);
        }
        finally
        {
            try
            {
                if (input is not null) CryptographicOperations.ZeroMemory(input);
                if (profile is not null) CryptographicOperations.ZeroMemory(profile);
                if (output is not null) CryptographicOperations.ZeroMemory(output);
                if (job is not null) DeleteJob(jobsRoot, job);
            }
            finally { _active.Release(); }
        }
    }

    private static void RequireLocalDirectory(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            path[Path.GetPathRoot(path)!.Length..].Contains(':') || new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Network)
            throw new PolicyException("PATH_DENIED", "Требуется локальная рабочая папка.");
        for (var current = new DirectoryInfo(path); current is not null; current = current.Parent)
            if (!current.Exists || (current.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new PolicyException("PATH_DENIED", "Рабочая папка отсутствует или содержит ссылку.");
    }

    private static void ProtectDirectory(string path)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        using var identity = WindowsIdentity.GetCurrent();
        var user = identity.User ?? throw new PolicyException("PATH_DENIED", "Не определён SID пользователя.");
        var acl = new DirectorySecurity();
        acl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        acl.SetOwner(user);
        foreach (var sid in new[] { user, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null) })
            acl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(path).SetAccessControl(acl);
    }

    private static void DeleteJob(string root, string path)
    {
        RequireLocalDirectory(root);
        RequireLocalDirectory(path);
        if (Path.GetDirectoryName(Path.GetFullPath(path)) != Path.GetFullPath(root) ||
            !Guid.TryParseExact(Path.GetFileName(path), "N", out _))
            throw new PolicyException("PATH_DENIED", "Неверная папка очистки задания.");
        foreach (var _ in EnumerateTree(path)) { }
        Directory.Delete(path, recursive: true);
    }

    private static IEnumerable<string> EnumerateTree(string root)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        var count = 0;
        while (pending.TryPop(out var folder))
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(folder))
            {
                var attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new PolicyException("REPARSE_DENIED", "Переход по ссылке запрещён.");
                if (++count > 4096) throw new PolicyException("FILE_QUOTA", "Превышен лимит файлов рабочей области.");
                if ((attributes & FileAttributes.Directory) != 0) pending.Push(entry);
                yield return entry;
            }
        }
    }
}

public sealed record ReferenceSliceProgress(double Progress, string Message);
