import { CheckIcon, ChevronDownIcon, ChevronLeftIcon, ChevronRightIcon, MinusIcon } from '@heroicons/react/24/outline'
import { useEffect, useState, type CSSProperties, type Dispatch, type SetStateAction } from 'react'
import { api, type IncidenteGrupo, type IncidenteItem, type IncidentesAgrupados } from '../api/client'
import { TIPO_LABELS } from '../lib/incidentes'
import { ESTACION_COLOR } from '../lib/theme'

// Historial de incidentes: paginado, con las caídas simultáneas de una vía agrupadas
// para etiquetarlas de una sola vez.

const POR_PAGINA = 20
const COLUMNAS = '34px 1.5fr 0.9fr 60px 1.1fr 1.1fr 88px 130px 1.9fr'
const gris = 'var(--tx-muted)'

const fila: CSSProperties = {
  display: 'grid', gridTemplateColumns: COLUMNAS, gap: 12, alignItems: 'center', cursor: 'pointer',
  fontSize: 15, fontVariantNumeric: 'tabular-nums', padding: '8px 0', borderBottom: '1px solid rgb(var(--ov) / 0.05)',
}
const recorte: CSSProperties = { minWidth: 0, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }

function dur(min?: number | null) {
  if (min == null) return 'activo'
  if (min < 60) return `${min}m`
  const h = Math.floor(min / 60), m = min % 60
  return m > 0 ? `${h}h ${m}m` : `${h}h`
}
const fmt = (s?: string) => s
  ? new Date(s).toLocaleString('es-PE', { hour12: false, day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' })
  : '—'

// El valor más repetido de una lista (para resumir la causa de un grupo)
function masFrecuente(valores: string[]) {
  const n = new Map<string, number>()
  valores.forEach(v => n.set(v, (n.get(v) ?? 0) + 1))
  return [...n].sort((a, b) => b[1] - a[1])[0]?.[0]
}

type Marca = 'si' | 'no' | 'parcial'

function Casilla({ marca, etiqueta, onClick }: { marca: Marca; etiqueta: string; onClick: () => void }) {
  const on = marca !== 'no'
  return (
    <button type="button" role="checkbox" aria-checked={marca === 'parcial' ? 'mixed' : on} aria-label={etiqueta}
      onClick={e => { e.stopPropagation(); onClick() }} style={{
        width: 19, height: 19, borderRadius: 6, padding: 0, border: 'none', cursor: 'pointer',
        display: 'flex', alignItems: 'center', justifyContent: 'center',
        color: 'light-dark(oklch(0.973 0.028 200), oklch(0.18 0.04 200))',
        background: on ? 'light-dark(oklch(0.510 0.121 200), oklch(0.80 0.11 200))' : 'transparent',
        boxShadow: on ? 'none' : 'inset 0 0 0 1px light-dark(oklch(0.780 0.010 265), oklch(0.40 0.015 265))',
      }}>
      {marca === 'si' ? <CheckIcon style={{ width: 14, height: 14, strokeWidth: 3 }} />
        : marca === 'parcial' ? <MinusIcon style={{ width: 14, height: 14, strokeWidth: 3 }} /> : null}
    </button>
  )
}

function Etiqueta({ tipo }: { tipo: IncidenteItem['tipo'] | 'Mixto' }) {
  const real = tipo === 'Real'
  return (
    <span style={{
      padding: '3px 10px', borderRadius: 8, fontSize: 13, fontWeight: 600, whiteSpace: 'nowrap',
      color: real ? 'light-dark(oklch(0.477 0.143 22), oklch(0.86 0.13 22))' : gris,
      background: real ? 'light-dark(oklch(0.702 0.143 22 / 0.28), oklch(0.45 0.13 22 / 0.28))' : 'rgb(var(--s3) / 0.45)',
    }}>{tipo === 'Mixto' ? 'Mixto' : TIPO_LABELS[tipo]}</span>
  )
}

// Si ya se etiquetó con un motivo, se muestra el motivo; si no, la causa detectada
function Detalle({ motivo, causa }: { motivo?: string; causa?: string }) {
  return (
    <div style={{ ...recorte, fontSize: 14, color: motivo ? 'var(--tx-2)' : gris, fontWeight: motivo ? 600 : 400 }}
      title={[motivo, causa].filter(Boolean).join(' · ')}>{motivo || causa || '—'}</div>
  )
}

interface Props {
  dias: number; estacion: string; soloAbiertos: boolean; version: number; puedeEtiquetar: boolean
  selected: Set<number>; setSelected: Dispatch<SetStateAction<Set<number>>>
}

export function HistorialIncidentes({ dias, estacion, soloAbiertos, version, puedeEtiquetar, selected, setSelected }: Props) {
  const filtros = `${dias}|${estacion}|${soloAbiertos}`
  const [pag, setPag] = useState({ filtros, page: 1 })
  const page = pag.filtros === filtros ? pag.page : 1
  const irA = (p: number) => setPag({ filtros, page: p })
  const [data, setData] = useState<IncidentesAgrupados | null>(null)
  const [abiertos, setAbiertos] = useState<Set<string>>(new Set())
  const [error, setError] = useState(false)

  useEffect(() => {
    let vigente = true     // descarta respuestas de filtros anteriores que lleguen tarde
    api.incidentesAgrupados({ dias, estacion: estacion || undefined, soloAbiertos: soloAbiertos || undefined, page, pageSize: POR_PAGINA })
      .then(d => { if (vigente) { setData(d); setError(false) } })
      .catch(() => { if (vigente) setError(true) })    // se mantiene el último dato bueno
    return () => { vigente = false }
  }, [dias, estacion, soloAbiertos, page, version])

  const marcaDe = (ids: number[]): Marca => {
    const n = ids.filter(id => selected.has(id)).length
    return n === 0 ? 'no' : n === ids.length ? 'si' : 'parcial'
  }
  // Marca todos; si ya estaban todos marcados, los desmarca
  const alternar = (ids: number[]) => setSelected(prev => {
    const n = new Set(prev)
    const quitar = ids.every(id => n.has(id))
    ids.forEach(id => quitar ? n.delete(id) : n.add(id))
    return n
  })
  const desplegar = (key: string) => setAbiertos(prev => {
    const n = new Set(prev); n.has(key) ? n.delete(key) : n.add(key); return n
  })

  const grupos = data?.grupos ?? []
  const idsPagina = grupos.flatMap(g => g.items.map(i => i.id))

  const filaEquipo = (inc: IncidenteItem, hijo: boolean) => (
    <div key={inc.id} onClick={() => puedeEtiquetar && alternar([inc.id])}
      style={{ ...fila, cursor: puedeEtiquetar ? 'pointer' : 'default', background: hijo ? 'rgb(var(--ov) / 0.025)' : undefined }}>
      <div>{puedeEtiquetar && <Casilla marca={marcaDe([inc.id])} etiqueta={`Marcar ${inc.equipoNombre}`} onClick={() => alternar([inc.id])} />}</div>
      <div style={{ ...recorte, fontWeight: hijo ? 500 : 600, paddingLeft: hijo ? 26 : 0 }}>{inc.equipoNombre}</div>
      <div style={{ fontWeight: 600, color: ESTACION_COLOR[inc.estacion] ?? gris }}>{hijo ? '' : inc.estacion}</div>
      <div style={{ color: gris }}>{hijo ? '' : inc.via}</div>
      <div style={{ color: gris }}>{fmt(inc.inicio)}</div>
      <div style={{ color: gris }}>{fmt(inc.fin)}</div>
      <div style={{ fontWeight: 600, color: inc.fin ? 'var(--tx-2)' : 'light-dark(oklch(0.477 0.143 62), oklch(0.86 0.13 62))' }}>{dur(inc.duracionMin)}</div>
      <div><Etiqueta tipo={inc.tipo} /></div>
      <Detalle motivo={inc.motivo} causa={inc.causa} />
    </div>
  )

  const filaGrupo = (g: IncidenteGrupo) => {
    const ids = g.items.map(i => i.id)
    const abierto = abiertos.has(g.key)
    const activo = g.items.some(i => !i.fin)
    const inicio = g.items.map(i => i.inicio).sort()[0]
    const fin = activo ? undefined : g.items.map(i => i.fin!).sort()[g.items.length - 1]
    const tipo = g.items.every(i => i.tipo === g.items[0].tipo) ? g.items[0].tipo : 'Mixto'
    const motivos = new Set(g.items.map(i => i.motivo ?? ''))
    return (
      <div key={g.key}>
        <div onClick={() => desplegar(g.key)} style={fila}>
          <div>{puedeEtiquetar && <Casilla marca={marcaDe(ids)} etiqueta={`Marcar los ${ids.length} equipos de la vía ${g.via}`} onClick={() => alternar(ids)} />}</div>
          <button type="button" aria-expanded={abierto} onClick={e => { e.stopPropagation(); desplegar(g.key) }}
            style={{ display: 'flex', alignItems: 'center', gap: 8, minWidth: 0, padding: 0, border: 'none', background: 'none', cursor: 'pointer', color: 'var(--tx)', font: 'inherit', fontWeight: 700, textAlign: 'left' }}>
            {abierto ? <ChevronDownIcon style={{ width: 16, height: 16, flex: '0 0 auto' }} /> : <ChevronRightIcon style={{ width: 16, height: 16, flex: '0 0 auto' }} />}
            <span style={recorte}>{g.viaCompleta ? `Vía completa · ${g.equipos} equipos` : `${g.equipos} de ${g.equiposTotal} equipos`}</span>
          </button>
          <div style={{ fontWeight: 600, color: ESTACION_COLOR[g.estacion] ?? gris }}>{g.estacion}</div>
          <div style={{ fontWeight: 700 }}>{g.via}</div>
          <div style={{ color: gris }}>{fmt(inicio)}</div>
          <div style={{ color: gris }}>{fmt(fin)}</div>
          <div style={{ fontWeight: 600, color: activo ? 'light-dark(oklch(0.477 0.143 62), oklch(0.86 0.13 62))' : 'var(--tx-2)' }}>
            {activo ? 'activo' : dur(Math.max(...g.items.map(i => i.duracionMin ?? 0)))}
          </div>
          <div><Etiqueta tipo={tipo} /></div>
          <Detalle motivo={motivos.size === 1 ? g.items[0].motivo : undefined}
            causa={masFrecuente(g.items.map(i => i.causa ?? '').filter(Boolean))} />
        </div>
        {abierto && g.items.map(i => filaEquipo(i, true))}
      </div>
    )
  }

  return (
    <>
      <div style={{ display: 'grid', gridTemplateColumns: COLUMNAS, gap: 12, alignItems: 'center', padding: '11px 0 8px', fontSize: 13, fontWeight: 600, letterSpacing: '0.06em', textTransform: 'uppercase', color: 'var(--tx-dim)', borderBottom: '1px solid rgb(var(--ov) / 0.07)' }}>
        <div>{puedeEtiquetar && idsPagina.length > 0 && <Casilla marca={marcaDe(idsPagina)} etiqueta="Marcar toda la página" onClick={() => alternar(idsPagina)} />}</div>
        <div>Equipo</div><div>Estación</div><div>Vía</div><div>Inicio</div><div>Fin</div><div>Duración</div><div>Tipo</div><div>Motivo / causa</div>
      </div>

      {error && <div role="alert" style={{ color: 'light-dark(oklch(0.52 0.18 25), oklch(0.76 0.13 25))', fontSize: 14, padding: '8px 0' }}>No se pudo actualizar el historial</div>}
      {data && grupos.length === 0 && <div style={{ color: gris, fontSize: 14, textAlign: 'center', padding: 24 }}>Sin incidentes en el período</div>}

      {grupos.map(g => g.items.length === 1 ? filaEquipo(g.items[0], false) : filaGrupo(g))}

      {data && data.totalGrupos > 0 && (
        <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', paddingTop: 12, fontSize: 14, color: gris }}>
          <div>
            {data.totalIncidentes.toLocaleString('es-PE')} incidentes en {data.totalGrupos.toLocaleString('es-PE')} filas
            {selected.size > 0 && (
              <> · {selected.size} marcados <button type="button" onClick={() => setSelected(new Set())}
                style={{ border: 'none', background: 'none', padding: 0, cursor: 'pointer', color: 'inherit', font: 'inherit', textDecoration: 'underline' }}>quitar marcas</button></>
            )}
          </div>
          <div style={{ display: 'flex', alignItems: 'center', gap: 12 }}>
            <Paso deshabilitado={data.page <= 1} onClick={() => irA(data.page - 1)}><ChevronLeftIcon style={{ width: 16, height: 16 }} />Anterior</Paso>
            <span>Página {data.page} de {data.paginas}</span>
            <Paso deshabilitado={data.page >= data.paginas} onClick={() => irA(data.page + 1)}>Siguiente<ChevronRightIcon style={{ width: 16, height: 16 }} /></Paso>
          </div>
        </div>
      )}
    </>
  )
}

function Paso({ deshabilitado, onClick, children }: { deshabilitado: boolean; onClick: () => void; children: React.ReactNode }) {
  return (
    <button type="button" disabled={deshabilitado} onClick={onClick} style={{
      display: 'flex', alignItems: 'center', gap: 4, padding: '7px 14px', borderRadius: 10, border: 'none', font: 'inherit', fontWeight: 600,
      cursor: deshabilitado ? 'default' : 'pointer', opacity: deshabilitado ? 0.4 : 1,
      color: 'var(--tx-2)', background: 'rgb(var(--s2) / 0.80)', boxShadow: 'inset 0 0 0 1px rgb(var(--ov) / 0.07)',
    }}>{children}</button>
  )
}
