import { ArchiveBoxIcon, ChartBarIcon, ChartPieIcon, Cog6ToothIcon, UsersIcon } from '@heroicons/react/24/outline'
import { useCallback, useEffect, useState } from 'react'
import { Navigate, NavLink, useParams } from 'react-router-dom'
import { inventarioApi, type Catalogos } from '../api/inventario'
import { Panel } from '../components/Panel'
import { ScaledPage } from '../components/ScaledStage'
import { WallTopbar } from '../components/WallTopbar'
import { Activos } from './inventario/Activos'
import { Ajustes } from './inventario/Ajustes'
import { Personas } from './inventario/Personas'
import { Dashboard, Reportes } from './inventario/Resumen'

const ITEMS = [
  { id: 'dashboard', label: 'Dashboard',  Icon: ChartPieIcon,   texto: 'resumen de los activos registrados' },
  { id: 'activos',   label: 'Inventario', Icon: ArchiveBoxIcon, texto: 'elementos de configuración (CI) con código automático por clase, sede y zona' },
  { id: 'personas',  label: 'Personas',   Icon: UsersIcon,      texto: 'a quién se asigna cada activo' },
  { id: 'reportes',  label: 'Reportes',   Icon: ChartBarIcon,   texto: 'exportación y totales' },
  { id: 'ajustes',   label: 'Ajustes',    Icon: Cog6ToothIcon,  texto: 'sedes, zonas, categorías y demás' },
]

export function Inventario() {
  const { seccion = 'dashboard' } = useParams()
  const actual = ITEMS.find(i => i.id === seccion)
  const [cat, setCat] = useState<Catalogos | null>(null)
  const [err, setErr] = useState('')

  const cargarCatalogos = useCallback(
    () => inventarioApi.catalogos().then(c => { setCat(c); setErr('') }).catch(e => setErr(e.message)), [])
  useEffect(() => { cargarCatalogos() }, [cargarCatalogos])

  if (!actual) return <Navigate to="/inventario" replace />

  return (
    <ScaledPage>
      <WallTopbar activo="Inventario" />

      <div style={{ flex: '1 0 auto', display: 'grid', gridTemplateColumns: '250px 1fr', gap: 13, alignItems: 'start' }}>
        <Panel style={{ padding: '16px 12px', minHeight: 940 }}>
          <nav aria-label="Secciones de Inventario" style={{ display: 'flex', flexDirection: 'column', gap: 4 }}>
            {ITEMS.map(i => {
              const activo = i.id === actual.id
              return (
                <NavLink key={i.id} to={`/inventario/${i.id}`} aria-current={activo ? 'page' : undefined} style={{
                  position: 'relative', display: 'flex', alignItems: 'center', gap: 12, padding: '12px 14px', borderRadius: 12,
                  textDecoration: 'none', fontSize: 16, fontWeight: activo ? 700 : 500,
                  color: activo ? 'var(--tx)' : 'var(--tx-muted)',
                  background: activo ? 'light-dark(oklch(0.916 0.032 210 / 0.75), oklch(0.34 0.045 210 / 0.75))' : 'transparent',
                }}>
                  {activo && <span aria-hidden style={{ position: 'absolute', left: 0, top: 10, bottom: 10, width: 3, borderRadius: 3, background: 'light-dark(oklch(0.488 0.121 195), oklch(0.84 0.11 195))' }} />}
                  <i.Icon style={{ width: 19, height: 19, flex: '0 0 auto' }} />
                  {i.label}
                </NavLink>
              )
            })}
          </nav>
        </Panel>

        <div style={{ minWidth: 0, display: 'flex', flexDirection: 'column', gap: 13 }}>
          <div style={{ display: 'flex', alignItems: 'baseline', gap: 14 }}>
            <div style={{ fontSize: 26, fontWeight: 600, letterSpacing: '-0.015em' }}>{actual.label}</div>
            <div style={{ fontSize: 15, fontWeight: 500, color: 'var(--tx-dim)' }}>{actual.texto}</div>
          </div>
          {err && <div role="alert" className="bit-card bit-error">No se pudo cargar el Inventario: {err}</div>}
          {cat && (
            actual.id === 'activos' ? <Activos cat={cat} />
            : actual.id === 'personas' ? <Personas cat={cat} />
            : actual.id === 'reportes' ? <Reportes />
            : actual.id === 'ajustes' ? <Ajustes cat={cat} onCambio={cargarCatalogos} />
            : <Dashboard />
          )}
        </div>
      </div>
    </ScaledPage>
  )
}
