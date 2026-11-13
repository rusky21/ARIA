using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Aria.Additive.Contracts;
using Aria.Additive.Core;

static class StlValidationChecks
{
    internal readonly record struct Triangle(Vector3 A, Vector3 B, Vector3 C);

    public static async Task RunAsync(Func<string, Func<Task>, Task> test)
    {
        await test("STL binary preserves identity, hash, dimensions and honest topology status", async () => {
            var bytes = Tetrahedron();
            var modelId = Guid.NewGuid();
            var result = await Validate(bytes, modelId);
            var geometry = result.Geometry;
            var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
            Check(result.ModelId == modelId && geometry.ModelId == modelId);
            Check(result.Sha256 == hash && geometry.Sha256 == hash);
            Check(geometry.Format == "binary" && geometry.Units == "assumed-mm");
            Check(geometry.TriangleCount == 4 && geometry.DimensionsMm.SequenceEqual(new double[] { 10, 20, 30 }));
            Check(geometry.Topology.BoundaryEdgeCount == 0 && geometry.Topology.NonManifoldEdgeCount == 0);
            Check(geometry.Topology.InconsistentWindingEdgeCount == 0 && geometry.Topology.ClosedEdgeManifold);
            Check(geometry.Watertight is null && geometry.HasSelfIntersections is null);
        });
        await test("STL binary recognizes solid header and permits bounded attribute words", async () => {
            var bytes = Tetrahedron();
            Encoding.ASCII.GetBytes("solid this is binary, not ASCII").CopyTo(bytes, 0);
            for (var i = 0; i < 4; i++) BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(84 + i * 50 + 48, 2), (ushort)(0x8001 + i));
            var result = await Validate(bytes);
            Check(result.Geometry.Format == "binary" && result.Geometry.TriangleCount == 4);
        });
        await test("STL ASCII parses whitespace and invariant exponent numbers under Russian culture", async () => {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
                var ascii = "solid sample\nfacet normal 0 0 1\nouter\tloop\nvertex -1.5e+0 0 0\nvertex 2.5e0 0 0\nvertex 0 3.5e0 0\nendloop\nendfacet\nendsolid sample\n";
                var result = await Validate(Encoding.ASCII.GetBytes(ascii));
                Check(result.Geometry.Format == "ascii" && result.Geometry.TriangleCount == 1);
                Check(result.Geometry.DimensionsMm.SequenceEqual(new double[] { 4, 3.5, 0 }));
                Check(result.Geometry.Topology.BoundaryEdgeCount == 3 && result.Geometry.Watertight == false);
            }
            finally { CultureInfo.CurrentCulture = previous; }
        });
        await test("STL ASCII closes the same exact-coordinate tetrahedron as binary", async () => {
            var binary = await Validate(Tetrahedron());
            var ascii = await Validate(Ascii(TetrahedronTriangles()));
            Check(ascii.Geometry.TriangleCount == binary.Geometry.TriangleCount);
            Check(ascii.Geometry.DimensionsMm.SequenceEqual(binary.Geometry.DimensionsMm));
            Check(ascii.Geometry.Topology == binary.Geometry.Topology);
        });
        await test("STL ASCII supports UTF8 BOM and bounded solid names", async () => {
            var ascii = Ascii(TetrahedronTriangles());
            var named = Encoding.ASCII.GetString(ascii).Replace("sample", new string('n', 200));
            var result = await Validate([0xef, 0xbb, 0xbf, .. Encoding.ASCII.GetBytes(named)]);
            Check(result.Geometry.Format == "ascii" && result.Geometry.TriangleCount == 4);
        });
        await test("STL ASCII rejects oversized tokens, solid names and multiple solids", async () => {
            var valid = Encoding.ASCII.GetString(Ascii([new(Vector3.Zero, Vector3.UnitX, Vector3.UnitY)]));
            await Reject("STL_FORMAT", () => Validate(Encoding.ASCII.GetBytes(valid.Replace("sample", new string('n', 257)))));
            await Reject("STL_FORMAT", () => Validate(Encoding.ASCII.GetBytes(valid.Replace("vertex 1 0 0", $"vertex {new string('9', 97)} 0 0"))));
            await Reject("STL_FORMAT", () => Validate(Encoding.ASCII.GetBytes(valid + "solid second\nendsolid second\n")));
        });
        await test("bundled demo flange is accepted by the actual host validator", async () => {
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(root.FullName, "public", "demo", "flange.stl")))
                root = root.Parent ?? throw new InvalidOperationException("Demo flange fixture missing");
            var bytes = await File.ReadAllBytesAsync(Path.Combine(root.FullName, "public", "demo", "flange.stl"));
            var result = await Validate(bytes);
            Check(result.Geometry.Format == "binary" && result.Geometry.TriangleCount == 1728);
            Check(Math.Abs(result.Geometry.DimensionsMm[0] - 72) < 0.001);
            Check(Math.Abs(result.Geometry.DimensionsMm[1] - 72) < 0.001);
            Check(Math.Abs(result.Geometry.DimensionsMm[2] - 30) < 0.001);
            Check(result.Geometry.Topology.ClosedEdgeManifold && result.Geometry.Topology.BoundaryEdgeCount == 0);
            Check(result.Geometry.Topology.NonManifoldEdgeCount == 0 && result.Geometry.Topology.InconsistentWindingEdgeCount == 0);
            Check(result.Geometry.HasSelfIntersections is null);
        });
        await test("STL rejects empty input and empty identity", async () => {
            await Reject("STL_LIMIT", () => Validate([]));
            await Reject("MODEL_REJECTED", () => Validate(Tetrahedron(), Guid.Empty));
        });
        await test("STL rejects binary count mismatch, truncation and trailing bytes", async () => {
            var bytes = Tetrahedron();
            await Reject("STL_FORMAT", () => Validate(bytes[..^1]));
            await Reject("STL_FORMAT", () => Validate([.. bytes, 0]));
            var wrongCount = bytes.ToArray();
            BinaryPrimitives.WriteUInt32LittleEndian(wrongCount.AsSpan(80, 4), 3);
            await Reject("STL_FORMAT", () => Validate(wrongCount));
            await Reject("STL_FORMAT", () => Validate(new byte[83]));
        });
        await test("STL enforces triangle budget before processing triangles", async () => {
            var zero = new byte[84];
            await Reject("STL_LIMIT", () => Validate(zero));
            var many = new byte[84 + 50 * 100_001];
            BinaryPrimitives.WriteUInt32LittleEndian(many.AsSpan(80, 4), 100_001);
            await Reject("STL_LIMIT", () => Validate(many));
            var overflowing = new byte[84];
            BinaryPrimitives.WriteUInt32LittleEndian(overflowing.AsSpan(80, 4), uint.MaxValue);
            await Reject("STL_FORMAT", () => Validate(overflowing));
        });
        await test("STL rejects nonfinite coordinates, normals and coordinate magnitude", async () => {
            foreach (var value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 10_001f, -10_001f })
            {
                var bytes = Tetrahedron();
                BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(96, 4), value);
                await Reject("STL_NUMBER", () => Validate(bytes));
            }
            foreach (var value in new[] { float.NaN, float.PositiveInfinity })
            {
                var bytes = Tetrahedron();
                BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(84, 4), value);
                await Reject("STL_NUMBER", () => Validate(bytes));
            }
        });
        await test("STL rejects malformed ASCII structure and extra tokens", async () => {
            var valid = Encoding.ASCII.GetString(Ascii([new(Vector3.Zero, Vector3.UnitX, Vector3.UnitY)]));
            foreach (var malformed in new[] {
                valid.Replace("outer loop", "outer wrong"),
                valid.Replace("endloop", "endfacet"),
                valid.Replace("vertex 0 1 0", "vertex 0 1"),
                valid.Replace("sample", "sam\0ple"),
                valid.Replace("vertex 1 0 0", "vertex 1\0 0 0"),
                valid.Replace("endfacet", ""),
                valid.Replace("endsolid sample", ""),
                valid + "facet normal 0 0 1\n"
            }) await Reject("STL_FORMAT", () => Validate(Encoding.ASCII.GetBytes(malformed)));
        });
        await test("STL ASCII rejects comma numbers, overflow and nonfinite values", async () => {
            var valid = Encoding.ASCII.GetString(Ascii([new(Vector3.Zero, Vector3.UnitX, Vector3.UnitY)]));
            await Reject("STL_FORMAT", () => Validate(Encoding.ASCII.GetBytes(valid.Replace("vertex 1 0 0", "vertex 1,5 0 0"))));
            foreach (var value in new[] { "NaN", "Infinity", "-Infinity", "1e309", "10001" })
                await Reject("STL_NUMBER", () => Validate(Encoding.ASCII.GetBytes(valid.Replace("vertex 1 0 0", $"vertex {value} 0 0"))));
        });
        await test("STL rejects repeated vertices, collinear and relative-degenerate triangles", async () => {
            foreach (var triangle in new Triangle[] {
                new(Vector3.Zero, Vector3.Zero, Vector3.UnitY),
                new(Vector3.Zero, Vector3.UnitX, new(2, 0, 0)),
                new(Vector3.Zero, Vector3.UnitX, new(1, 1e-13f, 0))
            }) await Reject("STL_DEGENERATE", () => Validate(Binary([triangle])));
            var narrow = await Validate(Binary([new(Vector3.Zero, Vector3.UnitX, new(1, 1e-11f, 0))]));
            Check(narrow.Geometry.TriangleCount == 1);
        });
        await test("STL duplicate detection is independent of triangle orientation", async () => {
            var a = Vector3.Zero;
            var b = Vector3.UnitX;
            var c = Vector3.UnitY;
            foreach (var duplicate in new Triangle[] { new(a, b, c), new(b, c, a), new(c, b, a) })
                await Reject("STL_DUPLICATE", () => Validate(Binary([new(a, b, c), duplicate])));
        });
        await test("STL open edges and nonmanifold edges are reported without claiming self-intersection check", async () => {
            var open = await Validate(Binary([new(Vector3.Zero, Vector3.UnitX, Vector3.UnitY)]));
            Check(open.Geometry.Topology.BoundaryEdgeCount == 3 && !open.Geometry.Topology.ClosedEdgeManifold);
            Check(open.Geometry.Watertight == false && open.Geometry.HasSelfIntersections is null && open.Geometry.Warnings.Length > 0);
            var nonmanifold = await Validate(Binary([
                new(Vector3.Zero, Vector3.UnitX, Vector3.UnitY),
                new(Vector3.UnitX, Vector3.Zero, -Vector3.UnitY),
                new(Vector3.Zero, Vector3.UnitX, Vector3.UnitZ)
            ]));
            Check(nonmanifold.Geometry.Topology.NonManifoldEdgeCount == 1);
            Check(nonmanifold.Geometry.Topology.BoundaryEdgeCount == 6 && !nonmanifold.Geometry.Topology.ClosedEdgeManifold);
            Check(nonmanifold.Geometry.Watertight == false && nonmanifold.Geometry.Warnings.Length > 0);
        });
        await test("STL distinguishes closed edges from inconsistent face winding", async () => {
            var triangles = TetrahedronTriangles();
            var face = triangles[0];
            triangles[0] = new(face.A, face.C, face.B);
            var result = await Validate(Binary(triangles));
            Check(result.Geometry.Topology.ClosedEdgeManifold && result.Geometry.Topology.BoundaryEdgeCount == 0);
            Check(result.Geometry.Topology.InconsistentWindingEdgeCount == 3 && result.Geometry.Warnings.Length > 0);
            Check(result.Geometry.Watertight is null && result.Geometry.HasSelfIntersections is null);
        });
        await test("STL exact-coordinate topology does not silently weld near vertices", async () => {
            var result = await Validate(Binary([
                new(Vector3.Zero, Vector3.UnitX, Vector3.UnitY),
                new(new(0.000001f, 0, 0), Vector3.UnitY, -Vector3.UnitX)
            ]));
            Check(result.Geometry.Topology.BoundaryEdgeCount == 6);
            Check(!result.Geometry.Topology.ClosedEdgeManifold);
        });
        await test("STL signed zero coordinates retain identical edge topology", async () => {
            var original = Tetrahedron();
            var signed = original.ToArray();
            var replaced = 0;
            for (var triangle = 0; triangle < 4; triangle++)
            {
                for (var coordinate = 0; coordinate < 9; coordinate++)
                {
                    var offset = 84 + triangle * 50 + 12 + coordinate * 4;
                    if (BinaryPrimitives.ReadSingleLittleEndian(signed.AsSpan(offset, 4)) == 0 && replaced++ % 2 == 0)
                        BinaryPrimitives.WriteUInt32LittleEndian(signed.AsSpan(offset, 4), 0x80000000);
                }
            }
            var positive = await Validate(original);
            var negative = await Validate(signed);
            Check(replaced > 0 && positive.Sha256 != negative.Sha256);
            Check(negative.Geometry.Topology == positive.Geometry.Topology);
            Check(negative.Geometry.DimensionsMm.SequenceEqual(positive.Geometry.DimensionsMm));
            Check(negative.Geometry.Topology.ClosedEdgeManifold);
        });
        await test("STL does not equate closed edges with vertex-manifold or printable solid", async () => {
            var first = TetrahedronTriangles();
            var second = first.Select(face => new Triangle(-face.A, -face.B, -face.C)).ToArray();
            var result = await Validate(Binary([.. first, .. second]));
            Check(result.Geometry.TriangleCount == 8 && result.Geometry.Topology.ClosedEdgeManifold);
            Check(result.Geometry.Topology.InconsistentWindingEdgeCount == 0);
            Check(result.Geometry.Watertight is null && result.Geometry.HasSelfIntersections is null);
        });
        await test("STL intersecting closed shells do not claim a self-intersection or watertightness check", async () => {
            var first = TetrahedronTriangles();
            var second = first.Select(face => new Triangle(face.A + Vector3.One, face.B + Vector3.One, face.C + Vector3.One)).ToArray();
            var firstVertices = first.SelectMany(face => new[] { face.A, face.B, face.C }).ToHashSet();
            Check(second.SelectMany(face => new[] { face.A, face.B, face.C }).All(point => !firstVertices.Contains(point)));
            var result = await Validate(Binary([.. first, .. second]));
            Check(result.Geometry.TriangleCount == 8 && result.Geometry.Topology.ClosedEdgeManifold);
            Check(result.Geometry.Topology.BoundaryEdgeCount == 0 && result.Geometry.Topology.NonManifoldEdgeCount == 0);
            Check(result.Geometry.Watertight is null && result.Geometry.HasSelfIntersections is null);
        });
        await test("STL reads partial nonseekable streams and leaves ownership with caller", async () => {
            using var stream = new NonSeekableReadStream(Tetrahedron());
            var result = await new StlModelValidator().ValidateAsync(Guid.NewGuid(), stream, default);
            Check(result.Geometry.TriangleCount == 4 && stream.CanRead);
        });
        await test("STL bounds nonseekable streams by actual bytes", async () => {
            using var stream = new NonSeekableReadStream(new byte[SessionModels.MaximumBytes + 1], 64 * 1024);
            await Reject("STL_LIMIT", () => new StlModelValidator().ValidateAsync(Guid.NewGuid(), stream, default));
        });
        await test("STL honors cancellation before and during nonseekable reads", async () => {
            using var already = new CancellationTokenSource();
            already.Cancel();
            await Cancelled(() => Validate(Tetrahedron(), cancellationToken: already.Token));
            using var during = new CancellationTokenSource();
            using var stream = new NonSeekableReadStream(Tetrahedron(), 13, during);
            await Cancelled(() => new StlModelValidator().ValidateAsync(Guid.NewGuid(), stream, during.Token));
        });
        await test("session models reject malformed input and remain usable after failed import", async () => {
            using var models = new SessionModels();
            await Reject("STL_FORMAT", async () => await models.ImportAsync("bad.stl", [1, 2, 3]));
            var valid = await models.ImportAsync("good.stl", Tetrahedron());
            Check(models.Contains(valid.ModelId));
            Check(models.GetGeometry(valid.ModelId).TriangleCount == 4);
        });
        await test("session model geometry and deduplication return independent snapshots", async () => {
            using var models = new SessionModels();
            var bytes = Tetrahedron();
            var first = await models.ImportAsync("first.stl", bytes);
            first.Geometry.DimensionsMm[0] = -123;
            if (first.Geometry.Warnings.Length > 0) first.Geometry.Warnings[0] = "tampered";
            var snapshot = models.GetGeometry(first.ModelId);
            Check(snapshot.DimensionsMm[0] == 10 && !snapshot.Warnings.Contains("tampered"));
            snapshot.DimensionsMm[1] = -456;
            var again = await models.ImportAsync("deduplicated.stl", bytes);
            Check(again.ModelId == first.ModelId && again.Geometry.DimensionsMm[0] == 10 && again.Geometry.DimensionsMm[1] == 20);
            again.Geometry.DimensionsMm[2] = -789;
            Check(models.GetGeometry(first.ModelId).DimensionsMm.SequenceEqual(new double[] { 10, 20, 30 }));
        });
        await test("session cancellation does not consume a model slot", async () => {
            using var models = new SessionModels();
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            await Cancelled(async () => await models.ImportAsync("cancelled.stl", Tetrahedron(), cancelled.Token));
            for (var i = 0; i < 8; i++)
                Check(models.Contains((await models.ImportAsync($"{i}.stl", Tetrahedron(10 + i))).ModelId));
        });
    }

    public static byte[] Tetrahedron(float width = 10) => Binary(TetrahedronTriangles(width));

    private static Triangle[] TetrahedronTriangles(float width = 10)
    {
        var a = Vector3.Zero;
        var b = new Vector3(width, 0, 0);
        var c = new Vector3(0, 20, 0);
        var d = new Vector3(0, 0, 30);
        return [new(a, c, b), new(a, b, d), new(b, c, d), new(c, a, d)];
    }

    private static byte[] Binary(Triangle[] triangles)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        writer.Write(new byte[80]);
        writer.Write((uint)triangles.Length);
        foreach (var triangle in triangles)
        {
            Write(Vector3.Zero);
            Write(triangle.A);
            Write(triangle.B);
            Write(triangle.C);
            writer.Write((ushort)0);
        }
        return stream.ToArray();
        void Write(Vector3 value) { writer.Write(value.X); writer.Write(value.Y); writer.Write(value.Z); }
    }

    private static byte[] Ascii(Triangle[] triangles)
    {
        var text = new StringBuilder("solid sample\n");
        foreach (var triangle in triangles)
        {
            text.Append("facet normal 0 0 0\nouter loop\n");
            foreach (var point in new[] { triangle.A, triangle.B, triangle.C })
                text.Append(CultureInfo.InvariantCulture, $"vertex {point.X:R} {point.Y:R} {point.Z:R}\n");
            text.Append("endloop\nendfacet\n");
        }
        text.Append("endsolid sample\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    private static async Task<ValidatedModel> Validate(byte[] bytes, Guid? modelId = null, CancellationToken cancellationToken = default)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return await new StlModelValidator().ValidateAsync(modelId ?? Guid.NewGuid(), stream, cancellationToken);
    }

    private static void Check(bool condition, string message = "STL assertion failed")
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static async Task Reject(string code, Func<Task> action)
    {
        try { await action(); throw new InvalidOperationException($"Expected {code} rejection"); }
        catch (PolicyException error) { Check(error.Code == code, $"Expected {code}, got {error.Code}"); }
    }

    private static async Task Cancelled(Func<Task> action)
    {
        try { await action(); throw new InvalidOperationException("Expected cancellation"); }
        catch (OperationCanceledException) { }
    }

    private sealed class NonSeekableReadStream(byte[] bytes, int chunk = 13, CancellationTokenSource? cancelAfterFirstRead = null) : Stream
    {
        private int _position;
        private bool _disposed;
        public override bool CanRead => !_disposed;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var count = Math.Min(Math.Min(buffer.Length, chunk), bytes.Length - _position);
            bytes.AsSpan(_position, count).CopyTo(buffer);
            _position += count;
            return count;
        }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Read(buffer.Span);
            if (count > 0 && cancelAfterFirstRead is not null) cancelAfterFirstRead.Cancel();
            return ValueTask.FromResult(count);
        }
        protected override void Dispose(bool disposing) { _disposed = true; base.Dispose(disposing); }
    }
}
