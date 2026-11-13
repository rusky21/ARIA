import { catalogSnapshotSchema } from './contracts';
import type { CatalogSnapshot, GeometryReport, ProfileResolution, ReferenceSliceResult, RunRequest, RunResult } from './contracts';

const browserSource = 'Браузерный mock · учебные значения';
export const browserCatalog: CatalogSnapshot = catalogSnapshotSchema.parse({
  schemaVersion: 1, catalogId: 'browser-demo-catalog', version: 'browser-demo-1.0.0', simulated: true,
  printers: [
    { id: 'demo-fdm-01', name: 'FDM · 01', buildVolumeMm: [220, 220, 250], materialIds: ['demo-pla', 'demo-petg'], simulated: true },
    { id: 'demo-fdm-02', name: 'FDM · 02', buildVolumeMm: [120, 120, 120], materialIds: ['demo-pla'], simulated: true },
  ],
  materials: [
    { id: 'demo-petg', name: 'PETG', minimumNozzleTemperatureC: 230, maximumNozzleTemperatureC: 250,
      minimumBedTemperatureC: 70, maximumBedTemperatureC: 90, simulated: true },
    { id: 'demo-pla', name: 'PLA', minimumNozzleTemperatureC: 200, maximumNozzleTemperatureC: 220,
      minimumBedTemperatureC: 50, maximumBedTemperatureC: 70, simulated: true },
  ],
  profiles: [
    { id: 'demo-pla-fdm-01', version: '1.0.0', sha256: '1'.repeat(64), printerId: 'demo-fdm-01', materialId: 'demo-pla', simulated: true, source: browserSource },
    { id: 'demo-petg-fdm-01', version: '1.0.0', sha256: '2'.repeat(64), printerId: 'demo-fdm-01', materialId: 'demo-petg', simulated: true, source: browserSource },
    { id: 'demo-pla-fdm-02', version: '1.0.0', sha256: '3'.repeat(64), printerId: 'demo-fdm-02', materialId: 'demo-pla', simulated: true, source: browserSource },
  ],
});

export function compatibleProfile(catalog: CatalogSnapshot, printerId: string, materialId: string): boolean {
  return catalog.profiles.some(profile => profile.printerId === printerId && profile.materialId === materialId);
}

export function referenceMatchesProfile(request: Pick<RunRequest, 'runId' | 'modelId' | 'revision' | 'materialId' | 'printerId'>,
  result: ReferenceSliceResult, profile: ProfileResolution | null): boolean {
  const artifact = result.artifact;
  return !!profile && artifact.runId === request.runId && artifact.modelId === request.modelId &&
    artifact.modelSha256 === profile.modelSha256 && artifact.profileSha256 === profile.profileSha256 &&
    artifact.purpose === 'reference-only' && artifact.slicerVersion === '2.9.6' &&
    result.revision === request.revision && result.materialId === request.materialId && result.printerId === request.printerId &&
    result.profileId === profile.profileId && result.layerHeightMm === profile.layerHeightMm && result.infillPercent === profile.infillPercent &&
    result.nozzleTemperatureC === profile.nozzleTemperatureC && result.bedTemperatureC === profile.bedTemperatureC;
}

export function assertProfileBinding(request: RunRequest, profile: ProfileResolution, catalog: CatalogSnapshot,
  modelSha256: string | undefined, geometry?: GeometryReport): void {
  const descriptor = catalog.profiles.find(value => value.id === profile.profileId);
  const printer = catalog.printers.find(value => value.id === request.printerId);
  const material = catalog.materials.find(value => value.id === request.materialId);
  if (!request.unitsConfirmed || !modelSha256 || profile.modelId !== request.modelId || profile.modelSha256 !== modelSha256 ||
      profile.printerId !== request.printerId || profile.materialId !== request.materialId || !descriptor || !printer || !material ||
      descriptor.printerId !== request.printerId || descriptor.materialId !== request.materialId ||
      descriptor.sha256 !== profile.profileSha256 || descriptor.version !== profile.profileVersion || descriptor.source !== profile.source ||
      profile.catalogVersion !== catalog.version || !printer.materialIds.includes(request.materialId) ||
      printer.buildVolumeMm.some((value, index) => value !== profile.buildVolumeMm[index]) ||
      profile.nozzleTemperatureC < material.minimumNozzleTemperatureC || profile.nozzleTemperatureC > material.maximumNozzleTemperatureC ||
      profile.bedTemperatureC < material.minimumBedTemperatureC || profile.bedTemperatureC > material.maximumBedTemperatureC ||
      (geometry && (geometry.modelId !== request.modelId || geometry.sha256 !== modelSha256 ||
        !geometry.topology.closedEdgeManifold || geometry.topology.inconsistentWindingEdgeCount !== 0 ||
        geometry.dimensionsMm.some((value, index) => value > printer.buildVolumeMm[index])))) {
    throw new Error('Нарушен контракт выбранного профиля: модель, каталог или параметры не совпадают.');
  }
}

export function resultMatchesProfile(request: Pick<RunRequest, 'modelId' | 'revision' | 'materialId' | 'printerId'>,
  result: RunResult, profile: ProfileResolution | null): boolean {
  return !!profile && result.modelId === request.modelId && result.revision === request.revision &&
    result.materialId === request.materialId && result.printerId === request.printerId &&
    result.profileId === profile.profileId && result.profileSha256 === profile.profileSha256 &&
    result.layerHeightMm === profile.layerHeightMm && result.infillPercent === profile.infillPercent &&
    result.nozzleTemperatureC === profile.nozzleTemperatureC && result.bedTemperatureC === profile.bedTemperatureC;
}
