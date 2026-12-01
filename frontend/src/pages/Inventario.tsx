import { ArchiveBoxIcon } from '@heroicons/react/24/outline'
import { Panel } from '../components/Panel'
import { ScaledStage } from '../components/ScaledStage'
import { WallTopbar } from '../components/WallTopbar'

// Módulo en preparación: todavía no maneja datos.
export function Inventario() {
  return (
    <ScaledStage>
      <WallTopbar activo="Inventario" />

      <div style={{ height: 40, flex: '0 0 auto', display: 'flex', alignItems: 'baseline', gap: 14 }}>
        <div style={{ fontSize: 26, fontWeight: 600, letterSpacing: '-0.015em' }}>Inventario</div>
      </div>

      <Panel style={{ flex: '1 1 auto', minHeight: 0, alignItems: 'center', justifyContent: 'center', gap: 14 }}>
        <ArchiveBoxIcon style={{ width: 56, height: 56, color: 'var(--tx-dim)' }} />
        <div style={{ fontSize: 20, fontWeight: 600 }}>Módulo en preparación</div>
        <div style={{ fontSize: 15, color: 'var(--tx-muted)' }}>Aquí irá el inventario de equipos. Todavía no hay datos.</div>
      </Panel>
    </ScaledStage>
  )
}
