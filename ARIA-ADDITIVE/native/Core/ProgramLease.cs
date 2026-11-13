using System.Security.Cryptography;

namespace Aria.Additive.Core;

public sealed class ProgramLease : IDisposable
{
    private readonly List<FileStream> _files = [];

    public static async Task<ProgramLease> OpenAsync(VerifiedProgram program, IEnumerable<string> requiredFiles, CancellationToken cancellationToken)
    {
        var lease = new ProgramLease();
        try
        {
            var root = Path.GetDirectoryName(program.Executable) ?? throw new PolicyException("PATH_DENIED", "Не задан каталог компонента.");
            foreach (var name in requiredFiles.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!program.Files.TryGetValue(name, out var hash) || hash.Length != 64 || hash.Any(character => !Uri.IsHexDigit(character)))
                    throw new PolicyException("MANIFEST_INCOMPLETE", "Неполный манифест компонента.");
                var path = ProcessPolicy.RequireRegularFile(root, Path.Combine(root, name));
                var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                lease._files.Add(stream);
                var actual = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
                if (!CryptographicOperations.FixedTimeEquals(actual, Convert.FromHexString(hash)))
                    throw new PolicyException("HASH_MISMATCH", "Нарушена целостность компонента.");
            }
            return lease;
        }
        catch { lease.Dispose(); throw; }
    }

    public void Dispose()
    {
        foreach (var file in _files) file.Dispose();
        _files.Clear();
    }
}
