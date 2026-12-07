import { useEffect, useState, type CSSProperties, type ReactNode } from 'react'
import { api, type ConfusionPar, type DiscrepanciasDetalle, type TransitoViaCatalogo, type ViaConteo, type ViaEvolucion } from '../api/client'
import { ESTACION_COLOR } from '../lib/theme'

// Pestañas de Discrepancias DAC: ranking de vías, detalle de una vía y listado de registros.
// Todas respetan el período elegido arriba, salvo la evolución diaria (ventana propia en días).

export interface FiltroPeriodo { periodo: string; desde?: string; hasta?: string }
export interface ViaElegida { estacion: string; via: string }

const ESTACIONES = ['FORTALEZA', 'HUARMEY', '402', 'VIRU', 'SANTA']
const POR_PAGINA = 25
const gris = 'var(--tx-muted)'
const rojo = 'light-dark(oklch(0.565 0.170 22), oklch(0.72 0.17 22))'
const ambar = 'light-dark(oklch(0.477 0.132 62), oklch(0.86 0.12 62))'
const celeste = 'light-dark(oklch(0.499 0.121 205), oklch(0.82 0.11 205))'

const colorPct = (pct: number) => pct >= 15 ? rojo : pct >= 10 ? ambar : 'var(--tx)'

const campo: CSSProperties = {
  colorScheme: 'var(--color-scheme)', padding: '8px 12px', borderRadius: 10, border: '1px solid rgb(var(--ov) / 0.10)',
  fontSize: 15, fontWeight: 500, color: 'var(--tx)', background: 'rgb(var(--s2))', cursor: 'pointer',
}
const chip = (activo: boolean): CSSProperties => ({
  padding: '7px 14px', borderRadius: 10, fontSize: 14, fontWeight: activo ? 600 : 500, cursor: 'pointer', whiteSpace: 'nowrap',
  color: activo ? 'var(--tx)' : 'var(--tx-muted)',
  background: activo ? 'light-dark(oklch(0.916 0.032 210 / 0.75), oklch(0.34 0.045 210 / 0.75))' : 'transparent',
  boxShadow: activo ? 'inset 0 0 0 1px light-dark(oklch(0.565 0.099 200 / 0.35), oklch(0.70 0.09 200 / 0.35))' : 'inset 0 0 0 1px rgb(var(--ov) / 0.08)',
})
const th: CSSProperties = { padding: '10px 14px', textAlign: 'left', fontSize: 13, fontWeight: 600, letterSpacing: '0.06em', textTransform: 'uppercase', color: 'var(--tx-dim)', borderBottom: '1px solid rgb(var(--ov) / 0.07)', whiteSpace: 'nowrap' }
const td: CSSProperties = { padding: '9px 14px', fontSize: 15, fontVariantNumeric: 'tabular-nums', borderBottom: '1px solid rgb(var(--ov) / 0.04)', whiteSpace: 'nowrap' }

function Caja({ titulo, sub, extra, children }: { titulo?: string; sub?: string; extra?: ReactNode; children: ReactNode }) {
  return (
    <div style={{ flex: '0 0 auto', minWidth: 0, borderRadius: 22, padding: '16px 22px', background: 'linear-gradient(180deg, rgb(var(--s1) / 0.92) 0%, rgb(var(--s0) / 0.92) 100%)', boxShadow: 'inset 0 1px 0 rgb(var(--ov) / 0.07), 0 14px 40px rgb(var(--shadow) / 0.32)' }}>
      {(titulo || extra) && (
        <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 14, marginBottom: 12 }}>
          <div style={{ display: 'flex', alignItems: 'baseline', gap: 13 }}>
            <div style={{ fontSize: 19, fontWeight: 600, letterSpacing: '-0.01em' }}>{titulo}</div>
            <div style={{ fontSize: 14, fontWeight: 500, color: 'var(--tx-dim)' }}>{sub}</div>
          </div>
          {extra}
        </div>
      )}
      {children}
    </div>
  )
}

function Vacio({ texto }: { texto: string }) {
  return <div style={{ padding: 36, textAlign: 'center', color: gris, fontSize: 14 }}>{texto}</div>
}

// ── Registros paginados (usado por "Detalle por Vía" y "Detalle de Registros") ──
function TablaRegistros({ filtro, estacion, via, placa }: { filtro: FiltroPeriodo; estacion?: string; via?: string; placa?: string }) {
  // La página se guarda junto con los filtros que la eligieron: al cambiar
  // cualquiera de ellos vuelve a 1 sin un efecto extra (ni una consulta de más).
  const clave = JSON.stringify([filtro, estacion, via, placa])
  const [pag, setPag] = useState({ clave, n: 1 })
  const pagina = pag.clave === clave ? pag.n : 1
  const irA = (n: number) => setPag({ clave, n })
  const [datos, setDatos] = useState<DiscrepanciasDetalle | null>(null)
  const [cargando, setCargando] = useState(true)
  const [error, setError] = useState(false)

  useEffect(() => {
    let vigente = true
    setCargando(true); setError(false)
    api.discrepanciasDetalle({ ...filtro, estacion, via, placa, pagina, porPagina: POR_PAGINA })
      .then(d => { if (vigente) setDatos(d) })
      .catch(() => { if (vigente) { setDatos(null); setError(true) } })
      .finally(() => { if (vigente) setCargando(false) })
    return () => { vigente = false }
  }, [filtro, estacion, via, placa, pagina])

  const exportar = () => {
    const q = new URLSearchParams(Object.fromEntries(
      Object.entries({ ...filtro, estacion, via, placa }).filter(([, v]) => v).map(([k, v]) => [k, String(v)])))
    window.open(`/api/discrepancias/csv?${q}`, '_blank')
  }
  const paginas = Math.max(1, Math.ceil((datos?.total ?? 0) / POR_PAGINA))

  return (
    <Caja
      titulo="Registros con discrepancia"
      sub={cargando ? 'cargando…' : `${(datos?.total ?? 0).toLocaleString('es-PE')} registros · últimos primero`}
      extra={<div onClick={exportar} style={chip(false)}>Exportar CSV</div>}
    >
      {error ? <Vacio texto="No se pudieron cargar los registros" />
        : !datos || datos.items.length === 0 ? <Vacio texto={cargando ? 'Cargando…' : 'Sin discrepancias con estos filtros'} />
        : (
          <div style={{ opacity: cargando ? 0.45 : 1 }}>
            <table style={{ width: '100%', borderCollapse: 'collapse' }}>
              <thead>
                <tr>{['Fecha', 'Estación', 'Vía', 'Ticket', 'Tabulada', 'Detectada', 'Placa cajero', 'Placa OCR', 'Cobrador'].map(h => <th key={h} style={th}>{h}</th>)}</tr>
              </thead>
              <tbody>
                {datos.items.map((r, i) => (
                  <tr key={i}>
                    <td style={{ ...td, color: gris }}>{r.fecha}</td>
                    <td style={{ ...td, color: ESTACION_COLOR[r.unidad] ?? gris, fontWeight: 600 }}>{r.unidad}</td>
                    <td style={{ ...td, fontWeight: 600 }}>{r.via || '—'}</td>
                    <td style={{ ...td, color: gris }}>{r.ticket || '—'}</td>
                    <td style={{ ...td, color: ambar, fontWeight: 600 }}>{r.catTabulada}</td>
                    <td style={{ ...td, color: celeste, fontWeight: 600 }}>{r.catDetectada}</td>
                    <td style={{ ...td, fontFamily: 'var(--app-font-mono)' }}>{r.placaTabulada || '—'}</td>
                    <td style={{ ...td, fontFamily: 'var(--app-font-mono)', color: gris }}>{r.placaDetectada || '—'}</td>
                    <td style={{ ...td, color: gris }}>{r.cobrador || '—'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
            {paginas > 1 && (
              <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'center', gap: 14, paddingTop: 14, fontSize: 14, color: gris }}>
                <div onClick={() => pagina > 1 && irA(pagina - 1)} style={{ ...chip(false), opacity: pagina <= 1 ? 0.35 : 1 }}>Anterior</div>
                <span>Página {pagina.toLocaleString('es-PE')} de {paginas.toLocaleString('es-PE')}</span>
                <div onClick={() => pagina < paginas && irA(pagina + 1)} style={{ ...chip(false), opacity: pagina >= paginas ? 0.35 : 1 }}>Siguiente</div>
              </div>
            )}
          </div>
        )}
    </Caja>
  )
}

// ── Todas las vías con discrepancias en el período ────────────────
export function TodasViasTab({ vias, cargando, onVer }: { vias: ViaConteo[]; cargando: boolean; onVer: (v: ViaElegida) => void }) {
  const [estacion, setEstacion] = useState('')
  const filas = estacion ? vias.filter(v => v.estacion === estacion) : vias

  return (
    <Caja
      titulo="Vías con discrepancias"
      sub={`${filas.length} vías · ordenadas por % sobre sus propios tránsitos · clic para ver el detalle`}
      extra={
        <div style={{ display: 'flex', gap: 6 }}>
          {['', ...ESTACIONES].map(e => <div key={e} onClick={() => setEstacion(e)} style={chip(estacion === e)}>{e || 'Todas'}</div>)}
        </div>
      }
    >
      {cargando || filas.length === 0 ? <Vacio texto={cargando ? 'Cargando…' : 'Sin discrepancias en el período'} /> : (
        <table style={{ width: '100%', borderCollapse: 'collapse' }}>
          <thead>
            <tr>{['#', 'Vía', 'Estación', 'Discrepancias', 'Tránsitos', '% error', 'Mínimo seguro'].map(h => <th key={h} style={th}>{h}</th>)}</tr>
          </thead>
          <tbody>
            {filas.map((v, i) => (
              <tr key={`${v.estacion}-${v.via}`} onClick={() => onVer({ estacion: v.estacion, via: v.via })} style={{ cursor: 'pointer' }}
                onMouseEnter={e => (e.currentTarget.style.background = 'rgb(var(--ov) / .04)')}
                onMouseLeave={e => (e.currentTarget.style.background = 'transparent')}>
                <td style={{ ...td, color: gris }}>{i + 1}</td>
                <td style={{ ...td, fontWeight: 600 }}>{v.via}</td>
                <td style={{ ...td, color: ESTACION_COLOR[v.estacion] ?? gris, fontWeight: 600 }}>{v.estacion}</td>
                <td style={td}>{v.total.toLocaleString('es-PE')}</td>
                <td style={{ ...td, color: gris }}>{v.totalTransitos.toLocaleString('es-PE')}</td>
                <td style={{ ...td, color: colorPct(v.pct), fontWeight: 700 }}>{v.pct.toFixed(1)}%</td>
                <td style={{ ...td, color: gris }} title="Límite inferior de Wilson (95 %): lo que se puede afirmar con ese volumen">{v.pctWilson.toFixed(1)}%</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </Caja>
  )
}

// ── Evolución diaria de una vía ───────────────────────────────────
function EvolucionChart({ datos }: { datos: ViaEvolucion['diaria'] }) {
  const W = 1200, H = 230, pL = 44, pR = 12, pT = 10, pB = 26
  const max = Math.max(...datos.map(d => d.pct), 5)
  const paso = (W - pL - pR) / datos.length
  const y = (v: number) => pT + (H - pT - pB) * (1 - v / max)
  const cada = Math.max(1, Math.ceil(datos.length / 15))
  return (
    <svg viewBox={`0 0 ${W} ${H}`} style={{ display: 'block', width: '100%', height: H }}>
      {[0, max / 2, max].map(v => (
        <g key={v}>
          <line x1={pL} x2={W - pR} y1={y(v)} y2={y(v)} stroke="rgb(var(--ov) / .08)" />
          <text x={pL - 6} y={y(v) + 4} textAnchor="end" fontSize="11" fill="var(--tx-dim)">{v.toFixed(1)}%</text>
        </g>
      ))}
      {datos.map((d, i) => (
        <g key={d.fecha}>
          <rect x={pL + i * paso + paso * 0.15} y={y(d.pct)} width={paso * 0.7} height={y(0) - y(d.pct)} rx="2"
            style={{ fill: d.pct >= 15 ? rojo : d.pct >= 10 ? ambar : celeste }} />
          <rect x={pL + i * paso} y={pT} width={paso} height={H - pT - pB} fill="transparent">
            <title>{`${d.fecha} · ${d.discrepancias} de ${d.total.toLocaleString('es-PE')} tránsitos · ${d.pct.toFixed(2)}%`}</title>
          </rect>
          {i % cada === 0 && <text x={pL + i * paso + paso / 2} y={H - 8} textAnchor="middle" fontSize="11" fill="var(--tx-dim)">{d.fecha.slice(5)}</text>}
        </g>
      ))}
    </svg>
  )
}

// ── Detalle de una vía específica ─────────────────────────────────
export function ViaTab({ filtro, vias, cargando, elegida, onElegir }: {
  filtro: FiltroPeriodo; vias: ViaConteo[]; cargando: boolean; elegida: ViaElegida; onElegir: (v: ViaElegida) => void
}) {
  const [catalogo, setCatalogo] = useState<TransitoViaCatalogo[]>([])
  const [dias, setDias] = useState(30)
  const [evolucion, setEvolucion] = useState<ViaEvolucion | null>(null)
  const [cargandoEvo, setCargandoEvo] = useState(false)
  const [pares, setPares] = useState<ConfusionPar[] | null>(null)
  const { estacion, via } = elegida

  useEffect(() => { api.transitosVias().then(setCatalogo).catch(() => {}) }, [])

  // Sin vía elegida: se abre la de peor tasa del período (o la primera del catálogo)
  useEffect(() => {
    if (via || cargando) return
    if (vias[0]) onElegir({ estacion: vias[0].estacion, via: vias[0].via })
    else if (catalogo[0]) onElegir({ estacion: catalogo[0].estacion, via: catalogo[0].nombre })
  }, [via, cargando, vias, catalogo, onElegir])

  useEffect(() => {
    if (!via) return
    let vigente = true
    setCargandoEvo(true)
    api.discrepanciasViaEvolucion({ estacion, via, dias })
      .then(d => { if (vigente) setEvolucion(d) })
      .catch(() => { if (vigente) setEvolucion(null) })
      .finally(() => { if (vigente) setCargandoEvo(false) })
    return () => { vigente = false }
  }, [estacion, via, dias])

  useEffect(() => {
    if (!via) return
    let vigente = true
    setPares(null)
    api.discrepanciasViaPares({ estacion, via, ...filtro, top: 8 })
      .then(d => { if (vigente) setPares(d) })
      .catch(() => { if (vigente) setPares([]) })
    return () => { vigente = false }
  }, [estacion, via, filtro])

  const viasEstacion = catalogo.filter(c => c.estacion === estacion).map(c => c.nombre)
  // `vias` solo trae las que tienen discrepancias: si no está, es 0 en el período
  const delPeriodo = vias.find(v => v.estacion === estacion && v.via === via)
  const maxPar = pares?.[0]?.total ?? 1

  const kpis = [
    { label: 'Discrepancias', val: cargando ? '···' : (delPeriodo?.total ?? 0).toLocaleString('es-PE'), color: 'var(--tx)' },
    { label: 'Tránsitos', val: cargando || !delPeriodo ? '—' : delPeriodo.totalTransitos.toLocaleString('es-PE'), color: celeste },
    { label: '% de error', val: cargando ? '···' : `${(delPeriodo?.pct ?? 0).toFixed(1)}%`, color: colorPct(delPeriodo?.pct ?? 0) },
  ]

  return (
    <>
      <Caja>
        <div style={{ display: 'flex', alignItems: 'center', gap: 12 }}>
          <select value={estacion} style={campo} onChange={e => {
            const es = e.target.value
            onElegir({ estacion: es, via: catalogo.find(c => c.estacion === es)?.nombre ?? '' })
          }}>
            {ESTACIONES.map(e => <option key={e} value={e}>{e}</option>)}
          </select>
          <select value={via} style={campo} onChange={e => onElegir({ estacion, via: e.target.value })}>
            {!viasEstacion.includes(via) && <option value={via}>{via || 'Sin vías'}</option>}
            {viasEstacion.map(v => <option key={v} value={v}>{v}</option>)}
          </select>
          <div style={{ marginLeft: 'auto', display: 'flex', gap: 34 }}>
            {kpis.map(k => (
              <div key={k.label} style={{ textAlign: 'right' }}>
                <div style={{ fontSize: 13, fontWeight: 600, letterSpacing: '0.08em', textTransform: 'uppercase', color: 'var(--tx-dim)' }}>{k.label}</div>
                <div style={{ fontSize: 30, fontWeight: 300, fontVariantNumeric: 'tabular-nums', color: k.color }}>{k.val}</div>
              </div>
            ))}
          </div>
        </div>
      </Caja>

      {via && (
        <>
          <div style={{ flex: '0 0 auto', display: 'grid', gridTemplateColumns: '2fr 1fr', gap: 14 }}>
            <Caja titulo="Evolución diaria" sub="% de discrepancia por día"
              extra={<div style={{ display: 'flex', gap: 6 }}>{[7, 30, 60, 90].map(d => <div key={d} onClick={() => setDias(d)} style={chip(dias === d)}>{d} días</div>)}</div>}>
              {cargandoEvo ? <Vacio texto="Cargando…" />
                : !evolucion || evolucion.diaria.length === 0 ? <Vacio texto="Sin tránsitos en la ventana elegida" />
                : <EvolucionChart datos={evolucion.diaria} />}
            </Caja>
            <Caja titulo="En qué se equivoca" sub="tabulada → detectada · período">
              {!pares ? <Vacio texto="Cargando…" /> : pares.length === 0 ? <Vacio texto="Sin discrepancias en el período" /> : (
                <div style={{ display: 'flex', flexDirection: 'column', gap: 9 }}>
                  {pares.map(p => (
                    <div key={`${p.desde}-${p.hasta}`} style={{ display: 'flex', alignItems: 'center', gap: 10, fontSize: 14, fontVariantNumeric: 'tabular-nums' }}>
                      <div style={{ width: 270, flex: '0 0 auto', textAlign: 'right', color: gris, whiteSpace: 'nowrap', overflow: 'hidden', textOverflow: 'ellipsis' }} title={`${p.desde} → ${p.hasta}`}>{p.desde} → {p.hasta}</div>
                      <div style={{ flex: '1 1 auto', height: 13, borderRadius: 5, background: 'rgb(var(--ov) / 0.05)' }}>
                        <div style={{ width: `${Math.round(p.total / maxPar * 100)}%`, height: '100%', borderRadius: 5, background: ambar }} />
                      </div>
                      <div style={{ width: 38, flex: '0 0 auto', fontWeight: 600 }}>{p.total}</div>
                    </div>
                  ))}
                </div>
              )}
            </Caja>
          </div>
          <TablaRegistros filtro={filtro} estacion={estacion} via={via} />
        </>
      )}
    </>
  )
}

// ── Listado general de registros con filtros ──────────────────────
export function RegistrosTab({ filtro }: { filtro: FiltroPeriodo }) {
  const [catalogo, setCatalogo] = useState<TransitoViaCatalogo[]>([])
  const [estacion, setEstacion] = useState('')
  const [via, setVia] = useState('')
  const [texto, setTexto] = useState('')
  const [placa, setPlaca] = useState('')

  useEffect(() => { api.transitosVias().then(setCatalogo).catch(() => {}) }, [])
  // Espera a que se termine de escribir antes de consultar
  useEffect(() => {
    const t = setTimeout(() => setPlaca(texto.trim()), 400)
    return () => clearTimeout(t)
  }, [texto])

  return (
    <>
      <Caja>
        <div style={{ display: 'flex', alignItems: 'center', gap: 12 }}>
          <select value={estacion} style={campo} onChange={e => { setEstacion(e.target.value); setVia('') }}>
            <option value="">Todas las estaciones</option>
            {ESTACIONES.map(e => <option key={e} value={e}>{e}</option>)}
          </select>
          <select value={via} style={{ ...campo, opacity: estacion ? 1 : 0.5 }} disabled={!estacion} onChange={e => setVia(e.target.value)}>
            <option value="">{estacion ? 'Todas las vías' : 'Elige una estación'}</option>
            {catalogo.filter(c => c.estacion === estacion).map(c => <option key={c.numero} value={c.nombre}>{c.nombre}</option>)}
          </select>
          <input placeholder="Buscar placa…" value={texto} onChange={e => setTexto(e.target.value.toUpperCase())} style={{ ...campo, width: 220, cursor: 'text' }} />
        </div>
      </Caja>
      <TablaRegistros filtro={filtro} estacion={estacion || undefined} via={via || undefined} placa={placa || undefined} />
    </>
  )
}
