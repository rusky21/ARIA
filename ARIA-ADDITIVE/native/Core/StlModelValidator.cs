using System.Buffers;
using System.Buffers.Binary;
using System.Buffers.Text;
using System.Security.Cryptography;
using Aria.Additive.Contracts;

namespace Aria.Additive.Core;

public sealed class StlModelValidator : IModelValidator
{
    public const int MaximumBytes = 5 * 1024 * 1024;
    public const int MaximumTriangles = 100_000;
    public const double MaximumAbsoluteCoordinate = 10_000;
    public static readonly TimeSpan MaximumDuration = TimeSpan.FromSeconds(10);

    public async Task<ValidatedModel> ValidateAsync(Guid modelId, Stream content, CancellationToken cancellationToken)
    {
        if (modelId == Guid.Empty) throw new PolicyException("MODEL_REJECTED", "Не задан идентификатор модели.");
        ArgumentNullException.ThrowIfNull(content);
        if (!content.CanRead) throw FormatError();
        cancellationToken.ThrowIfCancellationRequested();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(MaximumDuration);
        var buffer = ArrayPool<byte>.Shared.Rent(MaximumBytes + 1);
        try
        {
            var length = 0;
            while (true)
            {
                deadline.Token.ThrowIfCancellationRequested();
                var read = await content.ReadAsync(buffer.AsMemory(length, Math.Min(65536, MaximumBytes + 1 - length)),
                    deadline.Token).ConfigureAwait(false);
                length += read;
                if (length > MaximumBytes) throw LimitError();
                if (read == 0) break;
            }
            if (length == 0) throw LimitError();
            return await Task.Run(() => Analyze(modelId, buffer, length, deadline.Token), deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new PolicyException("STL_TIMEOUT", "Превышено время проверки STL.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static ValidatedModel Analyze(Guid modelId, byte[] buffer, int length, CancellationToken token)
    {
        var data = buffer.AsSpan(0, length);
        var mesh = new MeshAccumulator(token);
        var binary = false;
        if (length >= 84)
        {
            var count = BinaryPrimitives.ReadUInt32LittleEndian(data[80..84]);
            var expected = checked(84L + 50L * count);
            if (expected == length)
            {
                if (count is 0 or > MaximumTriangles) throw LimitError();
                binary = true;
                for (var index = 0; index < count; index++)
                {
                    if ((index & 255) == 0) token.ThrowIfCancellationRequested();
                    var facet = data.Slice(84 + index * 50, 50);
                    for (var field = 0; field < 3; field++) CheckNumber(BinaryPrimitives.ReadSingleLittleEndian(facet[(field * 4)..]));
                    mesh.Add(ReadVertex(facet[12..]), ReadVertex(facet[24..]), ReadVertex(facet[36..]));
                }
            }
        }
        if (!binary) ParseAscii(data, mesh, token);
        token.ThrowIfCancellationRequested();
        var hash = Convert.ToHexStringLower(SHA256.HashData(data));
        var geometry = mesh.Report(modelId, hash, binary ? "binary" : "ascii");
        token.ThrowIfCancellationRequested();
        return new(modelId, hash, geometry);
    }

    private static Vertex ReadVertex(ReadOnlySpan<byte> data) => new(
        CheckNumber(BinaryPrimitives.ReadSingleLittleEndian(data)),
        CheckNumber(BinaryPrimitives.ReadSingleLittleEndian(data[4..])),
        CheckNumber(BinaryPrimitives.ReadSingleLittleEndian(data[8..])));

    // Only called with owned, already validated bytes. The result is independently validated on import.
    // Rotates about the original STL origin: signed permutations preserve coordinate magnitude.
    internal static byte[] RotateOwnedCoordinates(byte[] source, int[] rotation, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (source.Length is 0 or > MaximumBytes || rotation.Length != 9 || rotation.Any(x => x is < -1 or > 1)) throw FormatError();
        for (var i = 0; i < 3; i++) for (var j = 0; j < 3; j++)
            if (Enumerable.Range(0, 3).Sum(k => rotation[i*3+k]*rotation[j*3+k]) != (i == j ? 1 : 0)) throw FormatError();
        var r = rotation;
        if (r[0]*(r[4]*r[8]-r[5]*r[7])-r[1]*(r[3]*r[8]-r[5]*r[6])+r[2]*(r[3]*r[7]-r[4]*r[6]) != 1) throw FormatError();
        Vertex Rotate(Vertex v) => new(
            CheckNumber(r[0]*v.X+r[1]*v.Y+r[2]*v.Z), CheckNumber(r[3]*v.X+r[4]*v.Y+r[5]*v.Z), CheckNumber(r[6]*v.X+r[7]*v.Y+r[8]*v.Z));
        var data = source.AsSpan();
        if (data.Length >= 84)
        {
            var count = BinaryPrimitives.ReadUInt32LittleEndian(data[80..]);
            if (84L + 50L * count == data.Length)
            {
                if (count is 0 or > MaximumTriangles) throw LimitError();
                var result = source.ToArray();
                try {
                    for (var triangle = 0; triangle < count; triangle++) {
                        if ((triangle & 255) == 0) token.ThrowIfCancellationRequested();
                        for (var vector = 0; vector < 4; vector++) {
                            var offset = 84 + triangle * 50 + vector * 12;
                            var v = Rotate(ReadVertex(data[offset..]));
                            BinaryPrimitives.WriteSingleLittleEndian(result.AsSpan(offset), (float)v.X);
                            BinaryPrimitives.WriteSingleLittleEndian(result.AsSpan(offset + 4), (float)v.Y);
                            BinaryPrimitives.WriteSingleLittleEndian(result.AsSpan(offset + 8), (float)v.Z);
                        }
                    }
                    token.ThrowIfCancellationRequested(); return result;
                } catch { CryptographicOperations.ZeroMemory(result); throw; }
            }
        }
        using var output = new BoundedRotationOutput();
        using (var writer = new StreamWriter(output, new System.Text.UTF8Encoding(false), 1024, leaveOpen: true))
        {
            writer.NewLine = "\n";
            void Vector(Vertex v) {
                writer.Write(v.X.ToString("R", System.Globalization.CultureInfo.InvariantCulture)); writer.Write(' ');
                writer.Write(v.Y.ToString("R", System.Globalization.CultureInfo.InvariantCulture)); writer.Write(' ');
                writer.Write(v.Z.ToString("R", System.Globalization.CultureInfo.InvariantCulture)); writer.WriteLine();
            }
            var lexer = new AsciiLexer(data, token); lexer.Expect("solid"u8); lexer.ReadNameLine(true);
            writer.WriteLine("solid aria_rotated"); var triangles = 0;
            while (true)
            {
                token.ThrowIfCancellationRequested(); var word = lexer.ReadToken();
                if (word.SequenceEqual("endsolid"u8)) { lexer.ReadNameLine(false); if (!lexer.AtEnd) throw FormatError(); break; }
                if (!word.SequenceEqual("facet"u8) || ++triangles > MaximumTriangles) throw FormatError();
                lexer.Expect("normal"u8); var normal = Rotate(new(lexer.ReadNumber(), lexer.ReadNumber(), lexer.ReadNumber()));
                lexer.Expect("outer"u8); lexer.Expect("loop"u8);
                var a = Rotate(lexer.ReadVertex()); var b = Rotate(lexer.ReadVertex()); var c = Rotate(lexer.ReadVertex());
                lexer.Expect("endloop"u8); lexer.Expect("endfacet"u8);
                writer.Write("facet normal "); Vector(normal); writer.WriteLine("outer loop");
                foreach (var v in new[] { a, b, c }) { writer.Write("vertex "); Vector(v); }
                writer.WriteLine("endloop\nendfacet");
            }
            if (triangles == 0) throw LimitError();
            writer.WriteLine("endsolid aria_rotated");
        }
        token.ThrowIfCancellationRequested(); return output.ToArray();
    }

    private sealed class BoundedRotationOutput() : MemoryStream(MaximumBytes)
    {
        private void Budget(int count) { if (Position + count > MaximumBytes) throw LimitError(); }
        public override void Write(byte[] buffer, int offset, int count) { Budget(count); base.Write(buffer, offset, count); }
        public override void Write(ReadOnlySpan<byte> buffer) { Budget(buffer.Length); base.Write(buffer); }
        public override void WriteByte(byte value) { Budget(1); base.WriteByte(value); }
        protected override void Dispose(bool disposing) { if (disposing) CryptographicOperations.ZeroMemory(GetBuffer()); base.Dispose(disposing); }
    }

    private static void ParseAscii(ReadOnlySpan<byte> data, MeshAccumulator mesh, CancellationToken token)
    {
        var lexer = new AsciiLexer(data, token);
        lexer.Expect("solid"u8);
        lexer.ReadNameLine(requireNewline: true);
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var keyword = lexer.ReadToken();
            if (keyword.SequenceEqual("endsolid"u8))
            {
                lexer.ReadNameLine(requireNewline: false);
                if (!lexer.AtEnd) throw FormatError();
                break;
            }
            if (!keyword.SequenceEqual("facet"u8)) throw FormatError();
            lexer.Expect("normal"u8);
            _ = lexer.ReadNumber(); _ = lexer.ReadNumber(); _ = lexer.ReadNumber();
            lexer.Expect("outer"u8);
            lexer.Expect("loop"u8);
            var a = lexer.ReadVertex();
            var b = lexer.ReadVertex();
            var c = lexer.ReadVertex();
            lexer.Expect("endloop"u8);
            lexer.Expect("endfacet"u8);
            mesh.Add(a, b, c);
        }
        if (mesh.Count == 0) throw LimitError();
    }

    private static double CheckNumber(double value)
    {
        if (!double.IsFinite(value) || Math.Abs(value) > MaximumAbsoluteCoordinate)
            throw new PolicyException("STL_NUMBER", "STL содержит недопустимые координаты или нормали.");
        return value == 0 ? 0 : value;
    }

    private static PolicyException FormatError() => new("STL_FORMAT", "Нарушена структура binary или ASCII STL.");
    private static PolicyException LimitError() => new("STL_LIMIT", "Лимит STL: 5 МиБ и от 1 до 100 000 треугольников.");

    private readonly record struct Vertex(double X, double Y, double Z) : IComparable<Vertex>
    {
        public int CompareTo(Vertex other)
        {
            var order = X.CompareTo(other.X);
            if (order == 0) order = Y.CompareTo(other.Y);
            return order == 0 ? Z.CompareTo(other.Z) : order;
        }
    }

    private readonly record struct Edge(Vertex A, Vertex B);
    private readonly record struct Triangle(Vertex A, Vertex B, Vertex C);
    private readonly record struct EdgeUsage(int Count, int Direction);

    private sealed class MeshAccumulator(CancellationToken token)
    {
        private readonly Dictionary<Edge, EdgeUsage> _edges = [];
        private readonly HashSet<Triangle> _triangles = [];
        private readonly double[] _minimum = [double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity];
        private readonly double[] _maximum = [double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity];
        public int Count { get; private set; }

        public void Add(Vertex a, Vertex b, Vertex c)
        {
            if (++Count > MaximumTriangles) throw LimitError();
            if ((Count & 255) == 0) token.ThrowIfCancellationRequested();
            var ab = new Vertex(b.X - a.X, b.Y - a.Y, b.Z - a.Z);
            var ac = new Vertex(c.X - a.X, c.Y - a.Y, c.Z - a.Z);
            var bc = new Vertex(c.X - b.X, c.Y - b.Y, c.Z - b.Z);
            var cross = new Vertex(ab.Y * ac.Z - ab.Z * ac.Y, ab.Z * ac.X - ab.X * ac.Z, ab.X * ac.Y - ab.Y * ac.X);
            var longestSquared = Math.Max(Squared(ab), Math.Max(Squared(ac), Squared(bc)));
            if (longestSquared == 0 || Squared(cross) <= longestSquared * longestSquared * 1e-24)
                throw new PolicyException("STL_DEGENERATE", "STL содержит вырожденную или численно неустойчивую грань.");
            var first = a; var second = b; var third = c;
            if (first.CompareTo(second) > 0) (first, second) = (second, first);
            if (second.CompareTo(third) > 0) (second, third) = (third, second);
            if (first.CompareTo(second) > 0) (first, second) = (second, first);
            if (!_triangles.Add(new(first, second, third)))
                throw new PolicyException("STL_DUPLICATE", "STL содержит повторяющуюся грань.");
            AddEdge(a, b); AddEdge(b, c); AddEdge(c, a);
            Bounds(a); Bounds(b); Bounds(c);
        }

        public GeometryReport Report(Guid modelId, string hash, string format)
        {
            long boundary = 0, nonManifold = 0, winding = 0;
            var index = 0;
            foreach (var usage in _edges.Values)
            {
                if ((index++ & 1023) == 0) token.ThrowIfCancellationRequested();
                if (usage.Count == 1) boundary++;
                else if (usage.Count > 2) nonManifold++;
                else if (usage.Direction != 0) winding++;
            }
            var closed = boundary == 0 && nonManifold == 0;
            double[] dimensions = [_maximum[0] - _minimum[0], _maximum[1] - _minimum[1], _maximum[2] - _minimum[2]];
            List<string> warnings = [
                "Единицы не заданы в STL: координаты интерпретированы как миллиметры; требуется подтверждение технолога.",
                "Самопересечения и манифолдность в вершинах не проверены; отчёт не подтверждает пригодность к печати.",
                "Рёбра сопоставлены по точным координатам, без сварки близких вершин и без исправления сетки."
            ];
            if (boundary > 0) warnings.Add($"Открытые рёбра: {boundary}. Для печати требуется отдельное решение.");
            if (nonManifold > 0) warnings.Add($"Неманифолдные рёбра: {nonManifold}.");
            if (winding > 0) warnings.Add($"Рёбра с несогласованным направлением граней: {winding}.");
            if (dimensions.Any(value => value == 0)) warnings.Add("Габарит по одной из осей равен нулю: объёмная пригодность не подтверждена.");
            return new(modelId, hash, Count, dimensions, closed ? null : false, null, warnings.ToArray(), format,
                "assumed-mm", new(boundary, nonManifold, winding, closed));
        }

        private static double Squared(Vertex value) => value.X * value.X + value.Y * value.Y + value.Z * value.Z;
        private void AddEdge(Vertex a, Vertex b)
        {
            var forward = a.CompareTo(b) < 0;
            var edge = forward ? new Edge(a, b) : new Edge(b, a);
            _edges.TryGetValue(edge, out var prior);
            _edges[edge] = new(prior.Count + 1, prior.Direction + (forward ? 1 : -1));
        }
        private void Bounds(Vertex value)
        {
            _minimum[0] = Math.Min(_minimum[0], value.X); _maximum[0] = Math.Max(_maximum[0], value.X);
            _minimum[1] = Math.Min(_minimum[1], value.Y); _maximum[1] = Math.Max(_maximum[1], value.Y);
            _minimum[2] = Math.Min(_minimum[2], value.Z); _maximum[2] = Math.Max(_maximum[2], value.Z);
        }
    }

    private ref struct AsciiLexer
    {
        private readonly ReadOnlySpan<byte> _data;
        private readonly CancellationToken _token;
        private int _position;

        public AsciiLexer(ReadOnlySpan<byte> data, CancellationToken token)
        {
            _data = data;
            _token = token;
            _position = data.StartsWith(new byte[] { 0xef, 0xbb, 0xbf }) ? 3 : 0;
        }

        public bool AtEnd { get { SkipWhitespace(); return _position == _data.Length; } }
        public void Expect(ReadOnlySpan<byte> expected)
        {
            if (!ReadToken().SequenceEqual(expected)) throw FormatError();
        }
        public ReadOnlySpan<byte> ReadToken()
        {
            SkipWhitespace();
            var start = _position;
            while (_position < _data.Length && !Whitespace(_data[_position]))
            {
                if (_data[_position] is < 33 or > 126 || _position - start >= 96) throw FormatError();
                _position++;
            }
            if (start == _position) throw FormatError();
            return _data[start.._position];
        }
        public double ReadNumber()
        {
            var text = ReadToken();
            if (!Utf8Parser.TryParse(text, out double value, out var consumed) || consumed != text.Length) throw FormatError();
            return CheckNumber(value);
        }
        public Vertex ReadVertex()
        {
            Expect("vertex"u8);
            return new(ReadNumber(), ReadNumber(), ReadNumber());
        }
        public void ReadNameLine(bool requireNewline)
        {
            var start = _position;
            while (_position < _data.Length && _data[_position] is not (10 or 13))
            {
                var value = _data[_position++];
                if ((value < 32 && value != 9) || value > 126 || _position - start > 256) throw FormatError();
            }
            if (_position == _data.Length && requireNewline) throw FormatError();
            if (_position < _data.Length && _data[_position] == 13) _position++;
            if (_position < _data.Length && _data[_position] == 10) _position++;
        }
        private void SkipWhitespace()
        {
            while (_position < _data.Length && Whitespace(_data[_position]))
            {
                if ((_position & 4095) == 0) _token.ThrowIfCancellationRequested();
                _position++;
            }
        }
        private static bool Whitespace(byte value) => value is 9 or 10 or 13 or 32;
    }
}
