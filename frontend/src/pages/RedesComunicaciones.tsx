import { ArrowDownIcon, ArrowUpIcon } from '@heroicons/react/24/outline'
import { createContext, useContext, useEffect, useMemo, useRef, useState, type CSSProperties, type ReactNode } from 'react'
import { useNavigate } from 'react-router-dom'
import { api, type EquipoLive, type IncidenteItem, type IncidenteResumen, type ServicioCheckLive, type ServicioLive, type SlaEstacion } from '../api/client'
import { comunicacionesCampo, type ComunicacionesCampo as CampoDatos, type EstadoSos, type InventarioPunto } from '../api/campo'
import { EquipoModal } from '../components/EquipoModal'
import { MatrizEquipos } from '../components/MatrizEquipos'
import { ESTILO, type EstadoCuadro } from '../components/PanelCampo'
import { SigmaTopologia } from '../components/SigmaTopologia'
import { WallTopbar } from '../components/WallTopbar'
import { useAlertSound } from '../hooks/useAlertSound'
import { useLiveDashboard } from '../hooks/useLiveDashboard'
import { SEMAFORO, TEXTO, PANEL, estacionColor } from '../lib/theme'

// Redes y comunicaciones: mismo tablero que el Panel de control (mismas piezas: KpiCard, Card, CardHeader, topologia,
// franja de alertas) con la distribucion del mockup del muro: KPIs de red y campo; conectividad de nodos, estaciones y
// postes SOS en campo (con camaras SOS, postes de monitoreo y puentes en cuadritos chicos de vias); equipos en campo
// (MatrizEquipos) y alertas activas. Las piezas comunes se copiaron de Dashboard.tsx para no tocar el Panel de control.

const LILA = 'light-dark(oklch(0.576 0.132 305), oklch(0.68 0.12 305))'

// Paleta mutable: el estilo HUD (Admin → Configuración) la pasa a un solo tono
// verde azulado de SIGMA; el rojo de falla se mantiene para que lo crítico destaque.
// Naranja/rojo del Panel SIGMA v2 en lugar de los del semáforo compartido (que no se toca)
const BASE_SEM = { ...SEMAFORO, warn: PANEL.naranja, critico: PANEL.rojo, lila: LILA }
const SEM: Record<string, string> = { ...BASE_SEM }
const EST_HUD = 'light-dark(oklch(0.510 0.110 190), oklch(0.80 0.10 190))'
let hudActivo = false
function aplicarPaleta(hud: boolean) {
  hudActivo = hud
  Object.assign(SEM, hud
    ? { ok: 'light-dark(oklch(0.499 0.121 190), oklch(0.82 0.11 190))', warn: PANEL.naranja, critico: PANEL.rojo, info: 'light-dark(oklch(0.543 0.110 195), oklch(0.74 0.10 195))', lila: 'light-dark(oklch(0.587 0.099 195), oklch(0.66 0.09 195))' }
    : { ...BASE_SEM })
}
const estColor = (nombre: string) => hudActivo ? EST_HUD : estacionColor(nombre)
const HudCtx = createContext(false)
const ORDEN_ESTACIONES = ['Fortaleza', 'Huarmey', 'KM 402', 'Santa', 'Viru']

// La severidad de las vías (lib/dac.ts) usa el límite inferior del intervalo de Wilson,
// igual que Muro NOC y la alerta horaria por correo — una vía con pocos tránsitos no alarma.

function fmtDur(min: number): string {
  if (min < 60) return `${Math.round(min)}m`
  const h = Math.floor(min / 60), m = Math.round(min % 60)
  return m > 0 ? `${h}h ${m}m` : `${h}h`
}

// ── Escala el lienzo fijo de 1920×1080 al ancho real de la ventana — mismo
// mecanismo que Muro NOC (NocMuro.tsx): llena la pantalla de borde a borde en
// modo kiosco/pantalla completa (16:9) en vez de dejar franjas vacías. ──
function useEscalaTablero(boardW: number) {
  const [escala, setEscala] = useState(() => window.innerWidth / boardW)
  useEffect(() => {
    const calcular = () => setEscala(window.innerWidth / boardW)
    calcular()
    window.addEventListener('resize', calcular)
    return () => window.removeEventListener('resize', calcular)
  }, [boardW])
  return escala
}

// ── Destello del "flash" al llegar un dato nuevo (Interacciones A del handoff):
// aplica el glow y lo quita 160ms después, para que la transición de 1.1s lo
// desvanezca — así se re-dispara en cada actualización, no solo la primera vez.
function useFlash(value: number | string | null | undefined): boolean {
  const prevRef = useRef(value)
  const [flash, setFlash] = useState(false)
  useEffect(() => {
    if (value == null) return
    if (prevRef.current !== value && prevRef.current !== undefined) {
      setFlash(true)
      const t = setTimeout(() => setFlash(false), 160)
      prevRef.current = value
      return () => clearTimeout(t)
    }
    prevRef.current = value
  }, [value])
  return flash
}

// ── Delta desde la lectura anterior — para el chip de las tarjetas KPI ──
function useDelta(value: number | null | undefined): number | null {
  const prevRef = useRef<number | null | undefined>(undefined)
  const [delta, setDelta] = useState<number | null>(null)
  useEffect(() => {
    if (value == null) return
    if (prevRef.current != null && prevRef.current !== value) setDelta(value - prevRef.current)
    prevRef.current = value
  }, [value])
  return delta
}

function DeltaChip({ delta, dec = 1, bueno }: { delta: number | null; dec?: number; bueno: (d: number) => boolean }) {
  if (delta == null || Math.abs(delta) < 10 ** -dec / 2) return (
    <span style={{ fontSize: 14, fontWeight: 600, color: TEXTO.terciario }}>estable</span>
  )
  const ok = bueno(delta)
  return (
    <span style={{ fontSize: 14, fontWeight: 600, color: ok ? SEM.ok : PANEL.rojo }}>
      {delta > 0 ? <ArrowUpIcon className="w-3 h-3 inline-block align-[-1px]" strokeWidth={3} /> : <ArrowDownIcon className="w-3 h-3 inline-block align-[-1px]" strokeWidth={3} />} {Math.abs(delta).toFixed(dec)}
    </span>
  )
}

// ── Relleno de barras: color sólido (Panel SIGMA v2). Los helpers conservan el nombre y la
// firma de cuando eran rayados para no tocar cada barra. ──
function stripedImage(color: string): string {
  return `linear-gradient(${color}, ${color})`
}
// Para un track+fill anidados (fill hijo de un BarTrack) — el fill ocupa el 100% del alto/ancho del track.
function stripedFill(pct: number, color: string): CSSProperties {
  const clamped = Math.max(0, Math.min(100, pct))
  return { width: `${clamped}%`, height: '100%', backgroundImage: stripedImage(color), transition: 'width 1.2s cubic-bezier(0.4,0,0.2,1)' }
}

function BarTrack({ children, height = 16, radius = 8, border }: { children: ReactNode; height?: number; radius?: number; border?: string }) {
  return (
    <div style={{
      position: 'relative', height, borderRadius: radius, overflow: 'hidden', flex: 1,
      boxShadow: `inset 0 0 0 1px ${border ?? 'light-dark(oklch(0.916 0.021 190), oklch(0.34 0.03 190))'}`, boxSizing: 'border-box', padding: 3,
    }}>
      {children}
    </div>
  )
}

// Hay imagen de fondo (Admin → Configuración) → las tarjetas pasan a "vidrio"
const FondoCtx = createContext(false)

// Esquinas luminosas cian de las tarjetas de vidrio
function Esquinas({ r = 22 }: { r?: number }) {
  const c = 'light-dark(oklch(0.510 0.132 195), oklch(0.80 0.12 195))'
  const base: CSSProperties = { position: 'absolute', width: 22, height: 22, pointerEvents: 'none', filter: 'drop-shadow(0 0 6px light-dark(oklch(0.510 0.132 195 / 0.7), oklch(0.80 0.12 195 / 0.7)))' }
  return (
    <>
      <div style={{ ...base, top: 0, left: 0, borderTop: `2px solid ${c}`, borderLeft: `2px solid ${c}`, borderTopLeftRadius: r }} />
      <div style={{ ...base, bottom: 0, right: 0, borderBottom: `2px solid ${c}`, borderRight: `2px solid ${c}`, borderBottomRightRadius: r }} />
    </>
  )
}

function Card({ children, style, id, foco, onFocus }: { children: ReactNode; style?: CSSProperties; id: string; foco: string | null; onFocus: (id: string) => void }) {
  const activo = foco === id
  const atenuado = foco != null && foco !== id
  const vidrio = useContext(FondoCtx)
  const hud = useContext(HudCtx)
  return (
    <div onClick={() => onFocus(id)} style={{
      position: 'relative',
      boxSizing: 'border-box', borderRadius: hud ? 10 : 22, padding: '18px 22px',
      background: vidrio
        ? 'linear-gradient(170deg, light-dark(oklch(0.948 0.021 190 / 0.62), oklch(0.250 0.030 190 / 0.62)) 0%, light-dark(oklch(0.977 0.017 190 / 0.52), oklch(0.170 0.024 190 / 0.52)) 100%)'
        : 'linear-gradient(170deg, light-dark(oklch(0.948 0.021 190), oklch(0.250 0.030 190)) 0%, light-dark(oklch(0.972 0.017 190), oklch(0.185 0.024 190)) 100%)',
      backdropFilter: vidrio ? 'blur(14px) saturate(1.25)' : undefined,
      boxShadow: hud
        ? 'inset 0 0 0 1px light-dark(oklch(0.565 0.110 190 / 0.38), oklch(0.70 0.10 190 / 0.38)), inset 0 0 40px light-dark(oklch(0.675 0.088 190 / 0.1), oklch(0.50 0.08 190 / 0.10)), 0 18px 44px light-dark(oklch(0.400 0.030 190 / 0.125), oklch(0.05 0.02 190 / 0.5))'
        : vidrio
        ? 'inset 0 0 0 1px light-dark(oklch(0.565 0.088 195 / 0.3), oklch(0.70 0.08 195 / 0.30)), inset 0 1px 0 rgb(var(--ov) / 0.10), 0 18px 44px light-dark(oklch(0.400 0.030 190 / 0.125), oklch(0.05 0.02 190 / 0.5))'
        : `inset 0 0 0 1px light-dark(oklch(0.916 0.021 190), oklch(0.340 0.030 190)), 0 18px 44px light-dark(oklch(0.400 0.030 190 / 0.138), oklch(0.09 0.02 190 / 0.55))`,
      outline: activo ? '2px solid light-dark(oklch(0.532 0.099 200), oklch(0.760 0.090 200))' : '2px solid transparent', outlineOffset: -1,
      opacity: atenuado ? 0.34 : 1, transition: 'opacity 0.5s ease, outline-color 0.5s ease',
      display: 'flex', flexDirection: 'column', minHeight: 0, cursor: 'pointer', overflow: 'hidden',
      ...style,
    }}>
      {(vidrio || hud) && <Esquinas r={hud ? 10 : 22} />}
      {children}
    </div>
  )
}

function CardHeader({ title, right }: { title: string; right?: ReactNode }) {
  const hud = useContext(HudCtx)
  return (
    <div style={{ display: 'flex', alignItems: 'baseline', justifyContent: 'space-between', flex: '0 0 auto' }}>
      <div style={{ fontSize: hud ? 17 : 19, fontWeight: hud ? 600 : 500, letterSpacing: hud ? '0.14em' : undefined, textTransform: hud ? 'uppercase' : undefined, color: hud ? 'light-dark(oklch(0.477 0.099 192), oklch(0.86 0.09 192))' : undefined }}>{hud && <span style={{ display: 'inline-block', width: 6, height: 16, marginRight: 10, verticalAlign: -2, background: 'light-dark(oklch(0.510 0.121 192), oklch(0.80 0.11 192))' }} />}{title}</div>
      {right}
    </div>
  )
}

// ── KPI wall — 5 tarjetas, misma geometría, cada una enfoca una sección al hacer clic ──
interface KpiSpec {
  id: string; eyebrow: string; figura: string; sufijo?: string; nota: string; barPct: number
  accent: string; fg: string; nota_fg: string; grad: string; borde: string
  delta: number | null; dec: number; bueno: (d: number) => boolean
  marca?: number   // posición (0-100) de una marca vertical sobre la barra, p. ej. la meta
}
function KpiCard({ k, foco, onFocus }: { k: KpiSpec; foco: string | null; onFocus: (id: string) => void }) {
  const flash = useFlash(k.figura)
  const hud = useContext(HudCtx)
  const atenuado = foco != null && foco !== k.id
  return (
    <div onClick={() => onFocus(k.id)} style={{
      position: 'relative', boxSizing: 'border-box', height: 112, overflow: 'hidden', borderRadius: hud ? 10 : 18, padding: '10px 16px 10px', cursor: 'pointer',
      background: k.grad, boxShadow: `inset 0 0 0 1px ${k.borde}, 0 16px 38px light-dark(oklch(0.400 0.030 190 / 0.125), oklch(0.06 0.02 190 / 0.5))`,
      outline: foco === k.id ? '2px solid light-dark(oklch(0.532 0.099 200), oklch(0.760 0.090 200))' : '2px solid transparent', outlineOffset: -1,
      opacity: atenuado ? 0.34 : 1, transition: 'opacity 0.5s ease, outline-color 0.5s ease',
    }}>
      {hud && <Esquinas r={10} />}
      <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
        <div style={{ width: 7, height: 7, borderRadius: '50%', background: k.accent, flex: '0 0 auto' }} />
        <div style={{ fontSize: 13, fontWeight: 600, letterSpacing: '.09em', textTransform: 'uppercase', color: k.accent }}>{k.eyebrow}</div>
      </div>
      <div style={{ display: 'flex', alignItems: 'baseline', gap: 8, marginTop: 3 }}>
        <div style={{
          fontSize: 34, fontWeight: 300, letterSpacing: '-0.04em', lineHeight: 1, fontVariantNumeric: 'tabular-nums', color: k.fg,
          textShadow: flash ? `0 0 22px ${k.accent}` : '0 0 0 transparent', transition: 'text-shadow 1.1s ease-out',
        }}>{k.figura}</div>
        {k.sufijo && <div style={{ fontSize: 14, fontWeight: 500, color: 'light-dark(oklch(0.370 0.020 190), oklch(0.780 0.020 190))' }}>{k.sufijo}</div>}
      </div>
      <div style={{ display: 'flex', justifyContent: 'space-between', marginTop: 4, minHeight: 18 }}>
        <div style={{ fontSize: 13, fontWeight: 500, color: k.nota_fg, whiteSpace: 'nowrap', overflow: 'hidden', textOverflow: 'ellipsis' }}>{k.nota}</div>
        <DeltaChip delta={k.delta} dec={k.dec} bueno={k.bueno} />
      </div>
      <div style={{ position: 'relative', height: 14, borderRadius: 7, marginTop: 6, boxShadow: `inset 0 0 0 1px ${k.borde}`, padding: 3, boxSizing: 'border-box', overflow: 'hidden' }}>
        <div style={stripedFill(k.barPct, k.accent)} />
        {k.marca != null && <div style={{ position: 'absolute', top: 0, bottom: 0, left: `${k.marca}%`, width: 2, background: TEXTO.primario, opacity: 0.85 }} />}
      </div>
    </div>
  )
}

// ── Panel de campo: cuadritos chicos de vías para que quepan postes SOS, sus cámaras, postes de monitoreo y puentes ──
const ESTADO_SOS: Record<EstadoSos, EstadoCuadro> = {
  ACTIVO: 'up', ACTIVO_SIN_SMS: 'up', VIVO_SIN_SMS: 'degraded', NO_CONFIRMADO: 'degraded', SIN_COMUNICACION: 'down', VERIFICANDO: 'pending',
}
const TEXTO_SOS: Record<EstadoSos, string> = {
  ACTIVO: 'Operativo (por SMS)', ACTIVO_SIN_SMS: 'Responde llamada', VIVO_SIN_SMS: 'Vivo sin SMS', NO_CONFIRMADO: 'No confirmado (posible buzón)',
  SIN_COMUNICACION: 'Sin comunicación', VERIFICANDO: 'Por verificar',
}
const corto = (min: number | null | undefined) =>
  min == null ? '—' : min < 60 ? `${min}m` : min < 1440 ? `${Math.floor(min / 60)}h` : `${Math.floor(min / 1440)}d`
const infoPunto = (i: InventarioPunto | null) => !i ? [] : [
  `${i.codigo}${i.zona ? ` · ${i.zona}` : ''}`,
  i.modulo ? `Módulo CAPE ${i.modulo.codigo}${i.modulo.linea ? ` · chip ${i.modulo.linea} ${i.modulo.operador ?? ''}` : ''}` : '',
  i.router ? `Router ${i.router.codigo}${i.router.linea ? ` · chip ${i.router.linea} ${i.router.operador ?? ''}` : ''}` : '',
].filter(Boolean)

interface Chico { clave: string; txt: string; estado: EstadoCuadro; titulo: string; onClick?: () => void }
function GrupoCampo({ titulo, nota, cuadros }: { titulo: string; nota: string; cuadros: Chico[] }) {
  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'baseline', marginBottom: 3 }}>
        <span style={{ fontSize: 14, fontWeight: 600, letterSpacing: '.1em', textTransform: 'uppercase', color: TEXTO.primario }}>{titulo}</span>
        <span style={{ fontSize: 14, fontWeight: 500, color: TEXTO.primario }}>{nota}</span>
      </div>
      {/* Mismo cuadrito que "Estaciones de peaje" (MatrizEquipos): 34×30, separación 7, radio 8, letra 15 seminegrita.
          Ancho fijo aunque la última fila quede a medias, para que ambos tableros se vean iguales. */}
      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, 34px)', gap: 7 }}>
        {cuadros.map(c => {
          const e = ESTILO[c.estado]
          return (
            <div key={c.clave} title={c.titulo} onClick={ev => { if (c.onClick) { ev.stopPropagation(); c.onClick() } }} className="noc-chip" style={{
              height: 30, boxSizing: 'border-box', borderRadius: 8, display: 'flex', alignItems: 'center', justifyContent: 'center', minWidth: 0, overflow: 'hidden',
              // Textos largos (puentes: CA-1, HB-5) con letra más chica para no ensanchar el cuadrito
              fontSize: c.txt.length > 3 ? 11 : 15, fontWeight: 600, letterSpacing: c.txt.length > 3 ? '-0.02em' : '0.01em', fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap',
              background: e.bg, color: e.fg, boxShadow: e.borde ? 'inset 0 0 0 1px rgb(var(--s3))' : e.sh,
              cursor: c.onClick ? 'pointer' : 'default',
              animation: c.estado === 'down' ? 'blinkDown 2s ease-in-out infinite' : undefined,
            }}>{c.txt}</div>
          )
        })}
      </div>
    </div>
  )
}

// La tarjeta "Estaciones" queda oculta por ahora: su espacio lo usa "Postes en campo". Poner true para volver a mostrarla.
const MOSTRAR_ESTACIONES = false

interface AlertaActiva { key: string; tag: 'SOS' | 'EQUIPO' | 'RED'; sev: 'critico' | 'warn'; titulo: string; detalle: string; min: number | null }

export function RedesComunicaciones() {
  const escala = useEscalaTablero(1920)
  const navigate = useNavigate()
  const { playDown, playUp } = useAlertSound()
  const [fondo, setFondo] = useState('')
  const [hud, setHud] = useState(false)
  const [oscuridad, setOscuridad] = useState(62)
  aplicarPaleta(hud)
  useEffect(() => {
    fetch('/api/config', { credentials: 'include' })
      .then(r => r.ok ? r.json() : [])
      .then((rows: { clave: string; valor: string }[]) => {
        setFondo(rows.find(r => r.clave === 'fondo_imagen')?.valor ?? '')
        setOscuridad(parseInt(rows.find(r => r.clave === 'fondo_oscuridad')?.valor ?? '62', 10) || 0)
        setHud(rows.find(r => r.clave === 'dashboard_estilo')?.valor === 'hud')
      })
      .catch(() => {})
  }, [])
  const [foco, setFoco] = useState<string | null>(null)
  const onFocus = (id: string) => setFoco(f => f === id ? null : id)
  const [equipoSel, setEquipoSel] = useState<EquipoLive | null>(null)

  const [incidentesAbiertos, setIncidentesAbiertos] = useState<IncidenteItem[]>([])
  const [resumenInc, setResumenInc] = useState<IncidenteResumen | null>(null)
  const cargarIncidentes = () => {
    api.incidentes({ soloAbiertos: true, pageSize: 100 }).then(r => setIncidentesAbiertos(r.items)).catch(() => {})
    api.incidentesResumen(7).then(setResumenInc).catch(() => {})
  }
  const { data } = useLiveDashboard(estado => (estado === 'DOWN' ? playDown() : playUp()), cargarIncidentes)
  useEffect(() => {
    cargarIncidentes()
    const id = setInterval(cargarIncidentes, 60_000)
    return () => clearInterval(id)
  }, [])

  const [porEstacionSla, setPorEstacionSla] = useState<SlaEstacion[]>([])
  useEffect(() => {
    const cargar = () => {
      const desde = new Date(Date.now() - 30 * 86_400_000).toISOString().slice(0, 10)
      api.slaPorEstacion({ desde }).then(setPorEstacionSla).catch(() => {})
    }
    cargar()
    const id = setInterval(cargar, 5 * 60_000)
    return () => clearInterval(id)
  }, [])

  const [checksServ, setChecksServ] = useState<ServicioCheckLive[]>([])
  useEffect(() => {
    const cargar = () => { api.servicioChecks().then(setChecksServ).catch(() => {}) }
    cargar()
    const id = setInterval(cargar, 30_000)
    return () => clearInterval(id)
  }, [])

  const [servicios, setServicios] = useState<ServicioLive[]>([])
  useEffect(() => {
    const cargar = () => { api.servicios().then(setServicios).catch(() => {}) }
    cargar()
    const id = setInterval(cargar, 5 * 60_000)
    return () => clearInterval(id)
  }, [])

  // Postes SOS, cámaras SOS, postes de monitoreo y puentes
  const [campo, setCampo] = useState<CampoDatos | null>(null)
  useEffect(() => {
    const cargar = () => { comunicacionesCampo().then(setCampo).catch(() => {}) }
    cargar()
    const id = setInterval(cargar, 30_000)
    return () => clearInterval(id)
  }, [])

  const estaciones = useMemo(() => {
    if (!data) return []
    return [...data.estaciones].sort((a, b) => ORDEN_ESTACIONES.indexOf(a.nombre) - ORDEN_ESTACIONES.indexOf(b.nombre))
  }, [data])
  const kpis = data?.kpis
  const fueraDeLinea = kpis ? kpis.total - kpis.ups : 0
  const fueraDelta = useDelta(fueraDeLinea)

  // Latencia por estación (mismo cálculo que el Panel de control)
  const latencia = useMemo(() => estaciones.map(est => {
    const lats = est.vias.flatMap(v => v.equipos).filter(e => e.monitorear).map(e => e.latenciaMs).filter((n): n is number => n != null)
    return { nombre: est.nombre, avg: lats.length ? Math.round(lats.reduce((a, b) => a + b, 0) / lats.length) : null }
  }), [estaciones])
  const latConDato = latencia.filter(l => l.avg != null) as { nombre: string; avg: number }[]
  const peorLat = latConDato.reduce<{ nombre: string; avg: number } | null>((p, l) => !p || l.avg > p.avg ? l : p, null)
  const promLat = latConDato.length ? Math.round(latConDato.reduce((s, l) => s + l.avg, 0) / latConDato.length) : null
  const slaGlobal = porEstacionSla.length ? porEstacionSla.reduce((s, e) => s + e.uptimePct, 0) / porEstacionSla.length : null

  const equiposCaidos = useMemo(() => estaciones.flatMap(est =>
    est.vias.flatMap(v => v.equipos.filter(e => e.monitorear && e.ultimoEstado === 'DOWN').map(e => ({ ...e, estacion: est.nombre })))
  ), [estaciones])

  // ── Campo ──
  const sos = campo?.sos ?? []
  const nSos = (e: EstadoCuadro) => sos.filter(p => ESTADO_SOS[p.estado] === e).length
  const vivosSos = sos.filter(p => p.estado === 'ACTIVO' || p.estado === 'ACTIVO_SIN_SMS' || p.estado === 'VIVO_SIN_SMS').length
  const sinComSos = sos.filter(p => p.estado === 'SIN_COMUNICACION')
  const aInventario = (i: InventarioPunto | null) => i ? () => navigate(`/inventario/activos?q=${encodeURIComponent(i.codigo)}&estado=todos`) : undefined
  const chicosSos: Chico[] = sos.map(p => ({
    clave: `s${p.numero}`, txt: p.etiqueta, estado: ESTADO_SOS[p.estado],
    titulo: [`Poste SOS ${p.etiqueta}: ${TEXTO_SOS[p.estado]}${p.probable ? ' (probable)' : ''}`,
      `Último SMS: ${p.minSinSms == null ? 'nunca' : `hace ${corto(p.minSinSms)}`}`, ...infoPunto(p.inventario)].join('\n'),
    onClick: () => navigate('/postes-sos'),
  }))
  const camaras = campo?.camaras ?? []
  const camarasDeMonitoreo = campo?.camarasDe !== 'sos'
  const chicosCam: Chico[] = camarasDeMonitoreo
    // Las cámaras por correo son de los postes de monitoreo: las de los postes SOS aún no tienen fuente
    ? sos.map(p => ({
        clave: `c${p.numero}`, txt: p.etiqueta, estado: 'na' as EstadoCuadro,
        titulo: [`Cámara del poste SOS ${p.etiqueta}: sin monitoreo todavía`, ...infoPunto(p.inventario)].join('\n'),
      }))
    : camaras.map(c => ({
    clave: `c${c.numero}`, txt: c.etiqueta, estado: c.estado === 'operativo' ? 'up' : c.estado === 'caido' ? 'down' : 'na',
    titulo: [`Cámara del poste SOS ${c.etiqueta}: ${c.estado === 'operativo' ? 'en línea' : c.estado === 'caido' ? 'sin correo reciente' : 'sin datos'}`,
      `Último correo: ${c.minSinCorreo == null ? 'nunca' : `hace ${corto(c.minSinCorreo)}`}`, ...infoPunto(c.inventario)].join('\n'),
    onClick: aInventario(c.inventario),
  }))
  const sinFuente = (lista: CampoDatos['monitoreo'], prefijo: string, nombre: (e: string) => string, txt: (e: string, i: number) => string): Chico[] =>
    lista.map((p, i) => ({
      clave: `${prefijo}${p.etiqueta}`, txt: txt(p.etiqueta, i), estado: 'na' as EstadoCuadro,
      titulo: [`${nombre(p.etiqueta)}: sin monitoreo todavía`, ...infoPunto(p.inventario)].join('\n'), onClick: aInventario(p.inventario),
    }))
  const textoCaidas = (n?: number | null) => n == null ? 'Caídas en 7 días: —' : n === 0 ? 'Sin caídas en 7 días' : `Caídas en 7 días: ${n}`
  // Postes de monitoreo: con estado si tienen cámara reportando por correo; si no, sin monitoreo
  const chicosMon: Chico[] = (campo?.monitoreo ?? []).map(p => p.estado === 'sin_monitoreo'
    ? sinFuente([p], 'm', e => `Poste de monitoreo ${e}`, e => e)[0]
    : {
        clave: `m${p.etiqueta}`, txt: p.etiqueta, estado: p.estado === 'operativo' ? 'up' : p.estado === 'caido' ? 'down' : 'na',
        titulo: [`Poste de monitoreo ${p.etiqueta}: cámara ${p.estado === 'operativo' ? 'en línea' : p.estado === 'caido' ? 'sin correo reciente' : 'sin datos'}`,
          `Último correo: ${p.minSinCorreo == null ? 'nunca' : `hace ${corto(p.minSinCorreo)}`}`, textoCaidas(p.caidas7d), ...infoPunto(p.inventario)].join('\n'),
        onClick: aInventario(p.inventario),
      })
  const monConFuente = (campo?.monitoreo ?? []).filter(p => p.estado !== 'sin_monitoreo')
  const monUp = chicosMon.filter(c => c.estado === 'up').length
  const fechaCorreo = campo?.ultimoCorreoCamaras ? new Date(campo.ultimoCorreoCamaras).toLocaleDateString('es-PE') : '—'
  const notaMon = monConFuente.length === 0 ? `${chicosMon.length} · monitoreo pendiente`
    : monConFuente.every(p => p.estado === 'sin_datos') ? `cámaras sin correos desde ${fechaCorreo}`
    : `${monUp}/${chicosMon.length} cámaras en línea`
  // Puentes: con estado si su cámara manda correo (PTE_CARRIZAL_01); si no, sin monitoreo
  const chicosPte: Chico[] = (campo?.puentes ?? []).map(p => {
    // CAM-PT-CA-01 → "CA-1"
    const txt = p.etiqueta.replace(/^([A-Za-z]{2})-0*(\d+)$/, '$1-$2')
    if (p.estado === 'sin_monitoreo') return { ...sinFuente([p], 'p', e => `Puente ${e}`, () => txt)[0] }
    return {
      clave: `p${p.etiqueta}`, txt, estado: p.estado === 'operativo' ? 'up' : p.estado === 'caido' ? 'down' : 'na',
      titulo: [`Puente ${p.etiqueta}${p.puente ? ` (${p.puente})` : ''}: cámara ${p.estado === 'operativo' ? 'en línea' : p.estado === 'caido' ? 'sin correo reciente' : 'sin datos'}`,
        `Último correo${p.codigoCorreo ? ` de ${p.codigoCorreo}` : ''}: ${p.minSinCorreo == null ? 'nunca' : `hace ${corto(p.minSinCorreo)}`}`, textoCaidas(p.caidas7d), ...infoPunto(p.inventario)].join('\n'),
      onClick: aInventario(p.inventario),
    }
  })
  const pteConFuente = (campo?.puentes ?? []).filter(p => p.estado !== 'sin_monitoreo')
  const pteUp = chicosPte.filter(c => c.estado === 'up').length
  const fechaCorreoPte = campo?.ultimoCorreoPuentes ? new Date(campo.ultimoCorreoPuentes).toLocaleDateString('es-PE') : '—'
  const notaPte = pteConFuente.length === 0 ? `${chicosPte.length} · monitoreo pendiente`
    : pteConFuente.every(p => p.estado === 'sin_datos') ? `cámaras sin correos desde ${fechaCorreoPte}`
    : `${pteUp}/${chicosPte.length} cámaras en línea`
  const camUp = chicosCam.filter(c => c.estado === 'up').length
  const camSinDatos = !camarasDeMonitoreo && chicosCam.length > 0 && chicosCam.every(c => c.estado === 'na')

  // ── Alertas activas: postes SOS, equipos y red ──
  const alertas = useMemo<AlertaActiva[]>(() => {
    const ahora = Date.now()
    const tipoPorEquipo = new Map(incidentesAbiertos.map(i => [i.equipoId, i.tipo]))
    const out: AlertaActiva[] = []
    ;(campo?.sos ?? []).filter(p => p.estado === 'SIN_COMUNICACION').forEach(p => out.push({
      key: `sos${p.numero}`, tag: 'SOS', sev: 'critico', titulo: `Poste ${p.numero}`,
      detalle: `Sin comunicación${p.probable ? ' (probable)' : ''} · ${p.minSinSms == null ? 'nunca envió SMS' : `último SMS hace ${corto(p.minSinSms)}`}`,
      min: p.minSinSms,
    }))
    equiposCaidos.forEach(e => {
      const min = e.incMin ?? (e.incInicio ? Math.max(0, (ahora - new Date(e.incInicio).getTime()) / 60_000) : null)
      out.push({
        key: `eq${e.id}`, tag: 'EQUIPO', sev: tipoPorEquipo.get(e.id) === 'Real' || !tipoPorEquipo.has(e.id) ? 'critico' : 'warn',
        titulo: e.nombre, detalle: `${e.estacion} · sin respuesta`, min: min != null ? Math.round(min) : null,
      })
    })
    latencia.filter(l => (l.avg ?? 0) >= 24).forEach(l => out.push({
      key: `lat${l.nombre}`, tag: 'RED', sev: 'warn', titulo: `Latencia ${l.nombre}`, detalle: `${l.avg} ms · umbral 24 ms`, min: null,
    }))
    return out.sort((a, b) => (a.sev === b.sev ? 0 : a.sev === 'critico' ? -1 : 1))
  }, [campo, equiposCaidos, incidentesAbiertos, latencia])
  const nTag = (t: AlertaActiva['tag']) => alertas.filter(a => a.tag === t).length

  if (!data) return (
    <div style={{ width: '100vw', height: '100vh', display: 'flex', alignItems: 'center', justifyContent: 'center', background: 'light-dark(oklch(0.980 0.013 189), #04100f)', color: TEXTO.secundario }}>
      Cargando…
    </div>
  )

  const pctSos = sos.length ? vivosSos / sos.length * 100 : 0
  const latAlta = (peorLat?.avg ?? 0) >= 24
  const kpiSpecsBase: KpiSpec[] = [
    {
      id: 'equipos', eyebrow: 'EQUIPOS EN LÍNEA', figura: String(kpis?.ups ?? '—'), sufijo: `de ${kpis?.total ?? '—'}`,
      nota: fueraDeLinea === 0 ? 'todos respondiendo' : `${fueraDeLinea} sin respuesta`,
      barPct: kpis && kpis.total > 0 ? kpis.ups / kpis.total * 100 : 0,
      accent: SEM.ok, fg: 'light-dark(oklch(0.455 0.154 172), oklch(0.900 0.140 172))', nota_fg: 'light-dark(oklch(0.410 0.030 172), oklch(0.740 0.030 172))',
      grad: 'linear-gradient(150deg, light-dark(oklch(0.937 0.042 172), oklch(0.280 0.060 172)), light-dark(oklch(0.970 0.018 185), oklch(0.190 0.026 185)) 68%)', borde: 'light-dark(oklch(0.887 0.049 172), oklch(0.420 0.070 172))',
      delta: fueraDelta, dec: 0, bueno: d => d < 0,
    },
    {
      id: 'campo', eyebrow: 'POSTES SOS OPERATIVOS', figura: campo ? String(vivosSos) : '—', sufijo: `de ${sos.length || '—'} · ${pctSos.toFixed(0)}%`,
      nota: sinComSos.length ? `${sinComSos.length} sin comunicación` : 'todos contestan',
      barPct: pctSos,
      accent: PANEL.rojo, fg: 'light-dark(oklch(0.471 0.143 25), oklch(0.870 0.130 25))', nota_fg: 'light-dark(oklch(0.532 0.077 25), oklch(0.760 0.070 25))',
      grad: 'linear-gradient(150deg, light-dark(oklch(0.940 0.041 25), oklch(0.272 0.058 25)), light-dark(oklch(0.971 0.017 190), oklch(0.188 0.024 190)) 68%)', borde: 'light-dark(oklch(0.891 0.049 25), oklch(0.410 0.070 25))',
      delta: null, dec: 0, bueno: d => d > 0,
    },
    {
      id: 'estaciones', eyebrow: 'DISPONIBILIDAD · 30 DÍAS', figura: slaGlobal != null ? slaGlobal.toFixed(2) : '—', sufijo: '%',
      nota: slaGlobal != null ? `${Math.max(0, 100 - slaGlobal).toFixed(2)} pp sin conexión` : '—',
      barPct: slaGlobal ?? 0,
      accent: SEM.info, fg: 'light-dark(oklch(0.471 0.099 200), oklch(0.870 0.090 200))', nota_fg: 'light-dark(oklch(0.410 0.035 200), oklch(0.740 0.035 200))',
      grad: 'linear-gradient(150deg, light-dark(oklch(0.939 0.038 205), oklch(0.275 0.055 205)), light-dark(oklch(0.971 0.017 190), oklch(0.188 0.024 190)) 68%)', borde: 'light-dark(oklch(0.889 0.042 205), oklch(0.415 0.060 205))',
      delta: null, dec: 2, bueno: d => d > 0,
    },
    {
      id: 'estaciones', eyebrow: peorLat ? `LATENCIA · ${peorLat.nombre}` : 'LATENCIA', figura: peorLat ? String(peorLat.avg) : '—', sufijo: `ms · umbral 24${promLat != null ? ` · prom. ${promLat} ms` : ''}`,
      nota: latAlta ? 'sobre el umbral' : 'dentro del umbral', barPct: Math.min(100, (peorLat?.avg ?? 0) / 40 * 100), marca: 24 / 40 * 100,
      accent: latAlta ? SEM.warn : SEM.ok, fg: 'light-dark(oklch(0.466 0.121 78), oklch(0.880 0.110 78))', nota_fg: 'light-dark(oklch(0.390 0.055 78), oklch(0.760 0.055 78))',
      grad: 'linear-gradient(150deg, light-dark(oklch(0.938 0.038 78), oklch(0.278 0.055 78)), light-dark(oklch(0.971 0.017 190), oklch(0.188 0.024 190)) 68%)', borde: 'light-dark(oklch(0.888 0.043 78), oklch(0.418 0.062 78))',
      delta: null, dec: 0, bueno: d => d < 0,
    },
    {
      id: 'alertas', eyebrow: 'ALERTAS ACTIVAS', figura: String(alertas.length),
      nota: `${nTag('SOS')} SOS · ${nTag('EQUIPO')} equipos · ${nTag('RED')} red${resumenInc?.mttrMin != null ? ` · MTTR ${fmtDur(resumenInc.mttrMin)}` : ''}`,
      barPct: Math.min(100, alertas.length / 18 * 100),
      accent: PANEL.rojo, fg: 'light-dark(oklch(0.471 0.143 25), oklch(0.870 0.130 25))', nota_fg: 'light-dark(oklch(0.532 0.077 25), oklch(0.760 0.070 25))',
      grad: 'linear-gradient(150deg, light-dark(oklch(0.940 0.041 25), oklch(0.272 0.058 25)), light-dark(oklch(0.971 0.017 190), oklch(0.188 0.024 190)) 68%)', borde: 'light-dark(oklch(0.891 0.049 25), oklch(0.410 0.070 25))',
      delta: null, dec: 0, bueno: d => d < 0,
    },
  ]
  const kpiSpecs: KpiSpec[] = hud
    ? kpiSpecsBase.map(k => k.id === 'alertas' ? k : {
        ...k, accent: 'light-dark(oklch(0.510 0.110 192), oklch(0.80 0.10 192))', fg: 'light-dark(oklch(0.460 0.099 192), oklch(0.89 0.09 192))', nota_fg: 'light-dark(oklch(0.410 0.040 192), oklch(0.74 0.04 192))',
        grad: 'linear-gradient(150deg, light-dark(oklch(0.939 0.038 192), oklch(0.275 0.055 192)), light-dark(oklch(0.971 0.017 190), oklch(0.188 0.024 190)) 68%)', borde: 'light-dark(oklch(0.887 0.045 192), oklch(0.42 0.065 192))',
      })
    : kpiSpecsBase

  const sla = new Map(porEstacionSla.map(e => [e.estacion, e.uptimePct]))
  const feedItems = alertas
  const tagColor = (a: AlertaActiva) => a.sev === 'critico' ? PANEL.rojo : SEM.warn

  return (
    <div style={{ width: '100%', minHeight: '100vh', display: 'flex', background: 'light-dark(oklch(0.980 0.013 189), #04100f)', overflowX: 'hidden' }}>
    <div style={{ width: 1920 * escala, height: 1080 * escala, flex: '0 0 auto', margin: '0 auto', overflow: 'hidden' }}>
      <div style={{
        width: 1920, height: 1080, flex: '0 0 auto', transform: `scale(${escala})`, transformOrigin: 'top left',
        boxSizing: 'border-box', padding: '14px 22px 14px', display: 'flex', flexDirection: 'column', gap: 10,
        fontFamily: 'var(--app-font)', color: TEXTO.primario, overflow: 'hidden', backgroundColor: 'light-dark(oklch(0.974 0.014 190), #061413)',
        backgroundImage: (fondo ? [
          `linear-gradient(180deg, oklch(0.12 0.02 190 / ${(oscuridad / 100).toFixed(2)}), oklch(0.09 0.02 190 / ${Math.min(1, oscuridad / 100 + 0.12).toFixed(2)}))`,
          `url(/api/audio/${fondo})`,
        ] : hud ? [
          'radial-gradient(900px 600px at 50% 45%, light-dark(oklch(0.930 0.042 190 / 0.35), oklch(0.30 0.06 190 / 0.35)), transparent 70%)',
          'linear-gradient(light-dark(oklch(0.510 0.110 190 / 0.05), oklch(0.80 0.10 190 / 0.05)) 1px, transparent 1px)',
          'linear-gradient(90deg, light-dark(oklch(0.510 0.110 190 / 0.05), oklch(0.80 0.10 190 / 0.05)) 1px, transparent 1px)',
        ] : [
          'radial-gradient(1200px 700px at 8% -12%, light-dark(oklch(0.919 0.032 185 / 0.65), oklch(0.33 0.045 185 / 0.65)), transparent 66%)',
          'radial-gradient(1000px 620px at 98% 2%, light-dark(oklch(0.930 0.028 200 / 0.45), oklch(0.30 0.040 200 / 0.45)), transparent 64%)',
          'radial-gradient(1100px 700px at 55% 120%, light-dark(oklch(0.945 0.025 190 / 0.55), oklch(0.26 0.035 190 / 0.55)), transparent 70%)',
        ]).join(', '),
        backgroundSize: fondo ? 'cover' : hud ? 'auto, 44px 44px, 44px 44px' : undefined, backgroundPosition: fondo ? 'center' : undefined,
      }}>
        <style>{`
          @keyframes breathe { 0%,100%{opacity:1} 50%{opacity:.35} }
          @keyframes blinkDown { 0%,100% { opacity:1; } 50% { opacity:.55; } }
          .noc-chip { transition: transform .12s ease, filter .12s ease; }
          .noc-chip:hover { transform: scale(1.12); filter: brightness(1.15); z-index: 5; }
        `}</style>
        <FondoCtx.Provider value={!!fondo}>
        <HudCtx.Provider value={hud}>

        <WallTopbar activo="Redes y comunicaciones" />

        {/* ── KPIs ── */}
        <div style={{ flex: '0 0 auto', display: 'grid', gridTemplateColumns: 'repeat(5, 1fr)', gap: 12 }}>
          {kpiSpecs.map((k, i) => <KpiCard key={i} k={k} foco={foco} onFocus={onFocus} />)}
        </div>

        {/* ── Fila 1: conectividad de nodos · estaciones · postes SOS en campo ── */}
        <div style={{ flex: '0 0 420px', minHeight: 0, display: 'grid', gridTemplateColumns: MOSTRAR_ESTACIONES ? '1.35fr 0.8fr 1.1fr' : '1fr 1.2fr', gap: 12 }}>
          <Card id="equipos" foco={foco} onFocus={onFocus} style={{ padding: '14px 18px' }}>
            <SigmaTopologia estaciones={estaciones} servicioChecks={checksServ} hud={hud} />
          </Card>

          {MOSTRAR_ESTACIONES && <Card id="estaciones" foco={foco} onFocus={onFocus} style={{ padding: '14px 20px 12px', justifyContent: 'space-between' }}>
            <CardHeader title="Estaciones" right={<div style={{ fontSize: 14, fontWeight: 500, color: TEXTO.terciario }}>equipos · latencia · 30 d</div>} />
            <div style={{ display: 'grid', gridTemplateColumns: '84px 1fr 58px 52px 54px', gap: '0 10px', fontSize: 12, fontWeight: 600, letterSpacing: '.1em', color: TEXTO.terciario, marginTop: 6 }}>
              <span>ESTACIÓN</span><span>EQUIPOS</span><span style={{ textAlign: 'right' }}>N.º</span><span style={{ textAlign: 'right' }}>LAT.</span><span style={{ textAlign: 'right' }}>30 D</span>
            </div>
            <div style={{ display: 'flex', flexDirection: 'column', justifyContent: 'space-around', flex: 1 }}>
              {estaciones.map(est => {
                const lat = latencia.find(l => l.nombre === est.nombre)?.avg ?? null
                const pct = est.total > 0 ? est.up / est.total * 100 : 0
                const s30 = sla.get(est.nombre)
                const completo = est.up === est.total
                return (
                  <div key={est.id} style={{ display: 'grid', gridTemplateColumns: '84px 1fr 58px 52px 54px', gap: '0 10px', alignItems: 'center' }}>
                    <span style={{ fontSize: 16, fontWeight: 600, color: estColor(est.nombre) }}>{est.nombre}</span>
                    <BarTrack height={12}><div style={stripedFill(pct, completo ? SEM.ok : SEM.critico)} /></BarTrack>
                    <span style={{ textAlign: 'right', fontSize: 15, fontWeight: 600, fontVariantNumeric: 'tabular-nums', color: completo ? SEM.ok : SEM.critico }}>{est.up}/{est.total}</span>
                    <span style={{ textAlign: 'right', fontSize: 15, fontWeight: 600, fontVariantNumeric: 'tabular-nums', color: (lat ?? 0) >= 24 ? SEM.warn : TEXTO.primario }}>{lat != null ? `${lat} ms` : '—'}</span>
                    <span style={{ textAlign: 'right', fontSize: 15, fontWeight: 500, fontVariantNumeric: 'tabular-nums', color: s30 != null && slaGlobal != null && s30 < slaGlobal - 0.1 ? SEM.warn : TEXTO.secundario }}>{s30 != null ? s30.toFixed(2) : '—'}</span>
                  </div>
                )
              })}
            </div>
            <div style={{ paddingTop: 8, boxShadow: 'inset 0 1px 0 light-dark(oklch(0.919 0.018 190), oklch(0.330 0.026 190))' }}>
              <div style={{ fontSize: 13, fontWeight: 600, letterSpacing: '.12em', color: TEXTO.terciario, marginBottom: 6 }}>SERVICIOS</div>
              <div style={{ display: 'grid', gridTemplateColumns: `repeat(${Math.max(1, Math.min(4, servicios.length))}, 1fr)`, gap: 6 }}>
                {servicios.slice(0, 4).map(sv => {
                  const color = sv.uptimePct == null ? SEM.info : sv.uptimePct < 99.5 ? SEM.warn : SEM.ok
                  return (
                    <div key={sv.id} style={{ display: 'flex', alignItems: 'center', gap: 8, padding: '6px 10px', borderRadius: 10, background: 'light-dark(oklch(0.961 0.018 190), oklch(0.215 0.026 190))', minWidth: 0 }}>
                      <span style={{ width: 7, height: 7, borderRadius: '50%', background: color, flex: '0 0 auto' }} />
                      <span style={{ flex: 1, minWidth: 0, fontSize: 14, fontWeight: 500, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{sv.nombre}</span>
                      <span style={{ fontSize: 12, color, whiteSpace: 'nowrap' }}>{sv.uptimePct == null ? 'sin dato' : `${sv.uptimePct.toFixed(1)}%`}</span>
                    </div>
                  )
                })}
              </div>
            </div>
          </Card>}

          <Card id="campo" foco={foco} onFocus={onFocus} style={{ padding: '12px 18px 10px', gap: 6 }}>
            {/* Mismo estilo de título que "Conectividad de nodos" (SigmaTopologia) */}
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'baseline', flex: '0 0 auto' }}>
              <div style={{ fontSize: 17, fontWeight: 600, letterSpacing: '.14em', textTransform: 'uppercase', color: PANEL.acento }}>Postes en campo</div>
              <div style={{ fontSize: 13, fontWeight: 500, color: TEXTO.terciario }}>
              <span style={{ color: SEM.ok }}>{nSos('up')} operativos</span> · <span style={{ color: PANEL.rojo }}>{nSos('down')} sin comunicación</span> · <span style={{ color: SEM.warn }}>{nSos('degraded')} no confirmado</span>
              </div>
            </div>
            <div style={{ display: 'flex', flexDirection: 'column', justifyContent: 'space-between', flex: 1, gap: 4, minHeight: 0 }}>
              <GrupoCampo titulo="Postes SOS · módulo" nota={`${vivosSos}/${sos.length} contestan`} cuadros={chicosSos} />
              <GrupoCampo titulo="Cámaras SOS" nota={camarasDeMonitoreo ? `${chicosCam.length} · monitoreo pendiente` : camSinDatos ? `sin correos desde ${fechaCorreo}` : `${camUp}/${chicosCam.length} en línea`} cuadros={chicosCam} />
              <GrupoCampo titulo="Postes de monitoreo" nota={notaMon} cuadros={chicosMon} />
              <GrupoCampo titulo="Puentes" nota={notaPte} cuadros={chicosPte} />
            </div>
          </Card>
        </div>

        {/* ── Fila 2: equipos en campo a todo el ancho (las alertas van en la franja de abajo) ── */}
        <div style={{ flex: '1 1 auto', minHeight: 0, overflow: 'hidden' }}>
          {/* 8 filas de 26 px (con la del switch) ocupan lo mismo que las 7 de 30 px de antes */}
          <MatrizEquipos estaciones={estaciones} onEquipoClick={setEquipoSel} rowH={26} titulo="Estaciones de peaje"
            tituloEstilo={{ fontSize: 17, fontWeight: 600, letterSpacing: '.14em', textTransform: 'uppercase', color: PANEL.acento }} />
        </div>

        {/* ── Feed de alertas (igual que el Panel de control) ── */}
        <style>{`@keyframes ticker { from { transform: translateX(0) } to { transform: translateX(-50%) } }`}</style>
        <div style={{ flex: '0 0 auto', display: 'flex', alignItems: 'center', gap: 14, height: 38, padding: '0 16px', borderRadius: hud ? 8 : 999, background: 'light-dark(oklch(0.966 0.018 190), oklch(0.200 0.026 190))', boxShadow: `inset 0 0 0 1px ${feedItems.some(a => a.sev === 'critico') ? 'light-dark(oklch(0.675 0.132 25), oklch(0.50 0.12 25))' : 'light-dark(oklch(0.909 0.020 190), oklch(0.360 0.028 190))'}` }}>
          <div style={{ flex: '0 0 auto', display: 'flex', alignItems: 'center', gap: 8, fontSize: 13, fontWeight: 600, letterSpacing: '.12em', color: feedItems.some(a => a.sev === 'critico') ? PANEL.rojo : feedItems.length ? PANEL.naranja : SEM.ok }}>
            <span style={{ width: 8, height: 8, borderRadius: '50%', background: feedItems.some(a => a.sev === 'critico') ? PANEL.rojo : feedItems.length ? PANEL.naranja : SEM.ok, animation: feedItems.length ? 'breathe 1.4s ease-in-out infinite' : undefined }} />
            ALERTAS · {feedItems.length}
          </div>
          <div style={{ flex: '1 1 auto', minWidth: 0, overflow: 'hidden', position: 'relative' }}>
            {feedItems.length === 0
              ? <div style={{ fontSize: 15, fontWeight: 500, color: TEXTO.secundario }}>Sin alertas en vivo · red, equipos y postes respondiendo</div>
              : (
                <div style={{ display: 'flex', width: 'max-content', animation: `ticker ${Math.max(30, feedItems.length * 9)}s linear infinite` }}>
                  {[0, 1].map(copia => (
                    <div key={copia} style={{ display: 'flex', alignItems: 'center', gap: 34, paddingRight: 34 }}>
                      {feedItems.map(a => (
                        <div key={a.key} style={{ display: 'flex', alignItems: 'center', gap: 9, whiteSpace: 'nowrap', fontSize: 15, fontWeight: 500 }}>
                          <span style={{ padding: '1px 8px', borderRadius: 6, fontSize: 12, fontWeight: 700, letterSpacing: '.08em', color: 'light-dark(oklch(0.981 0.021 200), oklch(0.16 0.03 200))', background: tagColor(a) }}>{a.tag}</span>
                          {a.titulo} · {a.detalle}
                        </div>
                      ))}
                    </div>
                  ))}
                </div>
              )}
          </div>
          {foco != null && (
            <div onClick={() => setFoco(null)} style={{ flex: '0 0 auto', cursor: 'pointer', fontSize: 14, fontWeight: 600, letterSpacing: '.04em', color: 'light-dark(oklch(0.477 0.110 195), oklch(0.860 0.100 195))' }}>VER TODO</div>
          )}
        </div>
        </HudCtx.Provider>
        </FondoCtx.Provider>
      </div>
    </div>
    <EquipoModal equipo={equipoSel} onClose={() => setEquipoSel(null)} />
    </div>
  )
}
