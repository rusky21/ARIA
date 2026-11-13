import type { ModelPlacementAnalysis } from './placementContracts';
import { Icon } from './Icon';

export function OrientationPanel({ analysis, selectedId, pending, disabled, available, error, onAnalyze, onSelect, onApply }: {
  analysis: ModelPlacementAnalysis | null; selectedId: string; pending: boolean; disabled: boolean; available: boolean; error: string;
  onAnalyze: () => void; onSelect: (id: string) => void; onApply: () => void;
}) {
  return <details className="orientation-panel" data-placement-status={pending ? 'pending' : analysis?.decision ?? 'none'}>
    <summary><Icon name="rotate" size={14} />Ориентация детали<span>24 поворота</span></summary>
    <div className="orientation-content">
      <p className="field-note">Учебная рабочая область · отступ 2 мм. Проверяем габариты; опоры и прочность требуют отдельной оценки.</p>
      {!available && <p className="field-note">Откройте модель в desktop, подтвердите миллиметры и выберите демо-профиль.</p>}
      <button type="button" className="button secondary" aria-label="Рассчитать ориентации" disabled={disabled || !available || pending} onClick={onAnalyze}>
        {pending ? <><span className="spinner small" />Расчёт…</> : <><Icon name="grid" size={14} />Найти варианты</>}
      </button>
      {analysis?.decision === 'candidate-found' && <>
        <label className="section-label" htmlFor="orientation-choice">Варианты по габаритам · {analysis.candidates.length}</label>
        <select id="orientation-choice" aria-label="Вариант ориентации" value={selectedId} disabled={disabled || pending} onChange={event => onSelect(event.target.value)}>
          <option value="">Выберите для предпросмотра</option>
          {analysis.candidates.map(candidate => <option key={candidate.orientationId} value={candidate.orientationId}>
            {candidate.orientationId === 'axis-00' ? 'Исходная' : `Вариант ${Number(candidate.orientationId.slice(5)) + 1}`} · {candidate.dimensionsMm.map(v => Number(v.toFixed(2))).join(' × ')} мм
          </option>)}
        </select>
        {selectedId && <div className="orientation-actions"><button type="button" className="text-link" disabled={disabled || pending} onClick={() => onSelect('')}>Сбросить вид</button>
          <button type="button" className="button primary" aria-label="Применить ориентацию" disabled={disabled || pending || selectedId === 'axis-00'} onClick={onApply}>Применить поворот</button></div>}
        {selectedId && <p className="field-note">Пока показан предпросмотр. Применение создаст проверенную копию STL и отзовёт прежний результат подготовки.</p>}
      </>}
      {analysis?.decision === 'no-axis-aligned-fit' && <p className="orientation-notice" role="status">Ни один из 24 поворотов по осям не поместился. Можно выбрать другую рабочую область; произвольные наклоны пока не проверяются.</p>}
      {analysis?.decision === 'insufficient-data' && <p className="orientation-notice" role="status">Размеры этой модели недостаточны для объёмного размещения.</p>}
      {error && <p className="inline-error" role="alert">{error}</p>}
    </div>
  </details>;
}
