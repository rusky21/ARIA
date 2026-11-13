import { createElement } from 'react';
import { renderToStaticMarkup } from 'react-dom/server';
import { describe, expect, it } from 'vitest';
import { App } from './App';

describe('Начальное состояние рабочего пространства', () => {
  it('требует подтверждение миллиметров и показывает несовместимость малого принтера с PETG', () => {
    const markup = renderToStaticMarkup(createElement(App));
    const checkbox = markup.match(/<input[^>]*aria-label="Подтвердить миллиметры"[^>]*>/)?.[0];
    expect(checkbox).toBeDefined();
    expect(checkbox).not.toContain('checked');
    expect(checkbox).toContain('disabled');
    const start = markup.match(/<button[^>]*aria-label="Подготовить печать"[^>]*>/)?.[0];
    expect(start).toContain('disabled');
    const smallPrinter = markup.match(/<option[^>]*value="demo-fdm-02"[^>]*>/)?.[0];
    expect(smallPrinter).toContain('disabled');
    expect(smallPrinter).toContain('120 × 120 × 120');
    expect(markup).toContain('Браузерный mock');
  });
});
