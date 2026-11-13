using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aria.Additive.Contracts;

namespace Aria.Additive.Core;

public sealed class ProfileCatalog : IProfileCatalog
{
    public const int MaximumManifestBytes = 128 * 1024;
    public const int MaximumProfileBytes = 16 * 1024;
    private const string CatalogCode = "CATALOG_REJECTED";
    private const string ProfileCode = "PROFILE_REJECTED";
    private readonly string root;
    private readonly CatalogSnapshot snapshot;
    private readonly Dictionary<string, PrinterDescriptor> printers;
    private readonly Dictionary<string, MaterialDescriptor> materials;
    private readonly Dictionary<(string PrinterId, string MaterialId), ProfileEntry> profiles;

    public ProfileCatalog(string root, string expectedManifestSha256)
    {
        try
        {
            this.root = RequireRoot(root);
            if (!IsHash(expectedManifestSha256)) throw CatalogError();
            var manifestPath = RequireFile(Path.Combine(this.root, "catalog.json"));
            using var stream = OpenRead(manifestPath, CatalogCode);
            RequireFile(manifestPath);
            var content = ReadBounded(stream, MaximumManifestBytes, CatalogCode);
            VerifyHash(content, expectedManifestSha256, CatalogCode);
            using var document = JsonDocument.Parse(content, new JsonDocumentOptions { MaxDepth = 12 });
            RejectDuplicates(document.RootElement);
            var manifest = ParseManifest(document.RootElement);
            snapshot = manifest.Snapshot;
            printers = snapshot.Printers.ToDictionary(item => item.Id, StringComparer.Ordinal);
            materials = snapshot.Materials.ToDictionary(item => item.Id, StringComparer.Ordinal);
            profiles = new();
            foreach (var printer in snapshot.Printers)
                if (printer.MaterialIds.Any(id => !materials.ContainsKey(id))) throw CatalogError();
            foreach (var entry in manifest.Profiles)
            {
                var descriptor = entry.Descriptor;
                if (!printers.TryGetValue(descriptor.PrinterId, out var printer) ||
                    !materials.TryGetValue(descriptor.MaterialId, out var material) ||
                    !printer.MaterialIds.Contains(descriptor.MaterialId, StringComparer.Ordinal) ||
                    !profiles.TryAdd((descriptor.PrinterId, descriptor.MaterialId), entry))
                    throw CatalogError();
                ReadProfile(entry, material);
            }
            foreach (var printer in snapshot.Printers)
                if (printer.MaterialIds.Any(materialId => !profiles.ContainsKey((printer.Id, materialId))))
                    throw CatalogError();
        }
        catch (JsonException) { throw CatalogError(); }
        catch (Exception error) when (IsFileError(error)) { throw CatalogError(); }
    }

    public CatalogSnapshot GetSnapshot() => snapshot with
    {
        Printers = snapshot.Printers.Select(printer => printer with
        {
            BuildVolumeMm = [.. printer.BuildVolumeMm], MaterialIds = [.. printer.MaterialIds]
        }).ToArray(),
        Materials = [.. snapshot.Materials],
        Profiles = [.. snapshot.Profiles]
    };

    public async Task<ProfileResolution> ResolveAsync(RunRequest request, GeometryReport geometry,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(geometry);
        if (!request.UnitsConfirmed)
            throw new PolicyException("UNITS_UNCONFIRMED", "Подтвердите, что размеры STL заданы в миллиметрах.");
        RequireGeometry(request, geometry);
        if (request.PrinterId is null || request.MaterialId is null ||
            !printers.TryGetValue(request.PrinterId, out var printer) ||
            !materials.TryGetValue(request.MaterialId, out var material) ||
            !printer.MaterialIds.Contains(request.MaterialId, StringComparer.Ordinal) ||
            !profiles.TryGetValue((request.PrinterId, request.MaterialId), out var profile))
            throw new PolicyException(ProfileCode, "Для выбранного принтера и материала нет разрешённого учебного профиля.");
        for (var axis = 0; axis < 3; axis++)
            if (geometry.DimensionsMm[axis] > printer.BuildVolumeMm[axis])
                throw new PolicyException("BUILD_VOLUME_EXCEEDED", "Модель превышает область построения по исходным осям; автоматический поворот не выполняется.");
        var parameters = await ReadProfileAsync(profile, material, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        var warnings = new List<string>
        {
            "Учебный профиль не утверждён для реального оборудования; результат остаётся демонстрационным.",
            "Размеры текущего файла интерпретированы в миллиметрах по подтверждению пользователя; подбор профиля не поворачивает и не ремонтирует сетку.",
            "Проверка рёбер не подтверждает полную технологическую пригодность модели."
        };
        if (geometry.HasSelfIntersections is null)
            warnings.Add("Самопересечения не проверены.");
        return new ProfileResolution(request.ModelId, geometry.Sha256, profile.Descriptor.Id,
            profile.Descriptor.Version, profile.Descriptor.Sha256, snapshot.Version, printer.Id, material.Id,
            true, profile.Descriptor.Source, true, [.. printer.BuildVolumeMm], parameters.LayerHeightMm,
            parameters.InfillPercent, parameters.NozzleTemperatureC, parameters.BedTemperatureC, [.. warnings]);
    }

    private static void RequireGeometry(RunRequest request, GeometryReport geometry)
    {
        var topology = geometry.Topology;
        if (request.ModelId == Guid.Empty || geometry.ModelId != request.ModelId || !IsHash(geometry.Sha256) ||
            geometry.TriangleCount is <= 0 or > StlModelValidator.MaximumTriangles ||
            geometry.DimensionsMm is not { Length: 3 } ||
            geometry.DimensionsMm.Any(value => !double.IsFinite(value) || value <= 0 || value > 20_000) ||
            geometry.Format is not ("binary" or "ascii") || geometry.Units is not ("assumed-mm" or "mm") ||
            geometry.HasSelfIntersections is true || geometry.Watertight is false || topology is null ||
            !topology.ClosedEdgeManifold || topology.BoundaryEdgeCount != 0 ||
            topology.NonManifoldEdgeCount != 0 || topology.InconsistentWindingEdgeCount != 0)
            throw new PolicyException("GEOMETRY_REJECTED", "Геометрия не соответствует ограниченному маршруту подготовки: нужны положительные размеры и согласованная замкнутая сетка рёбер.");
    }

    private ProfileParameters ReadProfile(ProfileEntry profile, MaterialDescriptor material)
    {
        var path = RequireFile(Path.Combine(root, profile.FileName.Replace('/', Path.DirectorySeparatorChar)), ProfileCode);
        using var stream = OpenRead(path, ProfileCode);
        RequireFile(path, ProfileCode);
        var content = ReadBounded(stream, MaximumProfileBytes, ProfileCode);
        VerifyHash(content, profile.Descriptor.Sha256, ProfileCode);
        return ParseProfile(content, material);
    }

    private async Task<ProfileParameters> ReadProfileAsync(ProfileEntry profile, MaterialDescriptor material,
        CancellationToken token)
    {
        var path = RequireFile(Path.Combine(root, profile.FileName.Replace('/', Path.DirectorySeparatorChar)), ProfileCode);
        await using var stream = OpenRead(path, ProfileCode);
        RequireFile(path, ProfileCode);
        byte[] content;
        try
        {
            if (stream.Length is <= 0 or > MaximumProfileBytes) throw ProfileError();
            var buffer = new byte[MaximumProfileBytes + 1];
            var length = 0;
            while (true)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(length), token).ConfigureAwait(false);
                length += read;
                if (length > MaximumProfileBytes) throw ProfileError();
                if (read == 0) break;
            }
            content = buffer[..length];
        }
        catch (Exception error) when (IsFileError(error)) { throw ProfileError(); }
        token.ThrowIfCancellationRequested();
        VerifyHash(content, profile.Descriptor.Sha256, ProfileCode);
        return ParseProfile(content, material);
    }

    private static ProfileParameters ParseProfile(byte[] content, MaterialDescriptor material)
    {
        if (content.Any(value => value > 127 || (value < 32 && value is not (9 or 10 or 13)))) throw ProfileError();
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var raw in Encoding.ASCII.GetString(content).Split('\n'))
        {
            var line = raw.Trim(' ', '\t', '\r');
            if (line.Length == 0) continue;
            if (line.Length > 128) throw ProfileError();
            var separator = line.IndexOf('=');
            if (separator < 1 || line.LastIndexOf('=') != separator) throw ProfileError();
            var key = line[..separator].Trim(' ', '\t');
            var value = line[(separator + 1)..].Trim(' ', '\t');
            if (key is not ("layer_height" or "fill_density" or "temperature" or "bed_temperature") ||
                !values.TryAdd(key, value)) throw ProfileError();
        }
        if (values.Count != 4) throw ProfileError();
        var layer = ParseDecimal(values["layer_height"]);
        var fill = values["fill_density"];
        if (!fill.EndsWith('%')) throw ProfileError();
        var infill = ParseDecimal(fill[..^1]);
        var nozzle = ParseInteger(values["temperature"]);
        var bed = ParseInteger(values["bed_temperature"]);
        if (layer is <= 0 or > 1 || infill is < 0 or > 100 || nozzle is < 1 or > 350 || bed is < 0 or > 150 ||
            nozzle < material.MinimumNozzleTemperatureC || nozzle > material.MaximumNozzleTemperatureC ||
            bed < material.MinimumBedTemperatureC || bed > material.MaximumBedTemperatureC)
            throw ProfileError();
        return new(layer, infill, nozzle, bed);
    }

    private static double ParseDecimal(string value)
    {
        if (value.Length is 0 or > 16 || value.Any(character => character is not (>= '0' and <= '9') and not '.') ||
            value.Count(character => character == '.') > 1 || value[0] == '.' || value[^1] == '.' ||
            !double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) ||
            !double.IsFinite(number)) throw ProfileError();
        return number;
    }

    private static int ParseInteger(string value)
    {
        if (value.Length is 0 or > 4 || value.Any(character => character is < '0' or > '9') ||
            !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)) throw ProfileError();
        return number;
    }

    private static Manifest ParseManifest(JsonElement element)
    {
        RequireFields(element, "schemaVersion", "catalogId", "version", "simulated", "printers", "materials", "profiles");
        if (Integer(element, "schemaVersion") != 1) throw CatalogError();
        RequireSimulated(element);
        var catalogId = Id(element, "catalogId");
        var version = Version(element);
        var printers = Array(element, "printers", 16).Select(ParsePrinter).ToArray();
        var materials = Array(element, "materials", 32).Select(ParseMaterial).ToArray();
        var profiles = Array(element, "profiles", 64).Select(ParseProfileEntry).ToArray();
        RequireUnique(printers.Select(printer => printer.Id));
        RequireUnique(materials.Select(material => material.Id));
        RequireUnique(profiles.Select(profile => profile.Descriptor.Id));
        return new(new CatalogSnapshot(1, catalogId, version, true, printers, materials,
            profiles.Select(profile => profile.Descriptor).ToArray()), profiles);
    }

    private static PrinterDescriptor ParsePrinter(JsonElement element)
    {
        RequireFields(element, "id", "name", "buildVolumeMm", "materialIds", "simulated");
        RequireSimulated(element);
        var dimensions = Array(element, "buildVolumeMm", 3);
        if (dimensions.Length != 3) throw CatalogError();
        var volume = dimensions.Select(item => item.ValueKind == JsonValueKind.Number && item.TryGetDouble(out var value) && double.IsFinite(value) &&
            value is > 0 and <= 10_000 ? value : throw CatalogError()).ToArray();
        var materialIds = Array(element, "materialIds", 32).Select(item => RequireId(String(item, 64))).ToArray();
        RequireUnique(materialIds);
        return new(Id(element, "id"), Text(element, "name", 160), volume, materialIds, true);
    }

    private static MaterialDescriptor ParseMaterial(JsonElement element)
    {
        RequireFields(element, "id", "name", "minimumNozzleTemperatureC", "maximumNozzleTemperatureC",
            "minimumBedTemperatureC", "maximumBedTemperatureC", "simulated");
        RequireSimulated(element);
        var minimumNozzle = Integer(element, "minimumNozzleTemperatureC");
        var maximumNozzle = Integer(element, "maximumNozzleTemperatureC");
        var minimumBed = Integer(element, "minimumBedTemperatureC");
        var maximumBed = Integer(element, "maximumBedTemperatureC");
        if (minimumNozzle < 1 || maximumNozzle > 350 || minimumNozzle > maximumNozzle || minimumBed < 0 ||
            maximumBed > 150 || minimumBed > maximumBed) throw CatalogError();
        return new(Id(element, "id"), Text(element, "name", 160), minimumNozzle, maximumNozzle,
            minimumBed, maximumBed, true);
    }

    private static ProfileEntry ParseProfileEntry(JsonElement element)
    {
        RequireFields(element, "id", "version", "sha256", "printerId", "materialId", "simulated", "source", "fileName");
        RequireSimulated(element);
        var id = Id(element, "id");
        var hash = Text(element, "sha256", 64);
        if (!IsHash(hash)) throw CatalogError();
        var fileName = Text(element, "fileName", 128);
        if (!string.Equals(fileName, $"profiles/{id}.ini", StringComparison.Ordinal)) throw CatalogError();
        return new(new ProfileDescriptor(id, Version(element), hash, Id(element, "printerId"),
            Id(element, "materialId"), true, Text(element, "source", 160)), fileName);
    }

    private static void RequireFields(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object) throw CatalogError();
        var found = element.EnumerateObject().Select(property => property.Name).ToArray();
        if (found.Length != names.Length || found.Any(name => !names.Contains(name, StringComparer.Ordinal)))
            throw CatalogError();
    }

    private static JsonElement[] Array(JsonElement element, string name, int maximum)
    {
        var value = element.GetProperty(name);
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() is 0 || value.GetArrayLength() > maximum)
            throw CatalogError();
        return value.EnumerateArray().ToArray();
    }

    private static string Text(JsonElement element, string name, int maximum) => String(element.GetProperty(name), maximum);

    private static string String(JsonElement element, int maximum)
    {
        if (element.ValueKind != JsonValueKind.String) throw CatalogError();
        var value = element.GetString();
        if (string.IsNullOrWhiteSpace(value) || value.Length > maximum || value.Any(char.IsControl)) throw CatalogError();
        return value;
    }

    private static string Id(JsonElement element, string name) => RequireId(Text(element, name, 64));

    private static string RequireId(string value)
    {
        if (value.Length is 0 or > 64 || value[0] is not (>= 'a' and <= 'z') and not (>= '0' and <= '9') ||
            value.Any(character => character is not (>= 'a' and <= 'z') and not (>= '0' and <= '9') and not '-'))
            throw CatalogError();
        return value;
    }

    private static string Version(JsonElement element)
    {
        var value = Text(element, "version", 32);
        var parts = value.Split('.');
        if (parts.Length != 3 || parts.Any(part => part.Length is 0 or > 9 || (part.Length > 1 && part[0] == '0') ||
            part.Any(character => character is < '0' or > '9'))) throw CatalogError();
        return value;
    }

    private static int Integer(JsonElement element, string name)
    {
        var value = element.GetProperty(name);
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var number)) throw CatalogError();
        return number;
    }

    private static void RequireSimulated(JsonElement element)
    {
        if (element.GetProperty("simulated").ValueKind != JsonValueKind.True) throw CatalogError();
    }

    private static void RequireUnique(IEnumerable<string> ids)
    {
        var unique = new HashSet<string>(StringComparer.Ordinal);
        if (ids.Any(id => !unique.Add(id))) throw CatalogError();
    }

    private static void RejectDuplicates(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var found = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!found.Add(property.Name)) throw CatalogError();
                RejectDuplicates(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray()) RejectDuplicates(item);
    }

    private static string RequireRoot(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value) || value.StartsWith(@"\\", StringComparison.Ordinal) ||
            value.Contains('\0') || value.Replace('/', '\\').Split('\\').Any(part => part is "." or "..")) throw CatalogError();
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(value));
        var pathRoot = Path.GetPathRoot(full) ?? throw CatalogError();
        if (full.StartsWith(@"\\", StringComparison.Ordinal) || full[pathRoot.Length..].Contains(':') ||
            new DriveInfo(pathRoot).DriveType == DriveType.Network || !Directory.Exists(full)) throw CatalogError();
        RequireNoReparse(full, directory: true);
        return full;
    }

    private string RequireFile(string value, string missingFileCode = CatalogCode)
    {
        try
        {
            var full = Path.GetFullPath(value);
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                Path.GetRelativePath(root, full).Contains(':')) throw CatalogError();
            RequireNoReparse(Path.GetDirectoryName(full) ?? throw CatalogError(), directory: true);
            try { RequireNoReparse(full, directory: false); }
            catch (FileNotFoundException) { throw Error(missingFileCode); }
            return full;
        }
        catch (Exception error) when (IsFileError(error)) { throw CatalogError(); }
    }

    private static void RequireNoReparse(string full, bool directory)
    {
        var current = full;
        var first = true;
        while (true)
        {
            var attributes = File.GetAttributes(current);
            if ((attributes & FileAttributes.ReparsePoint) != 0 ||
                ((attributes & FileAttributes.Directory) != 0) != (!first || directory)) throw CatalogError();
            var parent = Path.GetDirectoryName(current);
            if (parent is null || string.Equals(current, parent, StringComparison.OrdinalIgnoreCase)) break;
            current = parent;
            first = false;
        }
    }

    private static FileStream OpenRead(string path, string code)
    {
        try { return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read); }
        catch (Exception error) when (IsFileError(error)) { throw Error(code); }
    }

    private static byte[] ReadBounded(FileStream stream, int maximum, string code)
    {
        try
        {
            if (stream.Length <= 0 || stream.Length > maximum) throw Error(code);
            var buffer = new byte[maximum + 1];
            var length = 0;
            while (true)
            {
                var read = stream.Read(buffer, length, buffer.Length - length);
                length += read;
                if (length > maximum) throw Error(code);
                if (read == 0) break;
            }
            return buffer[..length];
        }
        catch (Exception error) when (IsFileError(error)) { throw Error(code); }
    }

    private static bool IsHash(string? value) => value is { Length: 64 } &&
        value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static void VerifyHash(byte[] content, string expected, string code)
    {
        if (!IsHash(expected) || !CryptographicOperations.FixedTimeEquals(SHA256.HashData(content), Convert.FromHexString(expected)))
            throw Error(code);
    }

    private static bool IsFileError(Exception error) => error is IOException or UnauthorizedAccessException or
        ArgumentException or NotSupportedException;

    private static PolicyException CatalogError() => Error(CatalogCode);
    private static PolicyException ProfileError() => Error(ProfileCode);
    private static PolicyException Error(string code) => new(code, code == CatalogCode
        ? "Локальный каталог не прошёл проверку целостности, структуры или разрешённого пути."
        : "Учебный профиль не прошёл проверку целостности, совместимости или разрешённых параметров.");

    private sealed record Manifest(CatalogSnapshot Snapshot, ProfileEntry[] Profiles);
    private sealed record ProfileEntry(ProfileDescriptor Descriptor, string FileName);
    private sealed record ProfileParameters(double LayerHeightMm, double InfillPercent, int NozzleTemperatureC, int BedTemperatureC);
}
