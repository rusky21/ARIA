using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;

namespace Aria.Additive.Core;

// Host memory only. This type is never a bridge DTO. Header APIs inevitably require a managed string.
public sealed class PrinterApiKey : IDisposable
{
    public const int MaximumLength = 256;
    private readonly object sync = new();
    private SecureString? secret;
    private PrinterApiKey(SecureString value) { secret = value; }
    public static PrinterApiKey Create(SecureString value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var copy = value.Copy();
        try { Validate(copy); copy.MakeReadOnly(); return new(copy); }
        catch { copy.Dispose(); throw; }
    }
    internal PrinterApiKey Copy() { lock (sync) { ObjectDisposedException.ThrowIf(secret is null, this); return Create(secret); } }
    private static void Validate(SecureString value)
    {
        if (value.Length is < 1 or > MaximumLength) throw Invalid();
        var pointer = Marshal.SecureStringToGlobalAllocUnicode(value);
        try { for (var i = 0; i < value.Length; i++) { var c = Marshal.ReadInt16(pointer, i * 2); if (c is < 33 or > 126) throw Invalid(); } }
        finally { Marshal.ZeroFreeGlobalAllocUnicode(pointer); }
    }
    internal void Apply(HttpRequestMessage request)
    {
        lock (sync) {
            ObjectDisposedException.ThrowIf(secret is null, this);
            var pointer = Marshal.SecureStringToGlobalAllocUnicode(secret); var characters = new char[secret.Length];
            try {
                for (var i = 0; i < characters.Length; i++) characters[i] = (char)Marshal.ReadInt16(pointer, i * 2);
                request.Headers.Add("X-Api-Key", new string(characters));
            } finally { Array.Clear(characters); Marshal.ZeroFreeGlobalAllocUnicode(pointer); }
        }
    }
    internal bool IsReflectedIn(string value)
    {
        lock(sync){
            ObjectDisposedException.ThrowIf(secret is null,this);
            var pointer=Marshal.SecureStringToGlobalAllocUnicode(secret);Span<char> characters=stackalloc char[MaximumLength];
            try{for(var i=0;i<secret.Length;i++)characters[i]=(char)Marshal.ReadInt16(pointer,i*2);
                return value.AsSpan().IndexOf(characters[..secret.Length],StringComparison.Ordinal)>=0;}
            finally{CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(characters));Marshal.ZeroFreeGlobalAllocUnicode(pointer);}
        }
    }
    public override string ToString() => "[printer API key redacted]";
    public void Dispose() { lock (sync) { secret?.Dispose(); secret = null; } }
    private static PolicyException Invalid() => new("EQUIPMENT_KEY_INVALID", "Ключ должен содержать 1–256 печатных ASCII-символов без пробелов.");
}
