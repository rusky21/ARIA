using System.Runtime.CompilerServices;
using Aria.Additive.Contracts;

namespace Aria.Additive.Core;

public interface IRunPipeline
{
    IAsyncEnumerable<McpEvent> ExecuteAsync(RunRequest request, string scenario, CancellationToken cancellationToken);
}

public sealed class DemoRunPipeline(SessionModels models, IProfileCatalog catalog) : IRunPipeline
{
    public async IAsyncEnumerable<McpEvent> ExecuteAsync(RunRequest request, string scenario,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ProfileResolution? selected = null;
        yield return new MessageDeltaEvent(new("Проверю геометрию и совместимость по локальному учебному каталогу. PrusaSlicer пока не подключён; этап слайсинга демонстрационный. "));
        foreach (var name in new[] { "analyze_geometry", "resolve_material", "slice_engine" })
        {
            var call = Guid.NewGuid();
            yield return new ToolStartedEvent(new(call, name));
            if (name == "analyze_geometry")
            {
                cancellationToken.ThrowIfCancellationRequested();
                var geometry = models.GetGeometry(request.ModelId);
                yield return new GeometryAnalyzedEvent(geometry);
                yield return new ToolCompletedEvent(new(call, name,
                    $"Проверено на host: {geometry.TriangleCount} треугольников; единицы приняты за мм. Самопересечения не проверены."));
                continue;
            }
            if (name == "resolve_material")
            {
                PolicyException? denial = null;
                try { selected = await catalog.ResolveAsync(request, models.GetGeometry(request.ModelId), cancellationToken).ConfigureAwait(false); }
                catch (PolicyException error) { denial = error; }
                if (denial is not null)
                {
                    yield return new ToolFailedEvent(new(call, name, denial.Code, denial.Message));
                    yield return new RunFailedEvent(new(denial.Message));
                    yield break;
                }
                if (scenario == "material_error")
                {
                    yield return new ToolFailedEvent(new(call, name, "MATERIAL_UNAVAILABLE", "Симуляция: материал недоступен."));
                    yield return new RunFailedEvent(new("Симуляция: материал недоступен."));
                    yield break;
                }
                yield return new ProfileResolvedEvent(selected!);
                yield return new ToolCompletedEvent(new(call, name,
                    $"Учебный профиль {selected!.ProfileId}, версия {selected.ProfileVersion}: SHA-256, совместимость, единицы и габариты проверены."));
                continue;
            }
            foreach (var progress in new[] { 20, 55, 85 })
            {
                await Task.Delay(300, cancellationToken).ConfigureAwait(false);
                yield return new ToolProgressEvent(new(call, name, progress, "Выполняется демонстрация инструмента"));
            }
            if (name == "slice_engine" && scenario == "slice_timeout")
            {
                var message = "Симуляция: таймаут слайсинга.";
                yield return new ToolFailedEvent(new(call, name, "SLICE_TIMEOUT", message));
                yield return new RunFailedEvent(new(message));
                yield break;
            }
            yield return new ToolCompletedEvent(new(call, name, "Демонстрация завершена. Реальный слайсер не запускался."));
        }
        if (selected is null) throw new InvalidOperationException("Profile was not resolved");
        yield return new ArtifactCreatedEvent(new(Guid.NewGuid(), request.ModelId, request.Revision,
            request.MaterialId, request.PrinterId, true, selected.LayerHeightMm, selected.InfillPercent,
            selected.NozzleTemperatureC, selected.BedTemperatureC,
            $"Параметры прочитаны из проверенного учебного профиля {selected.ProfileId}, версия {selected.ProfileVersion}. Совместимость и габариты проверены по учебному каталогу. Это не оптимизация требований и не расчёт прочности. Реальный G-код не создан; нужны профиль конкретного оборудования, проверка оставшихся свойств сетки и настоящий CLI.",
            selected.ProfileId, selected.ProfileSha256));
        yield return new MessageDeltaEvent(new("Демонстрационный профиль готов. Физическая печать не выполнялась."));
        yield return new RunCompletedEvent(new());
    }
}
