using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace Aria.Additive.Core;

// Host-only, deliberately separate from IPrinterDiscovery: a service is not a physical printer identity.
public enum PrinterServiceProtocol { OctoPrint, Moonraker }
public enum PrinterProbeStatus { ServiceDetected, AuthenticationRequired, NotRecognized, ResponseRejected, Unavailable, TimedOut }
public sealed record PrinterProbeEndpoint(IPAddress Address, int Port, bool UseTls, PrinterServiceProtocol Protocol);
public sealed record PrinterServiceProbe(Guid TargetId, PrinterServiceProtocol Protocol, PrinterProbeStatus Status,
    string? ServiceVersion, DateTimeOffset ObservedAt);

public sealed class LocalPrinterProbeScope
{
    public const int MaximumTargets = 8;
    internal sealed record Target(Guid Id, IPAddress Address, int Port, bool UseTls, PrinterServiceProtocol Protocol);
    internal Target[] Targets { get; }
    internal IPAddress? SourceAddress { get; }

    // Caller must be the trusted host connection workflow, never a URL supplied by an LLM or renderer.
    public LocalPrinterProbeScope(IEnumerable<PrinterProbeEndpoint> approvedEndpoints, bool allowLoopbackFixtures = false, IPAddress? sourceAddress = null)
    {
        ArgumentNullException.ThrowIfNull(approvedEndpoints);
        if (sourceAddress is not null && !Allowed(sourceAddress, allowLoopbackFixtures)) throw Denied();
        SourceAddress = sourceAddress is null ? null : new IPAddress(sourceAddress.GetAddressBytes());
        var targets = new List<Target>(); var seen = new HashSet<string>(StringComparer.Ordinal);
        var inspected = 0;
        foreach (var endpoint in approvedEndpoints)
        {
            if (++inspected > MaximumTargets || endpoint is null || endpoint.Address is null ||
                endpoint.Port is < 1 or > 65535 || !Enum.IsDefined(endpoint.Protocol) ||
                !Allowed(endpoint.Address, allowLoopbackFixtures)) throw Denied();
            var address = new IPAddress(endpoint.Address.GetAddressBytes());
            var key = $"{address}:{endpoint.Port}:{endpoint.UseTls}:{endpoint.Protocol}";
            if (seen.Add(key)) targets.Add(new(Guid.NewGuid(), address, endpoint.Port, endpoint.UseTls, endpoint.Protocol));
        }
        if (targets.Count == 0) throw Denied();
        Targets = [.. targets];
    }

    private static bool Allowed(IPAddress address, bool fixtures)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = address.GetAddressBytes();
        return b[0] == 10 || b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 192 && b[1] == 168 ||
            fixtures && address.Equals(IPAddress.Loopback);
    }
    private static PolicyException Denied() => new("DISCOVERY_SCOPE_REJECTED", "Недопустимая или слишком большая область локального опроса.");
}

public sealed class LocalPrinterProber(TimeProvider? timeProvider = null)
{
    public const int MaximumResponseBytes = 64 * 1024;
    public static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(3);
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private int active;

    public async Task<PrinterServiceProbe[]> ScanAsync(LocalPrinterProbeScope scope, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope); cancellationToken.ThrowIfCancellationRequested();
        if (Interlocked.CompareExchange(ref active, 1, 0) != 0)
            throw new PolicyException("DISCOVERY_BUSY", "Предыдущий опрос ещё завершается.");
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(15));
            using var slots = new SemaphoreSlim(2, 2);
            var tasks = scope.Targets.Select(async target => {
                await slots.WaitAsync(deadline.Token).ConfigureAwait(false);
                try { return await ProbeAsync(target, scope.SourceAddress, deadline.Token).ConfigureAwait(false); }
                finally { slots.Release(); }
            }).ToArray();
            try { return await Task.WhenAll(tasks).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            { throw new PolicyException("DISCOVERY_TIMEOUT", "Превышено время ограниченного опроса."); }
        }
        finally { Volatile.Write(ref active, 0); }
    }

    private async Task<PrinterServiceProbe> ProbeAsync(LocalPrinterProbeScope.Target target, IPAddress? sourceAddress, CancellationToken token)
    {
        var reply=await PrinterJsonReader.ReadAsync(target,sourceAddress,PrinterQuery.ServiceInfo,root=>ParseVersion(root,target.Protocol),clock,token).ConfigureAwait(false);
        return new(target.Id,target.Protocol,reply.Status,reply.Value,reply.ObservedAt);
    }
    private static string? ParseVersion(JsonElement root,PrinterServiceProtocol protocol)
    {
        if(root.ValueKind!=JsonValueKind.Object)return null;
        if(protocol==PrinterServiceProtocol.OctoPrint){
            var version=PrinterJsonReader.Version(root,"server");var api=PrinterJsonReader.Version(root,"api");var text=PrinterJsonReader.Version(root,"text");
            return version is not null&&api is not null&&text=="OctoPrint "+version?version:null;
        }
        if(!root.TryGetProperty("result",out var result)||result.ValueKind!=JsonValueKind.Object)return null;
        var state=PrinterJsonReader.Version(result,"state");
        return state is "ready" or "startup" or "error" or "shutdown"?PrinterJsonReader.Version(result,"software_version"):null;
    }
}
