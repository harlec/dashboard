import { useEffect, useState } from 'react'
import { inventarioApi, type Conteo, type Resumen } from '../../api/inventario'

function useResumen() {
  const [data, setData] = useState<Resumen | null>(null)
  const [err, setErr] = useState('')
  useEffect(() => { inventarioApi.resumen().then(setData).catch(e => setErr(e.message)) }, [])
  return { data, err }
}

function Barras({ titulo, datos }: { titulo: string; datos: Conteo[] }) {
  const max = Math.max(1, ...datos.map(d => d.total))
  return (
    <div className="bit-card">
      <h2 className="bit-title mb-3">{titulo}</h2>
      {datos.length === 0 && <div className="bit-note">Sin datos</div>}
      {datos.map(d => (
        <div key={d.nombre} style={{ marginBottom: 10 }}>
          <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: 15, color: 'var(--tx)' }}>
            <span>{d.nombre}</span><span style={{ fontWeight: 700, fontVariantNumeric: 'tabular-nums' }}>{d.total}</span>
          </div>
          <div style={{ height: 8, borderRadius: 999, background: 'rgb(var(--ov) / 0.07)' }}>
            <div style={{ width: `${Math.round(d.total / max * 100)}%`, height: '100%', borderRadius: 999, background: 'light-dark(oklch(0.55 0.12 195), oklch(0.80 0.11 195))' }} />
          </div>
        </div>
      ))}
    </div>
  )
}

export function Dashboard() {
  const { data: r, err } = useResumen()
  const tarjetas = [
    { titulo: 'Activos', valor: r?.total, nota: r?.retirados ? `${r.retirados} retirados aparte` : 'sin contar retirados' },
    { titulo: 'Críticos', valor: r?.criticos, nota: 'criticidad crítica' },
    { titulo: 'Sin responsable', valor: r?.sinResponsable, nota: 'sin persona asignada' },
    { titulo: 'Con alertas', valor: r ? r.porRevisar + r.conFaltantes : undefined, nota: `${r?.porRevisar ?? 0} por revisar · ${r?.conFaltantes ?? 0} con datos faltantes` },
    { titulo: 'Garantías', valor: r?.garantiaPorVencer, nota: `por vencer en 90 días · ${r?.garantiaVencida ?? 0} vencidas` },
    { titulo: 'Suscripciones y licencias', valor: r ? r.suscripcionPorVencer : undefined,
      nota: r?.suscripciones ? `por vencer en 90 días · ${r.suscripcionVencida} vencidas · ${r.suscripciones} equipos` : 'aún sin datos de Aruba/GreenLake o Meraki' },
  ]
  return (
    <>
      {err && <div role="alert" className="bit-card bit-error">{err}</div>}
      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(6, 1fr)', gap: 13 }}>
        {tarjetas.map(t => (
          <div key={t.titulo} className="bit-card">
            <div className="bit-eyebrow">{t.titulo}</div>
            <div className="bit-big mt-2">{t.valor ?? '–'}</div>
            <div className="bit-note mt-1">{t.nota}</div>
          </div>
        ))}
      </div>
      <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr 1fr', gap: 13, alignItems: 'start' }}>
        <Barras titulo="Por sede" datos={r?.porSede ?? []} />
        <Barras titulo="Por categoría" datos={r?.porCategoria ?? []} />
        <Barras titulo="Por estado" datos={r?.porEstado ?? []} />
      </div>
    </>
  )
}

export function Reportes() {
  const { data: r, err } = useResumen()
  return (
    <>
      {err && <div role="alert" className="bit-card bit-error">{err}</div>}
      <div className="bit-card flex items-center justify-between gap-3">
        <div>
          <h2 className="bit-title">Inventario completo</h2>
          <div className="bit-note">Todos los activos con su código, ubicación, responsable y garantía. Para exportar una parte, filtra en la pestaña Inventario.</div>
        </div>
        <a className="sigma-btn rounded-xl py-2 px-5 font-bold whitespace-nowrap" href={inventarioApi.exportarUrl({})} download>Exportar a Excel</a>
      </div>
      <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 13, alignItems: 'start' }}>
        <Barras titulo="Activos por tipo" datos={r?.porTipo ?? []} />
        <Barras titulo="Activos por sede" datos={r?.porSede ?? []} />
      </div>
    </>
  )
}
