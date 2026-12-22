import { useCallback, useEffect, useMemo, useState, type CSSProperties } from 'react'
import {
  analisisCaidasApi, type AnalisisCaidas as Datos, type CaidaDetalle, type DiaCaidas, type FiltroCaidas,
} from '../api/analisisCaidas'
import { ScaledStage } from '../components/ScaledStage'
import { WallTopbar } from '../components/WallTopbar'
import { Panel } from '../components/Panel'
import { useAuth } from '../hooks/useAuth'

// Análisis de caídas de los equipos ITS: postes SOS, cámaras por correo y equipos de peaje en un solo lugar, para ver
// patrones (a qué hora caen, quién reincide, qué cae a la vez). Datos: /api/analisis-caidas.

// Color por sistema: primeros 4 espacios de la paleta categórica, validada en claro (#e5f6f5) y oscuro (#1b1f29).
// Sigue al sistema, nunca al orden: filtrar no repinta.
const SISTEMA_COLOR: Record<string, string> = {
  'Postes SOS':        'light-dark(#257de0, #338ced)',
  'Cámaras monitoreo': 'light-dark(#f47230, #e76624)',
  'Cámaras puentes':   'light-dark(#00b894, #00a888)',
  'Equipos de peaje':  'light-dark(#f2a600, #d28e05)',
}
const colorDe = (s: string) => SISTEMA_COLOR[s] ?? 'var(--tx-dim)'

// Rampa secuencial de un solo tono (azul): en oscuro va al revés para que "poco" se pierda contra el fondo
const RAMPA = [
  'light-dark(#cce3fd, #0e3d7e)', 'light-dark(#9dc8f7, #1757ac)', 'light-dark(#6aabf1, #2370cd)',
  'light-dark(#338ced, #338ced)', 'light-dark(#1b64be, #6aabf1)', 'light-dark(#0e3d7e, #b6d5f8)',
]
const VACIO = 'rgb(var(--ov) / 0.05)'

const TIPOS_BASE = ['Real', 'SoloSms', 'FallaLectura', 'Mantenimiento']
const TIPO_NOMBRE: Record<string, string> = {
  Real: 'Real', SoloSms: 'Solo SMS', FallaLectura: 'Falla de lectura', Mantenimiento: 'Mantenimiento',
  ReinicioForzado: 'Reinicio forzado', Otro: 'Otro',
}
const TIPO_AYUDA: Record<string, string> = {
  Real: 'El equipo dejó de reportar mientras los demás de su grupo sí reportaban',
  SoloSms: 'Poste SOS que contestó la llamada: estaba disponible, solo falló el SMS',
  FallaLectura: 'Todo el grupo calló a la vez: falló la recepción (Gmail, celular de SMS, Sigma), no el equipo',
  Mantenimiento: 'Marcada a mano como mantenimiento',
}
const DIAS = ['Lunes', 'Martes', 'Miércoles', 'Jueves', 'Viernes', 'Sábado', 'Domingo']

const isoDia = (d: Date) => d.toLocaleDateString('en-CA')
const hoyMenos = (dias: number) => { const d = new Date(); d.setDate(d.getDate() - dias); return isoDia(d) }
const fechaCorta = (s: string) => new Date(s).toLocaleString('es-PE', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' })
const diaCorto = (s: string) => new Date(s).toLocaleDateString('es-PE', { weekday: 'short', day: '2-digit', month: '2-digit' })
const pct = (p: number | null) => p == null ? '—' : `${p.toFixed(2)}%`
function dur(min: number | null) {
  if (min == null) return '—'
  if (min >= 1440) return `${(min / 1440).toFixed(1)} d`
  const h = Math.floor(min / 60), m = Math.round(min % 60)
  return h > 0 ? `${h} h ${String(m).padStart(2, '0')} m` : `${m} m`
}
const horas = (h: number) => h >= 100 ? `${Math.round(h)} h` : `${h.toFixed(1)} h`

// Estilos repetidos de la barra de filtros
const control: CSSProperties = {
  display: 'flex', alignItems: 'center', gap: 9, padding: '7px 14px', borderRadius: 11, fontSize: 15, fontWeight: 500,
  color: 'var(--tx-2)', background: 'rgb(var(--s2) / 0.80)', boxShadow: 'inset 0 0 0 1px rgb(var(--ov) / 0.07)', border: 'none',
}
const etiqueta: CSSProperties = { fontSize: 13, fontWeight: 600, letterSpacing: '0.06em', textTransform: 'uppercase', color: 'var(--tx-dim)' }
const titulo: CSSProperties = { fontSize: 19, fontWeight: 600 }
const nota: CSSProperties = { fontSize: 14, fontWeight: 500, color: 'var(--tx-dim)' }
const cabecera: CSSProperties = { ...etiqueta, padding: '8px 0 7px', borderBottom: '1px solid rgb(var(--ov) / 0.07)' }

function Punto({ sistema }: { sistema: string }) {
  return <span style={{ width: 10, height: 10, borderRadius: 3, flex: '0 0 auto', background: colorDe(sistema) }} />
}

// Globo de ayuda al pasar el mouse: se posiciona con offsetLeft/Top (coordenadas antes del escalado del lienzo)
interface Globo { x: number; y: number; lineas: string[] }
function GloboAyuda({ g }: { g: Globo | null }) {
  if (!g) return null
  return (
    <div style={{
      position: 'absolute', left: g.x, top: g.y, transform: 'translate(-50%, calc(-100% - 8px))', pointerEvents: 'none', zIndex: 5,
      padding: '8px 12px', borderRadius: 10, fontSize: 14, lineHeight: 1.45, whiteSpace: 'nowrap', fontVariantNumeric: 'tabular-nums',
      color: 'var(--tx)', background: 'rgb(var(--s2) / 0.97)', boxShadow: '0 8px 24px rgb(var(--shadow) / 0.35), inset 0 0 0 1px rgb(var(--ov) / 0.09)',
    }}>
      {g.lineas.map((l, i) => <div key={i} style={i === 0 ? { fontWeight: 600 } : { color: 'var(--tx-2)' }}>{l}</div>)}
    </div>
  )
}

function techo(v: number) {
  if (v <= 0) return 1
  const p = Math.pow(10, Math.floor(Math.log10(v)))
  return [1, 2, 5, 10].map(m => m * p).find(x => x >= v)!
}

// ── Horas caídas por día, apiladas por sistema ──
function BarrasPorDia({ dias, sistemas, alto }: { dias: DiaCaidas[]; sistemas: string[]; alto: number }) {
  const [globo, setGlobo] = useState<Globo | null>(null)
  const max = techo(Math.max(0, ...dias.map(d => Object.values(d.horas).reduce((s, h) => s + h, 0))))
  const cadaN = Math.max(1, Math.ceil(dias.length / 15))
  return (
    <div style={{ position: 'relative', flex: '1 1 auto', minHeight: 0, display: 'flex', gap: 10 }}>
      <div style={{ width: 44, height: alto, display: 'flex', flexDirection: 'column', justifyContent: 'space-between', alignItems: 'flex-end', fontSize: 13, color: 'var(--tx-dim)', fontVariantNumeric: 'tabular-nums' }}>
        <span>{max} h</span><span>{max / 2} h</span><span>0</span>
      </div>
      <div style={{ flex: '1 1 auto', minWidth: 0, position: 'relative' }}>
        {[0, 0.5, 1].map(f => (
          <div key={f} style={{ position: 'absolute', left: 0, right: 0, top: alto * (1 - f), borderTop: `1px ${f === 0 ? 'solid' : 'dashed'} rgb(var(--ov) / ${f === 0 ? 0.16 : 0.07})` }} />
        ))}
        <div style={{ height: alto, display: 'flex', alignItems: 'flex-end', gap: dias.length > 45 ? 1 : 3, position: 'relative' }}>
          {dias.map(d => {
            const presentes = sistemas.filter(s => d.horas[s] != null)
            const conValor = presentes.filter(s => d.horas[s] > 0)
            const tope = conValor[conValor.length - 1]
            return (
              <div key={d.fecha}
                onMouseEnter={e => {
                  const el = e.currentTarget
                  setGlobo({
                    x: el.offsetLeft + el.offsetWidth / 2, y: alto * 0.15,
                    lineas: [diaCorto(d.fecha), ...(presentes.length === 0 ? ['Sin datos'] :
                      sistemas.map(s => `${s}: ${d.horas[s] == null ? 'sin datos' : horas(d.horas[s])}`))],
                  })
                }}
                onMouseLeave={() => setGlobo(null)}
                style={{ flex: '1 1 0', minWidth: 0, height: '100%', display: 'flex', flexDirection: 'column-reverse', cursor: 'default' }}>
                {presentes.length === 0
                  ? <div style={{ height: 2, background: 'repeating-linear-gradient(90deg, rgb(var(--ov) / 0.25) 0 3px, transparent 3px 6px)' }} />
                  : conValor.map(s => (
                    <div key={s} style={{
                      // borde transparente de 2 px: separa los segmentos con el fondo del panel
                      height: Math.max(4, alto * d.horas[s] / max), background: colorDe(s), flex: '0 0 auto', boxSizing: 'border-box',
                      borderTop: '2px solid transparent', backgroundClip: 'padding-box',
                      borderRadius: s === tope ? '4px 4px 0 0' : 0,
                    }} />
                  ))}
              </div>
            )
          })}
        </div>
        <div style={{ display: 'flex', gap: dias.length > 45 ? 1 : 3, marginTop: 6 }}>
          {dias.map((d, i) => (
            <div key={d.fecha} style={{ flex: '1 1 0', minWidth: 0, fontSize: 12, color: 'var(--tx-dim)', textAlign: 'center', whiteSpace: 'nowrap', overflow: 'visible' }}>
              {i % cadaN === 0 ? new Date(d.fecha).getDate() : ''}
            </div>
          ))}
        </div>
        <GloboAyuda g={globo} />
      </div>
    </div>
  )
}

// ── Mapa de calor: día de la semana × hora en que empiezan las caídas ──
function MapaCalor({ matriz }: { matriz: number[][] }) {
  const [globo, setGlobo] = useState<Globo | null>(null)
  const max = Math.max(0, ...matriz.flat())
  const nivel = (n: number) => n === 0 || max === 0 ? VACIO : RAMPA[Math.min(RAMPA.length - 1, Math.ceil(n / max * RAMPA.length) - 1)]
  return (
    <div style={{ position: 'relative', flex: '1 1 auto', minHeight: 0, display: 'flex', flexDirection: 'column', gap: 6 }}>
      <div style={{ display: 'grid', gridTemplateColumns: '44px repeat(24, 1fr)', gap: 2, flex: '1 1 auto', gridAutoRows: '1fr' }}>
        {matriz.map((fila, d) => [
          <div key={`e${d}`} style={{ fontSize: 13, fontWeight: 500, color: 'var(--tx-muted)', display: 'flex', alignItems: 'center' }}>{DIAS[d].slice(0, 3)}</div>,
          ...fila.map((n, h) => (
            <div key={`${d}-${h}`}
              onMouseEnter={e => {
                const el = e.currentTarget
                setGlobo({ x: el.offsetLeft + el.offsetWidth / 2, y: el.offsetTop, lineas: [`${DIAS[d]} ${String(h).padStart(2, '0')}:00–${String(h).padStart(2, '0')}:59`, `${n} caída${n === 1 ? '' : 's'} empezaron`] })
              }}
              onMouseLeave={() => setGlobo(null)}
              style={{ borderRadius: 4, background: nivel(n) }} />
          )),
        ])}
      </div>
      <div style={{ display: 'grid', gridTemplateColumns: '44px repeat(24, 1fr)', gap: 2, fontSize: 12, color: 'var(--tx-dim)', fontVariantNumeric: 'tabular-nums' }}>
        <div />
        {Array.from({ length: 24 }, (_, h) => <div key={h} style={{ textAlign: 'center' }}>{h % 3 === 0 ? `${h}h` : ''}</div>)}
      </div>
      <div style={{ display: 'flex', alignItems: 'center', gap: 6, fontSize: 13, color: 'var(--tx-dim)' }}>
        <span>menos</span>
        {RAMPA.map(c => <span key={c} style={{ width: 18, height: 10, borderRadius: 3, background: c }} />)}
        <span>más (máx. {max} en una hora)</span>
      </div>
      <GloboAyuda g={globo} />
    </div>
  )
}

export function AnalisisCaidas() {
  const { user } = useAuth()
  const puedeEditar = user?.rol === 'admin' || user?.rol === 'ti'
  const [filtro, setFiltro] = useState<FiltroCaidas>(() => ({ desde: hoyMenos(29), hasta: hoyMenos(0), sistemas: [], tipos: ['Real'] }))
  const [datos, setDatos] = useState<Datos | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [verTabla, setVerTabla] = useState(false)

  const cargar = useCallback(() => {
    setError(null)
    analisisCaidasApi.obtener(filtro).then(setDatos).catch(e => setError(String(e.message ?? e)))
  }, [filtro])
  useEffect(cargar, [cargar])

  const sistemas = datos?.sistemas ?? Object.keys(SISTEMA_COLOR)
  const visibles = filtro.sistemas.length ? sistemas.filter(s => filtro.sistemas.includes(s)) : sistemas
  const tipos = useMemo(() => [...new Set([...TIPOS_BASE, ...Object.keys(datos?.tipos ?? {})])], [datos])
  const alternarTipo = (t: string) => setFiltro(f => {
    const nuevos = f.tipos.includes(t) ? f.tipos.filter(x => x !== t) : [...f.tipos, t]
    return { ...f, tipos: nuevos.length ? nuevos : f.tipos }
  })

  // Hora y día con más inicios de caída, para el titular del mapa de calor
  const pico = useMemo(() => {
    let mejor = { d: 0, h: 0, n: 0 }
    datos?.porHoraDia.forEach((fila, d) => fila.forEach((n, h) => { if (n > mejor.n) mejor = { d, h, n } }))
    return mejor.n > 0 ? `más inicios: ${DIAS[mejor.d].toLowerCase()} ${mejor.h}:00 (${mejor.n})` : 'sin caídas en el periodo'
  }, [datos])

  const marcar = async (c: CaidaDetalle, tipo: string) => {
    const motivo = window.prompt(`Causa o nota para ${c.equipo} (${fechaCorta(c.inicio)}). Opcional:`, c.motivo ?? '')
    if (motivo === null) return
    try { await analisisCaidasApi.marcar(c, tipo, motivo || null); cargar() }
    catch (e) { window.alert(`No se pudo guardar: ${e instanceof Error ? e.message : e}`) }
  }

  const resumen = datos?.resumen ?? []
  const altoBarras = 196

  return (
    <ScaledStage>
      <WallTopbar activo="Análisis de caídas" />

      {/* ── Título y filtros ── */}
      <div style={{ height: 40, flex: '0 0 auto', display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 16 }}>
        <div style={{ display: 'flex', alignItems: 'baseline', gap: 14, minWidth: 0 }}>
          <div style={{ fontSize: 26, fontWeight: 600, letterSpacing: '-0.015em', whiteSpace: 'nowrap' }}>Análisis de caídas</div>
          <div style={{ fontSize: 15, fontWeight: 500, color: 'var(--tx-dim)', whiteSpace: 'nowrap' }}>postes SOS · cámaras · equipos de peaje</div>
        </div>
        <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
          {tipos.map(t => {
            const on = filtro.tipos.includes(t)
            return (
              <button key={t} type="button" title={TIPO_AYUDA[t]} aria-pressed={on} onClick={() => alternarTipo(t)} style={{
                ...control, cursor: 'pointer', fontWeight: on ? 600 : 500, color: on ? 'var(--tx)' : 'var(--tx-muted)',
                background: on ? 'light-dark(oklch(0.923 0.028 210 / 0.7), oklch(0.32 0.04 210 / 0.70))' : 'transparent',
                boxShadow: on ? 'inset 0 0 0 1px light-dark(oklch(0.565 0.099 200 / 0.32), oklch(0.70 0.09 200 / 0.32))' : 'inset 0 0 0 1px rgb(var(--ov) / 0.07)',
              }}>
                {TIPO_NOMBRE[t] ?? t}
                <span style={{ fontSize: 13, color: 'var(--tx-dim)', fontVariantNumeric: 'tabular-nums' }}>{datos?.tipos[t] ?? 0}</span>
              </button>
            )
          })}
          <select value={filtro.sistemas[0] ?? ''} onChange={e => setFiltro(f => ({ ...f, sistemas: e.target.value ? [e.target.value] : [] }))} style={{ ...control, cursor: 'pointer', padding: '9px 14px' }}>
            <option value="">Todos los sistemas</option>
            {sistemas.map(s => <option key={s} value={s}>{s}</option>)}
          </select>
          <label style={control}>
            <span style={etiqueta}>Desde</span>
            <input type="date" value={filtro.desde} max={filtro.hasta} onChange={e => e.target.value && setFiltro(f => ({ ...f, desde: e.target.value }))} style={{ background: 'transparent', border: 'none', color: 'inherit', fontFamily: 'inherit', fontSize: 15 }} />
          </label>
          <label style={control}>
            <span style={etiqueta}>Hasta</span>
            <input type="date" value={filtro.hasta} min={filtro.desde} onChange={e => e.target.value && setFiltro(f => ({ ...f, hasta: e.target.value }))} style={{ background: 'transparent', border: 'none', color: 'inherit', fontFamily: 'inherit', fontSize: 15 }} />
          </label>
          <a href={analisisCaidasApi.csvUrl(filtro)} style={{ ...control, fontWeight: 600, textDecoration: 'none', color: 'light-dark(oklch(0.455 0.110 160), oklch(0.90 0.10 160))', background: 'light-dark(oklch(0.901 0.056 165 / 0.4), oklch(0.38 0.08 165 / 0.40))' }}>Descargar CSV</a>
        </div>
      </div>

      {error && <div role="alert" style={{ flex: '0 0 auto', padding: '10px 16px', borderRadius: 11, color: 'light-dark(oklch(0.488 0.154 22), oklch(0.84 0.14 22))', background: 'light-dark(oklch(0.93 0.04 22 / 0.5), oklch(0.32 0.06 22 / 0.5))' }}>No se pudo cargar el análisis: {error}</div>}

      {/* ── Una tarjeta por sistema ── */}
      <div style={{ height: 116, flex: '0 0 auto', display: 'grid', gridTemplateColumns: `repeat(${Math.max(1, resumen.length)}, 1fr)`, gap: 13 }}>
        {resumen.map(r => (
          <div key={r.sistema} style={{ boxSizing: 'border-box', borderRadius: 20, padding: '13px 20px', display: 'flex', flexDirection: 'column', justifyContent: 'space-between', background: 'linear-gradient(180deg, rgb(var(--s1) / 0.92) 0%, rgb(var(--s0) / 0.92) 100%)', boxShadow: 'inset 0 1px 0 rgb(var(--ov) / 0.07), 0 12px 34px rgb(var(--shadow) / 0.30)' }}>
            <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 10 }}>
              <div style={{ display: 'flex', alignItems: 'center', gap: 9, fontSize: 16, fontWeight: 600 }}><Punto sistema={r.sistema} />{r.sistema}</div>
              <div style={{ fontSize: 13, fontWeight: 500, color: 'var(--tx-dim)' }} title="Antes de esta fecha no hay registro de este sistema">{r.equipos} equipos · datos desde {new Date(r.desde).toLocaleDateString('es-PE', { day: '2-digit', month: '2-digit' })}</div>
            </div>
            <div style={{ display: 'flex', alignItems: 'baseline', gap: 12 }}>
              <div style={{ fontSize: 34, fontWeight: 300, letterSpacing: '-0.03em', lineHeight: 1, fontVariantNumeric: 'tabular-nums' }}>{pct(r.disponibilidadPct)}</div>
              <div style={{ fontSize: 14, color: 'var(--tx-muted)' }}>disponibilidad</div>
            </div>
            <div style={{ fontSize: 14, fontWeight: 500, color: 'var(--tx-muted)', fontVariantNumeric: 'tabular-nums' }}>
              {r.caidas} caídas · {horas(r.horasCaidas)} caído · recupera en {dur(r.mttrMin)}{r.enCurso > 0 ? ` · ${r.enCurso} en curso` : ''}
            </div>
          </div>
        ))}
      </div>

      {/* ── Por día y por hora ── */}
      <div style={{ height: 318, flex: '0 0 auto', display: 'grid', gridTemplateColumns: '1.3fr 1fr', gap: 13 }}>
        <Panel style={{ padding: '15px 22px', gap: 10 }}>
          <div style={{ flex: '0 0 auto', display: 'flex', alignItems: 'center', justifyContent: 'space-between' }}>
            <div style={{ display: 'flex', alignItems: 'baseline', gap: 12 }}>
              <div style={titulo}>Horas caídas por día</div>
              <div style={nota}>suma de equipos</div>
            </div>
            <div style={{ display: 'flex', alignItems: 'center', gap: 16 }}>
              {visibles.map(s => <span key={s} style={{ display: 'flex', alignItems: 'center', gap: 7, fontSize: 14, color: 'var(--tx-2)' }}><Punto sistema={s} />{s}</span>)}
              <button type="button" onClick={() => setVerTabla(v => !v)} style={{ ...control, padding: '5px 12px', fontSize: 14, cursor: 'pointer' }}>{verTabla ? 'Ver gráfico' : 'Ver tabla'}</button>
            </div>
          </div>
          {!datos ? null : verTabla ? (
            <div style={{ flex: '1 1 auto', minHeight: 0, overflowY: 'auto', fontSize: 14, fontVariantNumeric: 'tabular-nums' }}>
              <div style={{ display: 'grid', gridTemplateColumns: `1.2fr repeat(${visibles.length}, 1fr)`, gap: 10, ...cabecera, position: 'sticky', top: 0, background: 'rgb(var(--s1))' }}>
                <div>Día</div>{visibles.map(s => <div key={s} style={{ textAlign: 'right' }}>{s}</div>)}
              </div>
              {datos.porDia.map(d => (
                <div key={d.fecha} style={{ display: 'grid', gridTemplateColumns: `1.2fr repeat(${visibles.length}, 1fr)`, gap: 10, padding: '4px 0', borderBottom: '1px solid rgb(var(--ov) / 0.04)' }}>
                  <div style={{ color: 'var(--tx-muted)' }}>{diaCorto(d.fecha)}</div>
                  {visibles.map(s => <div key={s} style={{ textAlign: 'right' }}>{d.horas[s] == null ? '—' : horas(d.horas[s])}</div>)}
                </div>
              ))}
            </div>
          ) : <BarrasPorDia dias={datos.porDia} sistemas={visibles} alto={altoBarras} />}
        </Panel>

        <Panel style={{ padding: '15px 22px', gap: 10 }}>
          <div style={{ flex: '0 0 auto', display: 'flex', alignItems: 'baseline', justifyContent: 'space-between' }}>
            <div style={titulo}>¿Cuándo empiezan las caídas?</div>
            <div style={nota}>{pico}</div>
          </div>
          {datos && <MapaCalor matriz={datos.porHoraDia} />}
        </Panel>
      </div>

      {/* ── Reincidentes, simultáneas y detalle ── */}
      <div style={{ flex: '1 1 auto', minHeight: 0, display: 'grid', gridTemplateColumns: '1.25fr 0.85fr 1.3fr', gap: 13 }}>
        <Panel style={{ padding: '15px 22px', minHeight: 0 }}>
          <div style={{ flex: '0 0 auto', display: 'flex', alignItems: 'baseline', justifyContent: 'space-between' }}>
            <div style={titulo}>Equipos que más caen</div>
            <div style={nota}>top 20</div>
          </div>
          <div style={{ display: 'grid', gridTemplateColumns: '1.6fr 62px 72px 86px 84px', gap: 10, ...cabecera }}>
            <div>Equipo</div><div style={{ textAlign: 'right' }}>Caídas</div><div style={{ textAlign: 'right' }}>Caído</div><div style={{ textAlign: 'right' }}>Disp.</div><div style={{ textAlign: 'right' }}>Recupera</div>
          </div>
          <div style={{ flex: '1 1 auto', minHeight: 0, overflowY: 'auto' }}>
            {datos?.reincidentes.length === 0 && <div style={{ ...nota, padding: 16, textAlign: 'center' }}>Sin caídas en el periodo</div>}
            {datos?.reincidentes.map(r => (
              <div key={r.sistema + r.equipo} style={{ display: 'grid', gridTemplateColumns: '1.6fr 62px 72px 86px 84px', gap: 10, alignItems: 'center', padding: '6px 0', fontSize: 15, fontVariantNumeric: 'tabular-nums', borderBottom: '1px solid rgb(var(--ov) / 0.04)' }}>
                <div style={{ display: 'flex', alignItems: 'center', gap: 8, minWidth: 0 }} title={`${r.sistema}${r.ubicacion ? ` · ${r.ubicacion}` : ''} · última: ${fechaCorta(r.ultima)}`}>
                  <Punto sistema={r.sistema} />
                  <span style={{ fontWeight: 600, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{r.equipo}</span>
                  {r.enCurso && <span style={{ fontSize: 12, fontWeight: 600, padding: '1px 7px', borderRadius: 999, color: 'light-dark(oklch(0.488 0.154 22), oklch(0.84 0.14 22))', background: 'light-dark(oklch(0.93 0.04 22 / 0.6), oklch(0.32 0.06 22 / 0.6))' }}>caído</span>}
                </div>
                <div style={{ textAlign: 'right', fontWeight: 600 }}>{r.caidas}</div>
                <div style={{ textAlign: 'right', color: 'var(--tx-muted)' }}>{horas(r.horasCaidas)}</div>
                <div style={{ textAlign: 'right' }}>{pct(r.disponibilidadPct)}</div>
                <div style={{ textAlign: 'right', color: 'var(--tx-muted)' }}>{dur(r.mttrMin)}</div>
              </div>
            ))}
          </div>
        </Panel>

        <Panel style={{ padding: '15px 22px', minHeight: 0 }}>
          <div style={{ flex: '0 0 auto', display: 'flex', alignItems: 'baseline', justifyContent: 'space-between' }}>
            <div style={titulo}>Caídas a la vez</div>
            <div style={nota} title="3 o más equipos que caen dentro de 10 minutos: suele ser una causa común (energía, enlace)">3+ equipos en 10 min</div>
          </div>
          <div style={{ flex: '1 1 auto', minHeight: 0, overflowY: 'auto', display: 'flex', flexDirection: 'column', gap: 8, paddingTop: 8 }}>
            {datos?.simultaneas.length === 0 && <div style={{ ...nota, padding: 16, textAlign: 'center' }}>Ninguna en el periodo</div>}
            {datos?.simultaneas.map(s => (
              <div key={s.inicio} style={{ padding: '9px 13px', borderRadius: 12, background: 'rgb(var(--ov) / 0.04)', boxShadow: 'inset 0 0 0 1px rgb(var(--ov) / 0.05)' }}>
                <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 8 }}>
                  <span style={{ fontSize: 15, fontWeight: 600, fontVariantNumeric: 'tabular-nums' }}>{fechaCorta(s.inicio)}</span>
                  <span style={{ display: 'flex', alignItems: 'center', gap: 6, fontSize: 14, color: 'var(--tx-muted)' }}>
                    {s.sistemas.map(x => <span key={x} title={x}><Punto sistema={x} /></span>)}{s.equipos} equipos
                  </span>
                </div>
                <div style={{ fontSize: 13, color: 'var(--tx-dim)', marginTop: 3, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }} title={s.nombres.join(', ')}>
                  {s.nombres.join(', ')}{s.equipos > s.nombres.length ? '…' : ''}
                </div>
              </div>
            ))}
          </div>
        </Panel>

        <Panel style={{ padding: '15px 22px', minHeight: 0 }}>
          <div style={{ flex: '0 0 auto', display: 'flex', alignItems: 'baseline', justifyContent: 'space-between' }}>
            <div style={titulo}>Detalle</div>
            <div style={nota}>{datos ? `${datos.detalle.length} caídas${datos.detalle.length >= 1000 ? ' (las 1000 más recientes)' : ''}` : ''}</div>
          </div>
          <div style={{ display: 'grid', gridTemplateColumns: '108px 1.3fr 78px 1fr', gap: 10, ...cabecera }}>
            <div>Inicio</div><div>Equipo</div><div style={{ textAlign: 'right' }}>Duró</div><div>Tipo</div>
          </div>
          <div style={{ flex: '1 1 auto', minHeight: 0, overflowY: 'auto' }}>
            {datos?.detalle.map(c => {
              const editable = puedeEditar && c.fuente !== 'incidente'
              const opciones = c.fuente === 'sos' ? ['Real', 'SoloSms', 'FallaLectura', 'Mantenimiento'] : ['Real', 'FallaLectura', 'Mantenimiento']
              return (
                <div key={c.fuente + c.id} style={{ display: 'grid', gridTemplateColumns: '108px 1.3fr 78px 1fr', gap: 10, alignItems: 'center', padding: '5px 0', fontSize: 14, fontVariantNumeric: 'tabular-nums', borderBottom: '1px solid rgb(var(--ov) / 0.04)' }}>
                  <div style={{ color: 'var(--tx-muted)' }}>{fechaCorta(c.inicio)}</div>
                  <div style={{ display: 'flex', alignItems: 'center', gap: 8, minWidth: 0 }} title={[c.sistema, c.ubicacion, c.motivo].filter(Boolean).join(' · ')}>
                    <Punto sistema={c.sistema} />
                    <span style={{ fontWeight: 600, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{c.equipo}</span>
                  </div>
                  <div style={{ textAlign: 'right', color: c.fin ? 'var(--tx-2)' : 'light-dark(oklch(0.488 0.154 22), oklch(0.84 0.14 22))', fontWeight: c.fin ? 400 : 600 }}>{c.fin ? dur(c.duracionMin) : 'en curso'}</div>
                  {editable
                    ? <select value={c.tipo} onChange={e => marcar(c, e.target.value)} title={c.motivo ?? TIPO_AYUDA[c.tipo]} style={{ ...control, padding: '3px 8px', fontSize: 14, cursor: 'pointer' }}>
                        {opciones.map(o => <option key={o} value={o}>{TIPO_NOMBRE[o]}</option>)}
                      </select>
                    : <div style={{ color: 'var(--tx-muted)' }} title={c.motivo ?? TIPO_AYUDA[c.tipo]}>{TIPO_NOMBRE[c.tipo] ?? c.tipo}</div>}
                </div>
              )
            })}
          </div>
        </Panel>
      </div>
    </ScaledStage>
  )
}
