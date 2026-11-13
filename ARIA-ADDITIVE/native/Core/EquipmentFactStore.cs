using Aria.Additive.Contracts;

namespace Aria.Additive.Core;

public enum EquipmentFactEvidenceKind { Catalog, DeviceReport, OperatorConfirmation, VerifiedAdapter }
public sealed record EquipmentFactInput(string Key, EquipmentFactValue? Value);

// Host-only input. Nothing on the renderer bridge may write facts, choose a source or upgrade trust.
// Partial batches refresh only named facts. Even a confirmed field does not establish physical identity.
public sealed class EquipmentFactStore(TimeProvider? timeProvider = null)
{
    public const int MaximumTargets = 64;
    public const int MaximumSources = 8;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);
    public static IReadOnlyList<string> Keys { get; } = Array.AsReadOnly(new[] { "model-key", "technology", "firmware-version", "nozzle-diameter-mm", "loaded-material-id", "controller-software-version", "configured-nozzle-diameter-mm", "active-extruder" });
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private readonly object sync = new();
    private readonly Dictionary<Guid, Entry> entries = [];
    private sealed class Entry
    {
        public long Generation = 1;
        public int Observations;
        public readonly Dictionary<string, (long Sequence, EquipmentFactEvidenceKind Kind)> Sequences = new(StringComparer.Ordinal);
        public readonly Dictionary<(string Key, string Source), Claim> Claims = [];
    }
    private sealed class Claim(EquipmentFactEvidence evidence, long tick, TimeSpan remaining)
    {
        public readonly EquipmentFactEvidence Evidence = evidence;
        public readonly long Tick = tick;
        public readonly TimeSpan Remaining = remaining;
        public bool Expired;
    }

    public void Register(Guid targetId)
    {
        lock (sync) {
            if (targetId == Guid.Empty || entries.ContainsKey(targetId) || entries.Count >= MaximumTargets) throw Denied();
            entries.Add(targetId, new());
        }
    }
    public void Clear() { lock (sync) { entries.Clear(); } }

    public void Observe(Guid targetId, string sourceId, EquipmentFactEvidenceKind kind, long sequence, EquipmentFactInput[] facts, DateTimeOffset? observedAt = null)
    {
        lock (sync) {
            var entry = Require(targetId);
            if (!Source(sourceId) || !Enum.IsDefined(kind) || sequence <= 0 || entry.Observations >= 4096 || facts is not { Length: > 0 and <= 8 } ||
                facts.Any(f => f is null || !Keys.Contains(f.Key, StringComparer.Ordinal) || !ValidValue(f.Key, f.Value)) ||
                facts.Select(f => f.Key).Distinct(StringComparer.Ordinal).Count() != facts.Length ||
                entry.Sequences.TryGetValue(sourceId, out var previous) && (sequence <= previous.Sequence || kind != previous.Kind) ||
                !entry.Sequences.ContainsKey(sourceId) && entry.Sequences.Count >= MaximumSources) throw Denied();
            // Copy the mutable input array before publication and validate again. Values are immutable records.
            var own = facts.ToArray();
            if (own.Any(f => f is null || !Keys.Contains(f.Key, StringComparer.Ordinal) || !ValidValue(f.Key, f.Value)) ||
                own.Select(f => f.Key).Distinct(StringComparer.Ordinal).Count() != own.Length) throw Denied();
            var now = clock.GetUtcNow(); var at = observedAt ?? now;
            if (at == default || at > now || now - at >= Lifetime || own.Any(f => entry.Claims.TryGetValue((f.Key, sourceId), out var old) && at < old.Evidence.ObservedAt)) throw Denied();
            Refresh(entry);
            var tick = clock.GetTimestamp();
            entry.Sequences[sourceId] = (sequence, kind); entry.Observations++;
            foreach (var fact in own) {
                var key = (fact.Key, sourceId);
                if (fact.Value is null) entry.Claims.Remove(key); // Explicit withdrawal, never a default value.
                else entry.Claims[key] = new(new(sourceId, Kind(kind), fact.Value, at, at + Lifetime, true), tick, at + Lifetime - now);
            }
            entry.Generation = checked(entry.Generation + 1);
        }
    }

    public EquipmentPassport Read(Guid targetId)
    {
        lock (sync) {
            var entry = Require(targetId); Refresh(entry);
            var facts = Keys.Select(key => {
                var evidence = entry.Claims.Where(p => p.Key.Key == key).OrderBy(p => p.Key.Source, StringComparer.Ordinal)
                    .Select(p => p.Value.Evidence with { IsCurrent = !p.Value.Expired }).ToArray();
                var current = evidence.Where(e => e.IsCurrent).ToArray();
                var values = current.Select(e => e.Value).Distinct().ToArray();
                var state = current.Length == 0 ? evidence.Length == 0 ? "unknown" : "stale" : values.Length > 1 ? "conflict" :
                    current.Any(e => e.Kind is "operator-confirmation" or "verified-adapter") ? "confirmed" :
                    current.Any(e => e.Kind == "device-report") ? "reported" : "reference";
                return new EquipmentFact(key, state, values.Length == 1 ? values[0] : null, evidence);
            }).ToArray();
            return new(2, targetId, entry.Generation, clock.GetUtcNow(), facts, false, false);
        }
    }

    private void Refresh(Entry entry)
    {
        var now = clock.GetUtcNow(); var tick = clock.GetTimestamp(); var changed = false;
        foreach (var claim in entry.Claims.Values) {
            if (claim.Expired) continue;
            var age = clock.GetElapsedTime(claim.Tick, tick);
            if (now < claim.Evidence.ObservedAt || now >= claim.Evidence.ExpiresAt || age < TimeSpan.Zero || age >= claim.Remaining)
            { claim.Expired = true; changed = true; }
        }
        // Expiration is sticky: a later clock correction cannot resurrect withdrawn evidence.
        if (changed) entry.Generation = checked(entry.Generation + 1);
    }
    private Entry Require(Guid id) => entries.TryGetValue(id, out var entry) ? entry : throw Denied();
    private static bool Source(string? value) => value is { Length: > 0 and <= 100 } && char.IsAsciiLetterOrDigit(value[0]) &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');
    private static bool ValidValue(string key, EquipmentFactValue? value)
    {
        if (value is null) return true;
        if (key is "nozzle-diameter-mm" or "configured-nozzle-diameter-mm") return value.Text is null && value.Number is > 0 and <= 10 && double.IsFinite(value.Number.Value);
        if (value.Number is not null || value.Text is not { Length: > 0 and <= 100 } text) return false;
        if (key is "firmware-version" or "controller-software-version") return !string.IsNullOrWhiteSpace(text) && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' or '+' or ' ');
        if (key == "technology") return text is "fff" or "vat-photopolymerization" or "polymer-powder-bed" or "metal-powder-bed" or "binder-jetting" or "directed-energy-deposition" or "material-jetting" or "other";
        if (key == "active-extruder") return System.Text.RegularExpressions.Regex.IsMatch(text,"\\Aextruder([1-9][0-9]{0,2})?\\z",System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        return Source(text);
    }
    private static string Kind(EquipmentFactEvidenceKind kind) => kind switch {
        EquipmentFactEvidenceKind.Catalog => "catalog", EquipmentFactEvidenceKind.DeviceReport => "device-report",
        EquipmentFactEvidenceKind.OperatorConfirmation => "operator-confirmation", _ => "verified-adapter"
    };
    private static PolicyException Denied() => new("EQUIPMENT_FACT_REJECTED", "Факт оборудования отсутствует или не прошёл проверку.");
}
