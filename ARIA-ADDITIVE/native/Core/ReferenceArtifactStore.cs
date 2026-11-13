using System.Security.Cryptography;
using Aria.Additive.Contracts;

namespace Aria.Additive.Core;

// Per-session ownership. No physical queue consumes this store.
public sealed class ReferenceArtifactStore : IDisposable
{
    private readonly Dictionary<Guid, (SliceArtifact Metadata, byte[] Bytes)> _artifacts = [];
    private readonly object _sync = new();
    private bool _disposed;

    public SliceArtifact Add(Guid runId, Guid modelId, string modelSha256, byte[] bytes)
    {
        if (bytes.Length is 0 or > ReferenceGcodeValidator.MaximumBytes)
            throw new PolicyException("GCODE_REJECTED", "Лимит G-кода.");
        byte[]? copy = bytes.ToArray();
        try
        {
            ReferenceGcodeValidator.Inspect(copy);
            lock (_sync)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (_artifacts.Count >= 4 || _artifacts.Values.Sum(item => (long)item.Bytes.Length) + copy.Length > 32L * 1024 * 1024)
                    throw new PolicyException("ARTIFACT_QUOTA", "Достигнута RAM-квота стендовых артефактов.");
                if (runId == Guid.Empty || modelId == Guid.Empty || modelSha256 != ReferenceSliceEngine.ModelSha256 ||
                    _artifacts.Values.Any(item => item.Metadata.RunId == runId))
                    throw new PolicyException("ARTIFACT_REJECTED", "Недопустимая привязка стендового артефакта.");
                var metadata = new SliceArtifact(Guid.NewGuid(), modelId, runId,
                    Convert.ToHexStringLower(SHA256.HashData(copy)), copy.Length, ReferenceSliceEngine.SlicerVersion,
                    ReferenceSliceEngine.ProfileSha256, modelSha256, "reference-only");
                _artifacts.Add(metadata.ArtifactId, (metadata, copy));
                copy = null;
                return metadata;
            }
        }
        finally { if (copy is not null) CryptographicOperations.ZeroMemory(copy); }
    }

    public byte[] CopyContent(Guid id)
    {
        lock (_sync)
        {
            if (_disposed || !_artifacts.TryGetValue(id, out var artifact))
                throw new PolicyException("ARTIFACT_NOT_OWNED", "Артефакт не принадлежит текущему сеансу.");
            return artifact.Bytes.ToArray();
        }
    }

    public SliceArtifact GetMetadata(Guid id)
    {
        lock (_sync)
            return !_disposed && _artifacts.TryGetValue(id, out var artifact) ? artifact.Metadata :
                throw new PolicyException("ARTIFACT_NOT_OWNED", "Артефакт не принадлежит текущему сеансу.");
    }

    public void RemoveRun(Guid runId)
    {
        lock (_sync)
            foreach (var id in _artifacts.Where(item => item.Value.Metadata.RunId == runId).Select(item => item.Key).ToArray())
            {
                CryptographicOperations.ZeroMemory(_artifacts[id].Bytes);
                _artifacts.Remove(id);
            }
    }

    public void Clear()
    {
        lock (_sync)
        {
            foreach (var artifact in _artifacts.Values) CryptographicOperations.ZeroMemory(artifact.Bytes);
            _artifacts.Clear();
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var artifact in _artifacts.Values) CryptographicOperations.ZeroMemory(artifact.Bytes);
            _artifacts.Clear();
        }
    }
}
