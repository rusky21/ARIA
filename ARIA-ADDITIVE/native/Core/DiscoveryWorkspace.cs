using Aria.Additive.Contracts;

namespace Aria.Additive.Core;

public sealed partial class DiscoveryWorkspace(IHostNetworkInventory inventory, bool fixtures = false, TimeProvider? timeProvider = null) : IDisposable
{
    private readonly object sync = new();
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private readonly LocalPrinterProber prober = new(timeProvider);
    private readonly EquipmentFactStore facts = new(timeProvider);
    private long observationSequence;
    private readonly HashSet<Guid> seen = [];
    private HostDiscoverySelection? selection;
    private AuthorizedNetworkScope? authorized;
    private DiscoveryScopeDescriptor? scope;
    private CancellationTokenSource? active;
    private Guid? scanId;
    private bool disposed;
    private int configurations;
    private long createdTick;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    public void RequireIdle() { lock (sync) { ObjectDisposedException.ThrowIf(disposed, this); if (active is not null || review is not null) throw Busy(); } }

    public DiscoveryScopeDescriptor Configure(HostDiscoverySelection input)
    {
        ArgumentNullException.ThrowIfNull(input);
        lock (sync) {
            RequireIdle(); if (configurations >= 64) throw new PolicyException("DISCOVERY_QUOTA", "Достигнут лимит областей сеанса.");
            var own = input with { Addresses = input.Addresses?.ToArray() ?? [] };
            var value = NetworkScopeAuthority.Authorize(own, inventory, fixtures);
            var now = clock.GetUtcNow();
            var descriptor = new DiscoveryScopeDescriptor(Guid.NewGuid(), value.Adapter.Name + " · " + value.Adapter.Address + "/" + value.Adapter.PrefixLength,
                now, now + Lifetime, fixtures, value.Scope.Targets.Select(t => new DiscoveryTargetDescriptor(t.Id, t.Address.ToString(), t.Port, t.UseTls, Protocol(t.Protocol))).ToArray());
            facts.Clear(); foreach (var target in descriptor.Targets) facts.Register(target.TargetId);
            selection = own; authorized = value; scope = descriptor; createdTick=clock.GetTimestamp(); configurations++;
            return Copy(descriptor);
        }
    }

    public DiscoveryState State()
    {
        lock (sync) { ObjectDisposedException.ThrowIf(disposed, this); Refresh(); return new(scope is null ? null : Copy(scope), scanId); }
    }
    public void NetworkChanged() { lock (sync) { if (!disposed) Revoke(); } }
    private void Revoke() { scope = null; selection = null; authorized = null; facts.Clear(); active?.Cancel();
        if(inspection is {Executing:false}){inspection.ApiKey?.Dispose();inspection.ApiKey=null;}if(review is not null)reviewRevoked=true; }
    public EquipmentPassport Passport(EquipmentPassportRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        lock (sync) {
            ObjectDisposedException.ThrowIf(disposed, this); Refresh();
            if (scope is null || scope.ScopeId != request.ScopeId || !scope.Targets.Any(t => t.TargetId == request.TargetId)) throw Stale();
            return facts.Read(request.TargetId);
        }
    }
    private void Refresh()
    {
        if (scope is null) return;
        var now = clock.GetUtcNow();
        var age=clock.GetElapsedTime(createdTick,clock.GetTimestamp());
        if (now < scope.CreatedAt || now >= scope.ExpiresAt || age<TimeSpan.Zero || age>=Lifetime) { Revoke(); return; }
        try {
            var live = NetworkScopeAuthority.Authorize(selection!, inventory, fixtures);
            if (live.Adapter.PrefixLength != authorized!.Adapter.PrefixLength) Revoke();
        } catch (PolicyException) { Revoke(); }
    }

    public async Task<DiscoveryScanReport> ScanAsync(DiscoveryScanRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request); cancellationToken.ThrowIfCancellationRequested();
        DiscoveryScopeDescriptor current; LocalPrinterProbeScope targets; CancellationTokenSource lease; DateTimeOffset started;
        lock (sync) {
            RequireIdle(); Refresh();
            if (scope is null || request.ScopeId != scope.ScopeId || request.ScanId == Guid.Empty) throw Stale();
            if (seen.Count >= 128 || !seen.Add(request.ScanId)) throw new PolicyException("DISCOVERY_REPLAY", "Повторный или слишком частый опрос отклонён.");
            current = scope; targets = authorized!.Scope; started = clock.GetUtcNow();
            lease = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken); active = lease; scanId = request.ScanId;
        }
        var status = "completed"; PrinterServiceProbe[] probes = [];
        try {
            try { probes = await prober.ScanAsync(targets, lease.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { status = "cancelled"; }
            catch (PolicyException e) when (e.Code == "DISCOVERY_TIMEOUT") { status = "timed-out"; }
            lock (sync) {
                cancellationToken.ThrowIfCancellationRequested(); ObjectDisposedException.ThrowIf(disposed, this); Refresh();
                if (scope?.ScopeId != current.ScopeId) status = "scope-changed";
                else if (lease.IsCancellationRequested) status = "cancelled";
                var end = clock.GetUtcNow(); if (end < started) { status = "scope-changed"; Revoke(); end = started; }
                if (probes.Any(p => p.ObservedAt < started || p.ObservedAt > end)) { status = "scope-changed"; Revoke(); }
                if (status == "completed") foreach (var probe in probes) {
                    // /printer/info reports Klipper's version, NOT Moonraker's version or the printer model.
                    // /api/version reports OctoPrint itself and establishes no firmware/hardware fact.
                    EquipmentFactValue? software = probe.Protocol == PrinterServiceProtocol.Moonraker && probe.Status == PrinterProbeStatus.ServiceDetected
                        ? new(probe.ServiceVersion, null) : null;
                    facts.Observe(probe.TargetId, "service-info", EquipmentFactEvidenceKind.DeviceReport, ++observationSequence,
                        [new("controller-software-version", software)], probe.ObservedAt);
                }
                return new(current.ScopeId, request.ScanId, status, started, end, fixtures,
                    status == "completed" ? probes.Select(p => new DiscoveryProbeResult(p.TargetId, Protocol(p.Protocol), Status(p.Status), p.ServiceVersion, p.ObservedAt)).ToArray() : [], false, false);
            }
        } finally { lock (sync) { if (ReferenceEquals(active, lease)) { active = null; scanId = null; } } lease.Dispose(); }
    }
    public bool Cancel(Guid id) { lock (sync) { if (active is null || scanId != id) return false; active.Cancel(); return true; } }
    private static DiscoveryScopeDescriptor Copy(DiscoveryScopeDescriptor value) => value with { Targets = value.Targets.ToArray() };
    private static string Protocol(PrinterServiceProtocol p) => p == PrinterServiceProtocol.OctoPrint ? "octoprint" : "moonraker";
    private static string Status(PrinterProbeStatus s) => s switch {
        PrinterProbeStatus.ServiceDetected => "service-detected", PrinterProbeStatus.AuthenticationRequired => "authentication-required",
        PrinterProbeStatus.NotRecognized => "not-recognized", PrinterProbeStatus.ResponseRejected => "response-rejected",
        PrinterProbeStatus.Unavailable => "unavailable", _ => "timed-out"
    };
    private static PolicyException Busy() => new("DISCOVERY_BUSY", "Предыдущий опрос ещё завершается.");
    private static PolicyException Stale() => new("DISCOVERY_SCOPE_STALE", "Область опроса отсутствует или изменилась. Выберите адреса заново.");
    public void Dispose() { lock (sync) { disposed = true; Revoke(); } }
}
