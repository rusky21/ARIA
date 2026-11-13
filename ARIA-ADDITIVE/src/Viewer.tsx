import { useEffect, useRef, useState } from 'react';
import type { ReactNode } from 'react';
import * as THREE from 'three';
import { OrbitControls } from 'three/examples/jsm/controls/OrbitControls.js';
import type { ModelData } from './model';
import { Icon } from './Icon';
import { calculateSection } from './sectionClient';
import type { SectionResult } from './sectionGeometry';
import { viewerFrame } from './viewerFrame';
import { placementPreviewMatrix } from './placementPreview';
import type { AxisPlacementCandidate } from './placementContracts';

export function Viewer({ model, loading, unitsConfirmed = false, orientation = null, children }: { model: ModelData | null; loading: boolean; unitsConfirmed?: boolean; orientation?: AxisPlacementCandidate | null; children?: ReactNode }) {
  const host = useRef<HTMLDivElement>(null);
  const sceneApi = useRef<{ mesh: THREE.Mesh; points: THREE.Points; material: THREE.MeshStandardMaterial; pointMaterial: THREE.PointsMaterial;
    controls: OrbitControls; section: THREE.LineSegments; plane: THREE.Plane } | null>(null);
  const [view, setView] = useState<'solid' | 'wire' | 'points'>('solid');
  const [rotating, setRotating] = useState(false);
  const [error, setError] = useState('');
  const [sectionEnabled, setSectionEnabled] = useState(false);
  const [sectionPercent, setSectionPercent] = useState(50);
  const [sectionState, setSectionState] = useState<{ model: ModelData; z: number; result?: SectionResult; error?: string } | null>(null);
  const sectionZ = (model?.dimensions[2] ?? 0) * sectionPercent / 100;
  const currentSection = sectionState?.model === model && sectionState?.z === sectionZ ? sectionState : null;

  useEffect(() => {
    if (!model || !sectionEnabled || orientation) return;
    const controller = new AbortController();
    const timer = setTimeout(() => {
      void calculateSection(model.positions, sectionZ, controller.signal).then(
        result => { if (!controller.signal.aborted) setSectionState({ model, z: sectionZ, result }); },
        reason => { if (!controller.signal.aborted) setSectionState({ model, z: sectionZ, error: reason instanceof Error ? reason.message : 'Ошибка сечения.' }); }
      );
    }, 120);
    return () => { clearTimeout(timer); controller.abort(); };
  }, [model, sectionEnabled, sectionZ, orientation]);
  useEffect(() => { if (orientation) setSectionEnabled(false); }, [orientation]);
  useEffect(() => { setSectionState(null); setSectionPercent(50); }, [model]);

  useEffect(() => {
    if (!host.current) return;
    const element = host.current;
    let renderer: THREE.WebGLRenderer;
    try { renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true }); }
    catch { setError('WebGL недоступен. Включите аппаратное ускорение браузера.'); return; }
    setError('');
    renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
    renderer.outputColorSpace = THREE.SRGBColorSpace;
    renderer.setClearColor(0x1f242c, 0);
    renderer.localClippingEnabled = true;
    element.appendChild(renderer.domElement);
    const scene = new THREE.Scene();
    const camera = new THREE.PerspectiveCamera(35, 1, 0.1, 100000);
    camera.up.set(0, 0, 1);
    const displayedDimensions = orientation?.dimensionsMm ?? model?.dimensions ?? [72, 72, 30];
    const extent = Math.max(...displayedDimensions, 30);
    const size = Math.max(140, extent * 2.2);
    camera.position.set(size * 0.95, -size * 1.2, size * 0.95);
    const controls = new OrbitControls(camera, renderer.domElement);
    controls.enableDamping = true;
    controls.dampingFactor = 0.07;
    controls.target.set(0, 0, (model?.dimensions[2] ?? 30) * 0.5);
    controls.minDistance = extent * 0.5;
    controls.maxDistance = size * 5;
    controls.autoRotateSpeed = 0.7;
    controls.update();
    controls.saveState();
    scene.add(new THREE.HemisphereLight(0xf4f6fa, 0x242a34, 2.2));
    const key = new THREE.DirectionalLight(0xfff3e9, 3);
    key.position.set(80, -70, 160);
    scene.add(key);
    const rim = new THREE.DirectionalLight(0xc8d3e2, 1.1);
    rim.position.set(-70, 90, 60);
    scene.add(rim);
    const grid = new THREE.GridHelper(Math.max(220, extent * 1.5), 22, 0x525b69, 0x373f4b);
    grid.rotation.x = Math.PI / 2;
    grid.position.z = -0.15;
    scene.add(grid);
    const bedGeometry = new THREE.PlaneGeometry(Math.max(220, extent * 1.5), Math.max(220, extent * 1.5));
    const bedMaterial = new THREE.MeshBasicMaterial({ color: 0x20252d, opacity: 0.3, transparent: true, side: THREE.DoubleSide });
    const bed = new THREE.Mesh(bedGeometry, bedMaterial);
    bed.position.z = -0.3;
    scene.add(bed);
    const geometry = new THREE.BufferGeometry();
    if (model) {
      geometry.setAttribute('position', new THREE.BufferAttribute(model.positions, 3));
      geometry.setAttribute('normal', new THREE.BufferAttribute(model.normals, 3));
    }
    const material = new THREE.MeshStandardMaterial({ color: 0xc8d2e1, roughness: 0.54, metalness: 0.18, side: THREE.DoubleSide });
    const mesh = new THREE.Mesh(geometry, material);
    scene.add(mesh);
    const pointMaterial = new THREE.PointsMaterial({ color: 0x91b9ed, size: Math.max(0.12, extent * 0.003), sizeAttenuation: true });
    const points = new THREE.Points(geometry, pointMaterial);
    if (model && orientation) {
      const transform = new THREE.Matrix4().fromArray(placementPreviewMatrix(model.dimensions, orientation));
      mesh.matrixAutoUpdate = false; mesh.matrix.copy(transform);
      points.matrixAutoUpdate = false; points.matrix.copy(transform);
    }
    points.visible = false;
    scene.add(points);
    const plane = new THREE.Plane(new THREE.Vector3(0, 0, -1), 0);
    const sectionMaterial = new THREE.LineBasicMaterial({ color: 0xf16b4b, depthTest: false });
    const section = new THREE.LineSegments(new THREE.BufferGeometry(), sectionMaterial);
    section.renderOrder = 2;
    scene.add(section);
    sceneApi.current = { mesh, points, material, pointMaterial, controls, section, plane };
    const resize = () => {
      const width = element.clientWidth;
      const height = element.clientHeight;
      if (!width || !height) return;
      camera.aspect = width / height;
      const fit = viewerFrame(displayedDimensions, camera.aspect);
      controls.target.set(0, 0, displayedDimensions[2] / 2);
      camera.position.copy(new THREE.Vector3(0.95, -1.2, 0.95).normalize().multiplyScalar(fit.distance).add(controls.target));
      camera.near = fit.near;
      camera.far = fit.far;
      controls.minDistance = fit.radius * 0.1;
      controls.maxDistance = fit.distance * 10;
      controls.update();
      controls.saveState();
      camera.updateProjectionMatrix();
      renderer.setSize(width, height);
    };
    const observer = new ResizeObserver(resize);
    observer.observe(element);
    resize();
    const contextLost = (event: Event) => { event.preventDefault(); setError('Контекст 3D потерян. Повторно откройте модель.'); };
    renderer.domElement.addEventListener('webglcontextlost', contextLost);
    let frame = 0;
    let lastTime = 0;
    const animate = (time: number) => {
      frame = requestAnimationFrame(animate);
      controls.update(Math.min((time - lastTime) / 1000, 0.1));
      lastTime = time;
      renderer.render(scene, camera);
    };
    frame = requestAnimationFrame(animate);
    return () => {
      cancelAnimationFrame(frame);
      observer.disconnect();
      controls.dispose();
      geometry.dispose();
      material.dispose();
      pointMaterial.dispose();
      section.geometry.dispose();
      sectionMaterial.dispose();
      grid.geometry.dispose();
      const gridMaterials = Array.isArray(grid.material) ? grid.material : [grid.material];
      gridMaterials.forEach(value => value.dispose());
      bedGeometry.dispose();
      bedMaterial.dispose();
      renderer.domElement.removeEventListener('webglcontextlost', contextLost);
      renderer.dispose();
      renderer.forceContextLoss();
      renderer.domElement.remove();
      sceneApi.current = null;
    };
  }, [model, orientation]);

  useEffect(() => { if (sceneApi.current) {
    sceneApi.current.material.wireframe = view === 'wire';
    sceneApi.current.mesh.visible = view !== 'points';
    sceneApi.current.points.visible = view === 'points';
  } }, [view, model, orientation]);
  useEffect(() => { if (sceneApi.current) sceneApi.current.controls.autoRotate = rotating; }, [rotating, model, orientation]);
  useEffect(() => {
    const api = sceneApi.current;
    if (!api) return;
    api.plane.constant = sectionZ;
    api.material.clippingPlanes = sectionEnabled && !orientation ? [api.plane] : [];
    api.pointMaterial.clippingPlanes = sectionEnabled && !orientation ? [api.plane] : [];
    const geometry = new THREE.BufferGeometry();
    if (sectionEnabled && !orientation && currentSection?.result) geometry.setAttribute('position', new THREE.BufferAttribute(currentSection.result.segments, 3));
    api.section.geometry.dispose();
    api.section.geometry = geometry;
    api.section.visible = sectionEnabled && !orientation && !!currentSection?.result;
  }, [model, sectionEnabled, sectionZ, currentSection, orientation]);

  return <div className="viewer-stage" data-view={view} data-orientation-preview={orientation?.orientationId ?? 'none'}>
    <div ref={host} className="viewer-canvas" role="img" aria-label={model ? `Трёхмерная модель ${model.name}. Вращение мышью, масштабирование колёсиком.` : 'Пустой трёхмерный просмотрщик'} />
    <div className="viewer-top"><span className="viewer-chip"><span className="dot" /> {orientation ? 'Предпросмотр поворота · файл не изменён' : model ? 'STL загружен' : 'Ожидание модели'}</span><div className="view-modes" role="group" aria-label="Отображение модели"><button type="button" aria-pressed={view === 'solid'} onClick={() => setView('solid')}>Поверхность</button><button type="button" aria-label="Каркас модели" aria-pressed={view === 'wire'} onClick={() => setView('wire')}>Рёбра</button><button type="button" aria-pressed={view === 'points'} onClick={() => setView('points')}>Точки</button></div></div>
    {children}
    {model && <div className="section-controls" data-section-height={currentSection?.result ? sectionZ : undefined} data-section-segments={currentSection?.result ? currentSection.result.segments.length / 6 : undefined} data-section-status={sectionEnabled ? currentSection?.error ? 'error' : currentSection?.result?.status ?? 'pending' : 'off'}>
      <label className="section-toggle"><input type="checkbox" checked={sectionEnabled && !orientation} disabled={!!orientation} onChange={event => setSectionEnabled(event.target.checked)} aria-label="Сечение модели" />Сечение Z <span>АНАЛИЗ ГЕОМЕТРИИ</span></label>
      {orientation && <small>Сечение доступно после применения поворота.</small>}
      {sectionEnabled && !orientation && <>
        <label className="section-height">Высота <output>{sectionZ.toFixed(2)} {unitsConfirmed ? 'мм' : 'ед. STL'}</output>
          <input type="range" min="0" max="100" step="0.1" value={sectionPercent} aria-label="Высота сечения" aria-valuetext={`${sectionZ.toFixed(2)} ${unitsConfirmed ? 'мм' : 'единиц STL'}`} onChange={event => setSectionPercent(Number(event.target.value))} />
        </label>
        <div className="section-status" role="status">{currentSection?.error ?? (!currentSection?.result ? 'Расчёт сечения…' :
          currentSection.result.status === 'closed' ? `Замкнутых контуров: ${currentSection.result.closedContours}` :
          currentSection.result.status === 'open' ? `Разрыв контура · концов: ${currentSection.result.openEndpoints}` :
          currentSection.result.status === 'empty' ? 'Нет пересечений' : 'Неоднозначное сечение · касание, совпадение или ветвление')}
        </div>
        <small>От основания модели. Без проверки самопересечений; не траектория печати.</small>
      </>}
    </div>}
    {loading && <div className="viewer-overlay"><span className="spinner" /> Чтение геометрии…</div>}
    {!model && !loading && !error && <div className="viewer-overlay"><Icon name="cube" size={40} /><span>Добавьте STL или откройте демо-деталь</span></div>}
    {error && <div className="viewer-overlay error-text" role="alert">{error}</div>}
    <div className="axis"><span className="axis-z">Z</span><span className="axis-y">Y</span><span className="axis-x">X</span><i /></div>
    <div className="viewer-bottom"><span>ЛКМ — вращать · Колесо — масштаб · ПКМ — сдвиг</span><div className="viewer-tools">
      <button type="button" className={rotating ? 'icon-button selected' : 'icon-button'} title="Автовращение" aria-label="Автовращение" aria-pressed={rotating} onClick={() => setRotating(value => !value)}><Icon name="rotate" /></button>
      <button type="button" className="icon-button" title="Сбросить камеру" aria-label="Сбросить камеру" onClick={() => sceneApi.current?.controls.reset()}><Icon name="expand" /></button>
    </div></div>
  </div>;
}
