using System.Security.Cryptography;
using Aria.Additive.Contracts;

namespace Aria.Additive.Core;

public sealed record ImportedModel(Guid ModelId, string Name, string Sha256, GeometryReport Geometry);

public sealed class SessionModels : IDisposable
{
    public const int MaximumBytes = StlModelValidator.MaximumBytes;
    private sealed record StoredModel(ImportedModel Metadata, byte[] Bytes);
    private readonly Dictionary<Guid, StoredModel> _models = [];
    private readonly SemaphoreSlim _imports = new(1, 1);
    private readonly IModelValidator _validator = new StlModelValidator();
    private readonly object _sync = new();
    private bool _disposed;

    public async Task<ImportedModel> ImportAsync(string displayName, byte[] content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Length is 0 or > MaximumBytes || string.IsNullOrWhiteSpace(displayName) ||
            Path.GetExtension(displayName).ToLowerInvariant() != ".stl")
            throw new PolicyException("MODEL_REJECTED", "Нужен STL размером до 5 МиБ.");
        if (!await _imports.WaitAsync(0, cancellationToken).ConfigureAwait(false))
            throw new PolicyException("MODEL_BUSY", "Предыдущая модель ещё проверяется.");
        byte[]? copy = null;
        try
        {
            lock (_sync) ObjectDisposedException.ThrowIf(_disposed, this);
            copy = content.ToArray();
            var hash = Convert.ToHexStringLower(SHA256.HashData(copy));
            cancellationToken.ThrowIfCancellationRequested();
            lock (_sync)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                var existing = _models.Values.FirstOrDefault(model => model.Metadata.Sha256 == hash);
                if (existing is not null) return CopyMetadata(existing.Metadata);
                if (_models.Count >= 8) throw new PolicyException("MODEL_QUOTA", "Достигнут лимит моделей сеанса. Перезапустите приложение.");
            }
            var id = Guid.NewGuid();
            using var stream = new MemoryStream(copy, writable: false);
            var validated = await _validator.ValidateAsync(id, stream, cancellationToken).ConfigureAwait(false);
            if (validated.ModelId != id || validated.Sha256 != hash || validated.Geometry.ModelId != id || validated.Geometry.Sha256 != hash)
                throw new PolicyException("MODEL_REJECTED", "Проверка модели вернула несогласованный результат.");
            cancellationToken.ThrowIfCancellationRequested();
            var name = Path.GetFileName(displayName);
            if (name.Length > 180) name = name[..176] + ".stl";
            var result = new ImportedModel(id, name, hash, validated.Geometry);
            lock (_sync)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                cancellationToken.ThrowIfCancellationRequested();
                _models.Add(id, new(result, copy));
                copy = null;
                return CopyMetadata(result);
            }
        }
        finally
        {
            if (copy is not null) CryptographicOperations.ZeroMemory(copy);
            _imports.Release();
        }
    }

    public bool Contains(Guid modelId)
    {
        lock (_sync) return !_disposed && _models.ContainsKey(modelId);
    }

    public byte[] CopyContent(Guid modelId)
    {
        lock (_sync) return RequireModel(modelId).Bytes.ToArray();
    }

    public GeometryReport GetGeometry(Guid modelId)
    {
        lock (_sync) return CopyGeometry(RequireModel(modelId).Metadata.Geometry);
    }

    private StoredModel RequireModel(Guid modelId) => !_disposed && _models.TryGetValue(modelId, out var model) ? model :
        throw new PolicyException("MODEL_NOT_OWNED", "Модель не принадлежит текущему сеансу.");
    private static GeometryReport CopyGeometry(GeometryReport report) => report with {
        DimensionsMm = report.DimensionsMm.ToArray(), Warnings = report.Warnings.ToArray()
    };
    private static ImportedModel CopyMetadata(ImportedModel model) => model with { Geometry = CopyGeometry(model.Geometry) };

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var model in _models.Values) CryptographicOperations.ZeroMemory(model.Bytes);
            _models.Clear();
        }
    }
}
