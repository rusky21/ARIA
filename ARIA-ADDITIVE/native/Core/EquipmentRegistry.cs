using System.Security.Cryptography;
using System.Text.Json;
using Aria.Additive.Contracts;

namespace Aria.Additive.Core;

// Host-internal API. Not a bridge DTO or a way to turn AI/catalog data into trusted observations.
public enum EquipmentEvidenceKind { DeviceReport, OperatorConfirmation, VerifiedAdapter }
public sealed record EquipmentConfiguration(string? ModelKey, string Technology, string? FirmwareVersion,
    EquipmentEnvelope? Envelope, string[]? AllowedMaterialIds, string? LoadedMaterialId, double? NozzleDiameterMm);
public sealed record EquipmentEvidence(EquipmentEvidenceKind Kind, string SourceId, DateTimeOffset ObservedAt);
public sealed record RegisteredEquipment(PrinterObservation Observation, EquipmentEvidence Evidence, long Generation);
public sealed record EquipmentAssessment(Guid AssessmentId, EquipmentCompatibilityReport Report);

// Whole snapshots only: never freshen old nozzle/material facts with a new connectivity timestamp.
// No routes are qualified here yet, so evaluations intentionally use route=null.
public sealed class EquipmentRegistry(TimeProvider? timeProvider = null)
{
    public const int MaximumDevices = 64;
    private readonly object sync = new();
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private readonly Dictionary<Guid, Entry> entries = [];
    private sealed class Entry
    {
        public RegisteredEquipment? Snapshot;
        public EquipmentAssessment? Assessment;
        public EquipmentPrintIntent? Intent;
    }

    public Guid Register()
    {
        lock (sync)
        {
            if (entries.Count >= MaximumDevices) throw Denied("EQUIPMENT_REGISTRY_FULL");
            var id = Guid.NewGuid(); entries.Add(id, new()); return id;
        }
    }

    public void Remove(Guid id) { lock (sync) { entries.Remove(id); } }

    public RegisteredEquipment Observe(Guid id, EquipmentConfiguration configuration, EquipmentEvidence evidence, bool? ready)
    {
        ArgumentNullException.ThrowIfNull(configuration); ArgumentNullException.ThrowIfNull(evidence);
        lock (sync)
        {
            var entry = Require(id);
            if (!Enum.IsDefined(evidence.Kind) || evidence.SourceId is not { Length: > 0 and <= 100 } ||
                !char.IsAsciiLetterOrDigit(evidence.SourceId[0]) ||
                !evidence.SourceId.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') ||
                !Fresh(evidence.ObservedAt) || entry.Snapshot is { } old && evidence.ObservedAt <= old.Evidence.ObservedAt)
                throw Denied("EQUIPMENT_EVIDENCE_REJECTED");
            // Validate lengths before cloning arrays supplied by a host adapter.
            var observation = new PrinterObservation(id, 1, configuration.ModelKey, configuration.Technology,
                evidence.Kind == EquipmentEvidenceKind.DeviceReport ? "reported" : "confirmed", evidence.ObservedAt,
                configuration.FirmwareVersion, null, configuration.Envelope, configuration.AllowedMaterialIds,
                configuration.LoadedMaterialId, configuration.NozzleDiameterMm, ready);
            EquipmentCompatibility.ValidateObservation(observation);
            observation = Copy(observation);
            EquipmentCompatibility.ValidateObservation(observation);
            if (observation.AllowedMaterialIds is { } materials) Array.Sort(materials, StringComparer.Ordinal);
            var hash = Fingerprint(observation);
            var previous = entry.Snapshot;
            var revision = previous is null ? 1 : previous.Observation.ConfigurationFingerprint == hash
                ? previous.Observation.ConfigurationRevision : checked(previous.Observation.ConfigurationRevision + 1);
            observation = observation with { ConfigurationRevision = revision, ConfigurationFingerprint = hash };
            entry.Snapshot = new(observation, evidence, checked((previous?.Generation ?? 0) + 1));
            entry.Assessment = null; // Even readiness-only refreshes invalidate an earlier assessment.
            entry.Intent = null;
            return Copy(entry.Snapshot);
        }
    }

    public RegisteredEquipment? Read(Guid id)
    {
        lock (sync) { var value = Require(id).Snapshot; return value is null ? null : Copy(value); }
    }

    public EquipmentAssessment Evaluate(Guid id, EquipmentPrintIntent intent)
    {
        lock (sync)
        {
            var entry = Require(id);
            var snapshot = entry.Snapshot ?? throw Denied("EQUIPMENT_NOT_OBSERVED");
            ArgumentNullException.ThrowIfNull(intent);
            if (intent.DimensionsMm is not { Length: 3 }) throw Denied("EQUIPMENT_INPUT_REJECTED");
            var ownedIntent = intent with { DimensionsMm = (double[])intent.DimensionsMm.Clone() };
            var report = new EquipmentCompatibility(clock).Evaluate(ownedIntent, snapshot.Observation, null);
            entry.Assessment = new(Guid.NewGuid(), report);
            entry.Intent = ownedIntent;
            return Copy(entry.Assessment);
        }
    }

    // A receipt is relevant only to this exact model, configuration generation and fresh observation.
    // It is NOT a physical-start token; all reports still carry CanStartPrint=false.
    public bool TryReadCurrentAssessment(Guid id, Guid assessmentId, EquipmentPrintIntent currentIntent,
        out EquipmentCompatibilityReport? report)
    {
        lock (sync)
        {
            report = null;
            if (!entries.TryGetValue(id, out var entry) || entry.Snapshot is not { } snapshot ||
                entry.Assessment is not { } assessment || assessment.AssessmentId != assessmentId) return false;
            if (!Fresh(snapshot.Observation.ObservedAt) || assessment.Report.EvaluatedAt > clock.GetUtcNow())
            { entry.Assessment = null; entry.Intent = null; return false; }
            if (entry.Intent is not { } saved || currentIntent is null || currentIntent.DimensionsMm is not { Length: 3 } ||
                saved.ModelId != currentIntent.ModelId || saved.ModelSha256 != currentIntent.ModelSha256 ||
                saved.UnitsConfirmed != currentIntent.UnitsConfirmed || saved.MaterialId != currentIntent.MaterialId ||
                saved.Technology != currentIntent.Technology || saved.RequiredNozzleDiameterMm != currentIntent.RequiredNozzleDiameterMm ||
                !saved.DimensionsMm.SequenceEqual(currentIntent.DimensionsMm)) return false;
            report = Copy(assessment).Report; return true;
        }
    }

    private bool Fresh(DateTimeOffset at)
    {
        var now = clock.GetUtcNow();
        return at != default && at <= now && now - at <= EquipmentCompatibility.MaximumObservationAge;
    }
    private Entry Require(Guid id) => entries.TryGetValue(id, out var entry) ? entry : throw Denied("EQUIPMENT_UNKNOWN");
    private static PolicyException Denied(string code) => new(code, "Паспорт оборудования отсутствует, устарел или не прошёл проверку.");
    private static PrinterObservation Copy(PrinterObservation value) => value with {
        Envelope = value.Envelope is { } envelope ? envelope with { SizeMm = (double[])envelope.SizeMm.Clone() } : null,
        AllowedMaterialIds = value.AllowedMaterialIds is { } materials ? (string[])materials.Clone() : null
    };
    private static RegisteredEquipment Copy(RegisteredEquipment value) => value with { Observation = Copy(value.Observation) };
    private static EquipmentAssessment Copy(EquipmentAssessment value) => value with {
        Report = value.Report with { Reasons = (CompatibilityReason[])value.Report.Reasons.Clone() }
    };
    private static string Fingerprint(PrinterObservation value)
    {
        // Fixed v1 property order, invariant JSON numbers, sorted sets, explicit nulls. Not an authenticity signature.
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new {
            SchemaVersion = 1, value.ModelKey, value.Technology, value.IdentityState, value.FirmwareVersion,
            value.Envelope, value.AllowedMaterialIds, value.LoadedMaterialId, value.NozzleDiameterMm
        });
        try { return Convert.ToHexStringLower(SHA256.HashData(bytes)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
}
