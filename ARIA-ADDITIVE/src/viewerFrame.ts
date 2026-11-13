// Bounding-sphere fit accounts for both horizontal and vertical FOV, including narrow windows.
export function viewerFrame(dimensions: readonly number[], aspect: number) {
  if (dimensions.length !== 3 || dimensions.some(x => !Number.isFinite(x) || x < 0 || x > 20_000) ||
      !Number.isFinite(aspect) || aspect <= 0) throw new Error('Недопустимые размеры камеры.');
  const radius = Math.max(Math.hypot(...dimensions) / 2, 0.01);
  const vertical = 35 * Math.PI / 360;
  const halfFov = Math.min(vertical, Math.atan(Math.tan(vertical) * aspect));
  const distance = radius / Math.sin(halfFov) * 1.15;
  return { radius, distance, near: Math.max(distance / 10_000, 0.00001), far: distance * 30 };
}
