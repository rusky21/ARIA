using System.Security.Cryptography;

namespace Aria.Additive.Core;

public sealed record WorkerLaunch(string Executable, string[] Arguments, string WorkingDirectory);
public sealed record ProcessLimits(TimeSpan Timeout, long MaximumMemoryBytes = 768L * 1024 * 1024,
    int MaximumOutputBytes = 256 * 1024, uint MaximumProcesses = 4);
public sealed record ProcessOutcome(int ExitCode, byte[] StandardOutput, byte[] StandardError);

public static class ProcessPolicy
{
    public static string RequireRegularFile(string root, string candidate)
    {
        var absoluteRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        var full = Path.GetFullPath(candidate);
        if (!Path.IsPathFullyQualified(candidate) || full.StartsWith(@"\\", StringComparison.Ordinal) ||
            !full.StartsWith(absoluteRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new PolicyException("PATH_DENIED", "Файл находится вне разрешённой области.");
        var relative = Path.GetRelativePath(absoluteRoot, full);
        if (relative.Contains(':')) throw new PolicyException("PATH_DENIED", "Специальные пути запрещены.");
        var current = full;
        while (true)
        {
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new PolicyException("REPARSE_DENIED", "Ссылки на файлы и папки запрещены.");
            if (string.Equals(current, absoluteRoot, StringComparison.OrdinalIgnoreCase)) break;
            current = Path.GetDirectoryName(current) ?? throw new PolicyException("PATH_DENIED", "Неверный путь.");
        }
        if (!File.Exists(full)) throw new PolicyException("FILE_MISSING", "Файл не найден.");
        return full;
    }

    public static async Task VerifyHashAsync(string file, string expected, CancellationToken cancellationToken)
    {
        if (expected.Length != 64 || expected.Any(character => !Uri.IsHexDigit(character)))
            throw new PolicyException("HASH_INVALID", "Не задан ожидаемый SHA-256.");
        await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        var actual = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        if (!CryptographicOperations.FixedTimeEquals(actual, Convert.FromHexString(expected)))
            throw new PolicyException("HASH_MISMATCH", "Нарушена целостность компонента.");
    }

    public static WorkerLaunch SlicerCommand(string executable, string workingDirectory, string input, string profile, string output)
    {
        foreach (var path in new[] { executable, workingDirectory, input, profile, output })
            if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) || path.Contains('\0'))
                throw new PolicyException("PATH_DENIED", "Требуются локальные серверные пути.");
        if (Path.GetExtension(executable) != ".exe" || Path.GetExtension(input) != ".stl" ||
            Path.GetExtension(profile) != ".ini" || Path.GetExtension(output) != ".gcode")
            throw new PolicyException("TYPE_DENIED", "Недопустимый тип файла задания.");
        return new WorkerLaunch(executable, ["--load", profile, "--export-gcode", "--output", output, input], workingDirectory);
    }
}
