using Aria.Additive.Contracts;

namespace Aria.Additive.Core;

// Host-only planner. DTOs are not an applied STL transform, slicer configuration or print authorization.
public sealed class AxisPlacementPlanner(SessionModels models, EquipmentRegistry registry, TimeProvider? timeProvider = null)
{
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;

    public AxisPlacementReport Analyze(Guid modelId, Guid instanceId, bool unitsConfirmed, double clearanceMm,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!double.IsFinite(clearanceMm) || clearanceMm is < 0 or > 20)
            throw new PolicyException("PLACEMENT_INPUT_REJECTED", "Отступ должен быть от 0 до 20 мм.");
        var geometry = models.GetGeometry(modelId); // Owned server geometry; caller cannot supply dimensions/hash.
        var snapshot = registry.Read(instanceId) ?? throw new PolicyException("EQUIPMENT_NOT_OBSERVED", "Нет снимка оборудования.");
        var observation = snapshot.Observation; var now = clock.GetUtcNow();
        var reasons = new List<string>();
        if (!unitsConfirmed) reasons.Add("UNITS_UNCONFIRMED");
        if (observation.ObservedAt > now || now - observation.ObservedAt > EquipmentCompatibility.MaximumObservationAge)
            reasons.Add("OBSERVATION_STALE");
        if (observation.IdentityState != "confirmed" || observation.ModelKey is null || observation.FirmwareVersion is null || observation.ConfigurationFingerprint is null)
            reasons.Add("CONFIGURATION_UNCONFIRMED");
        if (observation.Envelope is null) reasons.Add("BUILD_ENVELOPE_UNKNOWN");
        else if (!observation.Envelope.ExclusionsChecked) reasons.Add("BUILD_EXCLUSIONS_UNKNOWN");
        if (geometry.DimensionsMm.Any(x => !double.IsFinite(x) || x <= 0)) reasons.Add("MODEL_BOUNDS_UNSUPPORTED");
        AxisPlacementReport Report(string decision, int examined, AxisPlacementCandidate[] candidates) => new(1,
            "axis-aligned-24-normalized-bounds", modelId, geometry.Sha256, instanceId, observation.ConfigurationRevision,
            snapshot.Generation, observation.ConfigurationFingerprint, now, clearanceMm, decision, [.. reasons], examined, candidates, false);
        if (reasons.Count != 0) return Report("insufficient-data", 0, []);
        if (observation.Envelope!.Shape != "rectangular")
        { reasons.Add("BUILD_ENVELOPE_UNSUPPORTED"); return Report("unsupported", 0, []); }

        var candidates = FindCandidates(geometry.DimensionsMm, observation.Envelope.SizeMm, clearanceMm, cancellationToken);
        reasons.Add(candidates.Length == 0 ? "NO_AXIS_ALIGNED_FIT" : "AXIS_ALIGNED_CANDIDATE_FOUND");
        reasons.Add("PROCESS_AND_COLLISIONS_NOT_QUALIFIED");
        return Report(candidates.Length == 0 ? "no-axis-aligned-fit" : "candidate-found", 24, candidates);
    }

    internal static AxisPlacementCandidate[] FindCandidates(double[] dimensionsMm, double[] buildVolumeMm,
        double clearanceMm, CancellationToken cancellationToken)
    {
        // Signed permutations with determinant +1: six axis permutations × four proper sign combinations.
        // Arbitrary oblique orientations, support quality and process constraints are outside this search.
        int[][] permutations = [[0,1,2], [0,2,1], [1,0,2], [1,2,0], [2,0,1], [2,1,0]];
        var candidates = new List<AxisPlacementCandidate>(); var orientation = 0;
        foreach (var permutation in permutations)
        {
            var inversions = 0;
            for (var i = 0; i < 3; i++) for (var j = i+1; j < 3; j++) if (permutation[i] > permutation[j]) inversions++;
            foreach (var sx in new[] { 1, -1 }) foreach (var sy in new[] { 1, -1 }) foreach (var sz in new[] { 1, -1 })
            {
                if (sx * sy * sz * (inversions % 2 == 0 ? 1 : -1) != 1) continue;
                cancellationToken.ThrowIfCancellationRequested();
                var id = "axis-" + orientation++.ToString("D2", System.Globalization.CultureInfo.InvariantCulture);
                var dimensions = permutation.Select(axis => dimensionsMm[axis]).ToArray();
                if (dimensions.Where((size, axis) => size + 2 * clearanceMm > buildVolumeMm[axis]).Any()) continue;
                int[] signs = [sx, sy, sz]; var rotation = new int[9]; var translation = new double[3];
                for (var row = 0; row < 3; row++)
                {
                    rotation[row * 3 + permutation[row]] = signs[row];
                    var place = row == 2 ? clearanceMm : (buildVolumeMm[row] - dimensions[row]) / 2;
                    translation[row] = place + (signs[row] < 0 ? dimensions[row] : 0);
                }
                candidates.Add(new(id, rotation, dimensions, translation));
            }
        }
        return candidates.OrderBy(candidate => candidate.DimensionsMm[2]).ThenBy(candidate => candidate.OrientationId, StringComparer.Ordinal).ToArray();
    }
}
