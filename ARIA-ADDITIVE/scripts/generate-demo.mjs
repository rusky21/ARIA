import { mkdir, writeFile } from 'node:fs/promises';
import { LatheGeometry, Mesh, MeshBasicMaterial, Vector2 } from 'three';
import { STLExporter } from 'three/examples/jsm/exporters/STLExporter.js';

const profile = [[16, 0], [36, 0], [36, 6], [34, 8], [24, 8], [22, 10], [22, 28], [20, 30], [16, 30], [16, 0]];
const segments = 96;
const geometry = new LatheGeometry(profile.map(([x, y]) => new Vector2(x, y)), segments);
const positions = geometry.getAttribute('position');
for (let point = 0; point < profile.length; point++) {
  positions.setXYZ(segments * profile.length + point,
    positions.getX(point), positions.getY(point), positions.getZ(point));
}
geometry.rotateX(Math.PI / 2);
const material = new MeshBasicMaterial();
const mesh = new Mesh(geometry, material);
const stl = new STLExporter().parse(mesh, { binary: true });
const folder = new URL('../public/demo/', import.meta.url);
await mkdir(folder, { recursive: true });
await writeFile(new URL('flange.stl', folder), Buffer.from(stl.buffer));
geometry.dispose();
material.dispose();
console.log('Создана учебная втулка с фланцем: 72 × 72 × 30 мм.');
