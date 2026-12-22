import {
  ArchiveBoxIcon, BookOpenIcon, ChartBarIcon, Cog6ToothIcon, DocumentTextIcon, ExclamationTriangleIcon, GlobeAltIcon,
  MapIcon, PhoneArrowUpRightIcon, PresentationChartLineIcon, ScaleIcon, SignalIcon, ShieldExclamationIcon, Squares2X2Icon, TruckIcon, ViewfinderCircleIcon, WrenchScrewdriverIcon,
} from '@heroicons/react/24/outline'

type Icono = typeof Squares2X2Icon
export interface NavLink { to: string; label: string; Icon: Icono; soloTi?: boolean }
export interface NavGrupo { label: string; Icon: Icono; hijos: NavLink[] }
export type NavEntrada = NavLink | NavGrupo

export const esGrupo = (e: NavEntrada): e is NavGrupo => 'hijos' in e

// Única navegación de Sigma: la usan la barra principal, la de Bitácora y el Muro NOC.
// Oficios: oculto del menú mientras se termina de probar.
const NAV: NavEntrada[] = [
  { to: '/', label: 'Panel de control', Icon: Squares2X2Icon },
  { to: '/redes', label: 'Redes y comunicaciones', Icon: SignalIcon },
  { label: 'Operación', Icon: WrenchScrewdriverIcon, hijos: [
    { to: '/vias',          label: 'Vías',          Icon: MapIcon },
    { to: '/transitos',     label: 'Tránsitos',     Icon: TruckIcon },
    { to: '/discrepancias', label: 'Discrepancias', Icon: ScaleIcon },
    { to: '/ocr',           label: 'OCR Placas',    Icon: ViewfinderCircleIcon },
    { to: '/red',           label: 'Red',           Icon: GlobeAltIcon },
    { to: '/postes-sos',     label: 'Postes SOS',    Icon: PhoneArrowUpRightIcon },
  ] },
  { label: 'Incidencias', Icon: ShieldExclamationIcon, hijos: [
    { to: '/incidentes', label: 'Incidentes',  Icon: ExclamationTriangleIcon },
    { to: '/reporte',    label: 'Reporte SLA', Icon: ChartBarIcon },
    { to: '/analisis-caidas', label: 'Análisis de caídas', Icon: PresentationChartLineIcon },
    { to: '/bitacora',   label: 'Bitácora',    Icon: BookOpenIcon, soloTi: true },
  ] },
  { to: '/inventario', label: 'Inventario', Icon: ArchiveBoxIcon, soloTi: true },
  { to: '/reportes',   label: 'Reportes',   Icon: DocumentTextIcon },
  { to: '/admin',      label: 'Admin',      Icon: Cog6ToothIcon },
]

export function menuPara(rol?: string): NavEntrada[] {
  const visible = (l: NavLink) => !l.soloTi || rol === 'admin' || rol === 'ti'
  return NAV.flatMap((e): NavEntrada[] => {
    if (!esGrupo(e)) return visible(e) ? [e] : []
    const hijos = e.hijos.filter(visible)
    return hijos.length ? [{ ...e, hijos }] : []
  })
}
