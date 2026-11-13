using System.Security.Cryptography;
using Aria.Additive.Contracts;

namespace Aria.Additive.Core;

public sealed record AppliedModelRotation(Guid AnalysisId, Guid SourceModelId, string SourceModelSha256,
    string OrientationId, int Revision, ImportedModel Model);

// Software planning against a pinned educational profile, never a synthetic physical device passport.
public sealed class ModelPlacementWorkspace(SessionModels models, IProfileCatalog catalog, RunCoordinator runs,
    TimeProvider? timeProvider = null) : IDisposable
{
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private readonly object sync = new();
    private ModelPlacementAnalysis? latest;
    private DateTimeOffset created;
    private int revision = 1, requests;
    private CancellationTokenSource? active;
    private bool disposed;

    public ModelPlacementAnalysis Analyze(ModelPlacementRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Revision is < 1 or int.MaxValue || !double.IsFinite(request.ClearanceMm) || request.ClearanceMm is < 0 or > 20)
            throw Denied("PLACEMENT_INPUT_REJECTED");
        if (!request.UnitsConfirmed) throw Denied("UNITS_UNCONFIRMED");
        lock (sync)
        {
            RequireAvailable(); runs.RequireIdleRevision(request.Revision);
            if (request.Revision < revision) throw Denied("PLACEMENT_STALE");
            if (++requests > 256) throw Denied("PLACEMENT_QUOTA");
            var geometry = models.GetGeometry(request.ModelId);
            var (snapshot, printer) = Target(request.PrinterId);
            var supportedBounds = geometry.DimensionsMm.All(x => double.IsFinite(x) && x > 0);
            var candidates = supportedBounds ? AxisPlacementPlanner.FindCandidates(geometry.DimensionsMm, printer.BuildVolumeMm, request.ClearanceMm, default) : [];
            revision = request.Revision; created = clock.GetUtcNow();
            latest = new(Guid.NewGuid(), request.ModelId, geometry.Sha256, request.Revision, printer.Id, snapshot.Version,
                true, "educational-profile-bounds", printer.BuildVolumeMm.ToArray(), request.ClearanceMm,
                !supportedBounds ? "insufficient-data" : candidates.Length == 0 ? "no-axis-aligned-fit" : "candidate-found",
                supportedBounds ? 24 : 0, candidates, false);
            return Copy(latest);
        }
    }

    public void NotifyInputsChanged(int currentRevision)
    {
        lock (sync)
        {
            if (currentRevision < revision) return;
            revision = currentRevision; latest = null; active?.Cancel();
        }
    }

    public void RequireNotApplying() { lock (sync) RequireAvailable(); }
    public void ForgetAnalysis() { lock (sync) { latest = null; active?.Cancel(); } }

    public async Task<AppliedModelRotation> ApplyAsync(ModelPlacementApplyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        ModelPlacementAnalysis selection; AxisPlacementCandidate candidate; CancellationTokenSource lease;
        lock (sync)
        {
            RequireAvailable();
            var now = clock.GetUtcNow();
            if (latest is not { } value || request.AnalysisId != value.AnalysisId || request.Revision != value.Revision ||
                request.Revision != revision || now < created || now - created > TimeSpan.FromMinutes(2))
                throw Denied("PLACEMENT_STALE");
            runs.RequireIdleRevision(request.Revision);
            candidate = value.Candidates.SingleOrDefault(c => c.OrientationId == request.OrientationId) ?? throw Denied("PLACEMENT_SELECTION_REJECTED");
            if (candidate.OrientationId == "axis-00") throw Denied("PLACEMENT_NO_CHANGE");
            var (snapshot, printer) = Target(value.PrinterId);
            if (snapshot.Version != value.CatalogVersion || !printer.BuildVolumeMm.SequenceEqual(value.BuildVolumeMm) ||
                models.GetGeometry(value.ModelId).Sha256 != value.ModelSha256) throw Denied("PLACEMENT_STALE");
            selection = value; latest = null; revision = checked(value.Revision + 1);
            runs.Invalidate(revision); // Revoke old results before doing any asynchronous work.
            lease = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken); lease.CancelAfter(TimeSpan.FromSeconds(15));
            active = lease;
        }
        byte[]? source = null, rotated = null;
        try
        {
            source = models.CopyContent(selection.ModelId);
            rotated = await Task.Run(() => StlModelValidator.RotateOwnedCoordinates(source, candidate.RotationRowMajor, lease.Token), lease.Token).ConfigureAwait(false);
            lease.Token.ThrowIfCancellationRequested();
            var imported = await models.ImportAsync("Деталь_" + candidate.OrientationId + ".stl", rotated, lease.Token).ConfigureAwait(false);
            lock (sync)
            {
                lease.Token.ThrowIfCancellationRequested();
                if (disposed || revision != selection.Revision + 1) throw Denied("PLACEMENT_STALE");
                runs.RequireIdleRevision(revision);
                return new(selection.AnalysisId, selection.ModelId, selection.ModelSha256, candidate.OrientationId, revision, imported);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        { throw Denied("PLACEMENT_INTERRUPTED"); }
        finally
        {
            if (source is not null) CryptographicOperations.ZeroMemory(source);
            if (rotated is not null) CryptographicOperations.ZeroMemory(rotated);
            lock (sync) { if (ReferenceEquals(active, lease)) active = null; }
            lease.Dispose();
        }
    }

    private (CatalogSnapshot, PrinterDescriptor) Target(string id)
    {
        var snapshot = catalog.GetSnapshot();
        var printer = snapshot.Printers.SingleOrDefault(p => p.Id == id);
        if (!snapshot.Simulated || printer is null || !printer.Simulated || printer.BuildVolumeMm.Length != 3 ||
            printer.BuildVolumeMm.Any(x => !double.IsFinite(x) || x <= 0 || x > 100_000)) throw Denied("PLACEMENT_TARGET_REJECTED");
        return (snapshot, printer);
    }
    private void RequireAvailable()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (active is not null) throw Denied("PLACEMENT_BUSY");
    }
    private static ModelPlacementAnalysis Copy(ModelPlacementAnalysis a) => a with {
        BuildVolumeMm = a.BuildVolumeMm.ToArray(), Candidates = a.Candidates.Select(c => c with {
            RotationRowMajor = c.RotationRowMajor.ToArray(), DimensionsMm = c.DimensionsMm.ToArray(), TranslationMm = c.TranslationMm.ToArray()
        }).ToArray()
    };
    private static PolicyException Denied(string code) => new(code, code switch {
        "UNITS_UNCONFIRMED" => "Подтвердите миллиметры перед подбором ориентации.",
        "PLACEMENT_NO_CHANGE" => "Это исходная ориентация. Выберите другой поворот.",
        "PLACEMENT_BUSY" => "Предыдущий поворот ещё завершается.",
        _ => "Ориентация отсутствует, устарела или не прошла проверку. Рассчитайте варианты заново."
    });
    public void Dispose() { lock (sync) { disposed = true; latest = null; active?.Cancel(); } }
}
