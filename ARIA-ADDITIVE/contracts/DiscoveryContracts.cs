namespace Aria.Additive.Contracts;

public sealed record DiscoveryTargetDescriptor(Guid TargetId, string Address, int Port, bool UseTls, string Protocol);
public sealed record DiscoveryScopeDescriptor(Guid ScopeId, string NetworkLabel, DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt, bool Fixture, DiscoveryTargetDescriptor[] Targets);
public sealed record DiscoveryState(DiscoveryScopeDescriptor? Scope, Guid? ActiveScanId);
public sealed record DiscoveryScanRequest(Guid ScopeId, Guid ScanId);
public sealed record DiscoveryCancelRequest(Guid ScanId);
public sealed record DiscoveryProbeResult(Guid TargetId, string Protocol, string Status, string? ServiceVersion, DateTimeOffset ObservedAt);
public sealed record DiscoveryScanReport(Guid ScopeId, Guid ScanId, string Status, DateTimeOffset StartedAt,
    DateTimeOffset CompletedAt, bool Fixture, DiscoveryProbeResult[] Results, bool PhysicalIdentityConfirmed, bool CanStartPrint);
