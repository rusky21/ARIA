export const MAX_STL_BYTES = 5 * 1024 * 1024;
export const MAX_TRIANGLES = 100_000;
const NUMBER = '[+-]?(?:\\d+\\.?\\d*|\\.\\d+)(?:[eE][+-]?\\d+)?';
const VECTOR = `${NUMBER}\\s+${NUMBER}\\s+${NUMBER}`;

function checkNumber(value: number): void {
  if (!Number.isFinite(value) || Math.abs(value) > 10_000) throw new Error('Координаты или нормали STL недопустимы.');
}

export function validateStl(buffer: ArrayBuffer): number {
  if (buffer.byteLength === 0 || buffer.byteLength > MAX_STL_BYTES) throw new Error('STL должен иметь размер от 1 байта до 5 МиБ.');
  const view = new DataView(buffer);
  if (buffer.byteLength >= 84) {
    const count = view.getUint32(80, true);
    if (84 + 50 * count === buffer.byteLength) {
      if (!count || count > MAX_TRIANGLES) throw new Error('Допустимо от 1 до 100 000 треугольников.');
      for (let facet = 0; facet < count; facet++) {
        const offset = 84 + facet * 50;
        for (let field = 0; field < 12; field++) checkNumber(view.getFloat32(offset + field * 4, true));
      }
      return count;
    }
  }
  const text = new TextDecoder('utf-8', { fatal: true }).decode(buffer);
  const body = /^\s*solid[^\r\n]*\r?\n([\s\S]*?)\bendsolid[^\r\n]*\s*$/.exec(text)?.[1];
  if (!body || text.includes('\0')) throw new Error('Нарушена структура бинарного или текстового STL.');
  const facetPattern = new RegExp(`\\s*facet\\s+normal\\s+${VECTOR}\\s+outer\\s+loop\\s+vertex\\s+${VECTOR}\\s+vertex\\s+${VECTOR}\\s+vertex\\s+${VECTOR}\\s+endloop\\s+endfacet`, 'gy');
  let count = 0;
  let end = 0;
  let match: RegExpExecArray | null;
  while ((match = facetPattern.exec(body)) !== null) {
    end = facetPattern.lastIndex;
    if (++count > MAX_TRIANGLES) throw new Error('Превышен лимит треугольников.');
    for (const token of match[0].match(new RegExp(NUMBER, 'g')) ?? []) checkNumber(Number(token));
  }
  if (!count || body.slice(end).trim()) throw new Error('Нарушена структура граней STL.');
  return count;
}
