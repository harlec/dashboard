import { ChatBubbleLeftIcon, ExclamationTriangleIcon, PhoneIcon, PhoneXMarkIcon, PlusIcon, QuestionMarkCircleIcon, SignalSlashIcon } from '@heroicons/react/24/outline'
import { useCallback, useEffect, useState } from 'react'
import { postesSosApi, type DetallePoste, type EstadoPoste, type ListadoPostes, type PosteSos } from '../api/postesSos'
import { DonutChart } from '../components/DonutChart'
import { ScaledPage } from '../components/ScaledStage'
import { EnVentana } from '../components/EnVentana'
import { WallTopbar } from '../components/WallTopbar'
import { useAuth } from '../hooks/useAuth'
import { Campo } from './inventario/comun'

// Postes SOS: lo que importa es que el poste atienda. Verde: confirmado por SMS. Amarillo: sin SMS pero responde la
// llamada. Violeta: contesta pero lleva más de 24 h sin SMS (revisar chip o módulo). Rojo: sin comunicación.
// Naranja: llamada demasiado larga, posible buzón. Gris: aún sin verificar.
// Cada estado lleva además icono y texto, no solo color. Reglas en el backend: PostesSosReglas.
// Los postes deshabilitados no se muestran; se habilitan en Admin → Configuración → Postes SOS.

type Grupo = 'operativo' | 'sinSms' | 'caido' | 'noConfirmado' | 'verificar'
interface Estilo { label: string; color: string; ayuda: string; bg: string; fg: string; sh: string }
const GRUPOS: Record<Grupo, Estilo> = {
  operativo: {
    label: 'Operativos', color: '#72BF44', ayuda: 'Confirmados por llamada o por SMS',
    bg: 'linear-gradient(180deg, #72BF44, #0DB14B)', fg: 'light-dark(oklch(0.942 0.045 147), #0B2E12)',
    sh: '0 0 14px #72BF4459, inset 0 1px 0 rgb(var(--ov) / 0.30)',
  },
  sinSms: {
    label: 'Vivo sin SMS', color: '#A78BFA', ayuda: 'Contesta la llamada pero no envía SMS hace más de 24 h: revisar chip o módulo',
    bg: 'linear-gradient(180deg, #C4B5FD, #8B5CF6)', fg: '#1E1238',
    sh: '0 0 14px #A78BFA55, inset 0 1px 0 rgb(255 255 255 / 0.30)',
  },
  caido: {
    label: 'Sin comunicación', color: 'light-dark(oklch(0.587 0.17 25), #F04545)', ayuda: 'No responden o llevan horas sin confirmarse',
    bg: 'linear-gradient(180deg, light-dark(oklch(0.587 0.170 15), oklch(0.66 0.17 15)), light-dark(oklch(0.658 0.170 15), oklch(0.53 0.16 15)))',
    fg: 'light-dark(oklch(0.985 0.010 15), oklch(0.99 0.02 15))',
    sh: '0 0 20px light-dark(oklch(0.587 0.170 15 / 0.55), oklch(0.66 0.18 15 / 0.55)), inset 0 1px 0 rgb(var(--ov) / 0.28)',
  },
  noConfirmado: {
    label: 'No confirmado', color: '#F97F1C', ayuda: 'Llamada larga: posible buzón de voz',
    bg: 'linear-gradient(180deg, #FFA24D, #F2700F)', fg: '#2E1503',
    sh: '0 0 16px #F97F1C55, inset 0 1px 0 rgb(255 255 255 / 0.30)',
  },
  verificar: {
    label: 'Por verificar', color: '#8A96A8', ayuda: 'Aún sin confirmar',
    bg: 'linear-gradient(180deg, #A9B4C4, #7C889B)', fg: '#121821',
    sh: 'inset 0 1px 0 rgb(255 255 255 / 0.30)',
  },
}
// Amarillo: cuenta como operativo, pero se distingue del confirmado por SMS
const RESPONDE_LLAMADA: Estilo = {
  ...GRUPOS.operativo, color: '#E5C62E', bg: 'linear-gradient(180deg, #FBE45C, #E5C21F)', fg: '#332A02',
  sh: '0 0 14px #E5C62E55, inset 0 1px 0 rgb(255 255 255 / 0.35)',
}
const ORDEN: Grupo[] = ['operativo', 'sinSms', 'caido', 'noConfirmado', 'verificar']
const grupoDe = (e: EstadoPoste): Grupo =>
  e === 'SIN_COMUNICACION' ? 'caido' : e === 'NO_CONFIRMADO' ? 'noConfirmado' : e === 'VERIFICANDO' ? 'verificar' : e === 'VIVO_SIN_SMS' ? 'sinSms' : 'operativo'
const estiloDe = (e: EstadoPoste): Estilo => e === 'ACTIVO_SIN_SMS' ? RESPONDE_LLAMADA : GRUPOS[grupoDe(e)]
const NOMBRE: Record<EstadoPoste, string> = {
  ACTIVO: 'Operativo (por SMS)', ACTIVO_SIN_SMS: 'Responde llamada', SIN_COMUNICACION: 'Sin comunicación',
  NO_CONFIRMADO: 'No confirmado (posible buzón)', VERIFICANDO: 'Por verificar', VIVO_SIN_SMS: 'Vivo sin SMS',
}
const nombreDe = (p: PosteSos) => p.probable ? 'Sin comunicación (probable)' : NOMBRE[p.estado]
const resultadoLlamada = (ok: boolean, buzon: boolean) => !ok ? 'Sin respuesta' : buzon ? 'Posible buzón' : 'Responde'

function hace(min: number | null): string {
  if (min == null) return 'nunca'
  if (min < 1) return 'hace un momento'
  if (min < 60) return `hace ${min} min`
  if (min < 1440) return `hace ${Math.floor(min / 60)} h ${min % 60 ? `${min % 60} min` : ''}`.trim()
  return `hace ${Math.floor(min / 1440)} d`
}
// Versión corta para el cuadro ("12 min", "3 h", "2 d")
const corto = (min: number | null) => min == null ? '—' : min < 1 ? 'ahora' : min < 60 ? `${min} min` : min < 1440 ? `${Math.floor(min / 60)} h` : `${Math.floor(min / 1440)} d`
const fecha = (iso: string | null) => iso ? new Date(iso).toLocaleString('es-PE', { hour12: false }) : '—'

export function PostesSos() {
  const { user } = useAuth()
  const puedeEditar = user?.rol === 'admin' || user?.rol === 'ti'
  const [data, setData] = useState<ListadoPostes | null>(null)
  const [err, setErr] = useState('')
  const [filtro, setFiltro] = useState<Grupo | null>(null)
  const [abierto, setAbierto] = useState<number | 'nuevo' | null>(null)

  const cargar = useCallback(() => postesSosApi.listar().then(d => { setData(d); setErr('') }).catch(e => setErr(e.message)), [])
  useEffect(() => {
    cargar()
    const id = setInterval(cargar, 30_000)
    return () => clearInterval(id)
  }, [cargar])

  // Solo los habilitados, siempre en orden ascendente de número
  const enServicio = (data?.postes ?? []).filter(p => p.activo).sort((a, b) => a.numero - b.numero)
  const postes = enServicio.filter(p => !filtro || grupoDe(p.estado) === filtro)
  const r = data?.resumen
  const porSms = r?.activo ?? 0, porLlamada = r?.activoSinSms ?? 0
  const conteo: Record<Grupo, number> = {
    operativo: porSms + porLlamada, sinSms: r?.vivoSinSms ?? 0, caido: r?.sinComunicacion ?? 0, noConfirmado: r?.noConfirmado ?? 0, verificar: r?.verificando ?? 0,
  }
  const total = enServicio.length
  // "Vivo sin SMS" contesta: cuenta como operativo para atender emergencias, aunque su SMS haya que revisarlo
  const vivos = conteo.operativo + conteo.sinSms
  const pct = total ? Math.round(vivos / total * 100) : 0
  const card: React.CSSProperties = {
    boxSizing: 'border-box', borderRadius: 24, padding: '18px 26px',
    background: 'linear-gradient(180deg, rgb(var(--s1) / 0.92) 0%, rgb(var(--s0) / 0.92) 100%)',
    boxShadow: 'inset 0 1px 0 rgb(var(--ov) / 0.07), 0 14px 40px rgb(var(--shadow) / 0.32)',
  }

  return (
    <ScaledPage>
      <WallTopbar activo="Postes SOS" />
      <style>{`
        @keyframes blinkPoste { 0%,100% { opacity:1; } 50% { opacity:.55; } }
        .poste-chip { transition: transform .12s ease, filter .12s ease; }
        .poste-chip:hover { transform: scale(1.07); filter: brightness(1.12); z-index: 5; }
      `}</style>

      <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 16 }}>
        <div style={{ display: 'flex', alignItems: 'baseline', gap: 14 }}>
          <div style={{ fontSize: 28, fontWeight: 600, letterSpacing: '-0.015em' }}>Postes SOS</div>
          <div style={{ fontSize: 16, fontWeight: 500, color: 'var(--tx-dim)' }}>
            {total} postes en servicio · {vivos} operativos{conteo.sinSms ? ` (${conteo.sinSms} sin SMS)` : ''}
          </div>
        </div>
        {puedeEditar && (
          <button className="sigma-btn rounded-xl py-2 px-5 font-bold" onClick={() => setAbierto('nuevo')}>
            <PlusIcon className="w-4 h-4 inline-block align-[-3px]" /> Agregar poste
          </button>
        )}
      </div>

      {err && <div role="alert" className="bit-card bit-error">No se pudo cargar los postes: {err}</div>}

      <div style={{ display: 'grid', gridTemplateColumns: '1.8fr 1fr', gap: 18 }}>
        <div style={{ ...card, display: 'flex', alignItems: 'center', gap: 34 }}>
          <div style={{ transform: 'scale(1.15)', margin: 10 }}>
            <DonutChart ups={vivos} downs={conteo.caido} incActivos={conteo.noConfirmado} total={total} />
          </div>
          <div style={{ flex: 1, display: 'grid', gridTemplateColumns: 'repeat(5, 1fr)', gap: 12 }}>
            {ORDEN.map(id => {
              const g = GRUPOS[id], sel = filtro === id
              return (
                <button key={id} type="button" aria-pressed={sel} onClick={() => setFiltro(sel ? null : id)} title={g.ayuda} style={{
                  textAlign: 'left', cursor: 'pointer', border: 'none', fontFamily: 'inherit', color: 'var(--tx)', borderRadius: 16, padding: '12px 16px',
                  background: `color-mix(in srgb, ${g.color} ${sel ? 24 : 10}%, transparent)`,
                  boxShadow: `inset 0 0 0 ${sel ? 2 : 1}px color-mix(in srgb, ${g.color} ${sel ? 100 : 30}%, transparent)`,
                }}>
                  <div style={{ display: 'flex', alignItems: 'center', gap: 8, fontSize: 15, fontWeight: 600, color: 'var(--tx-muted)' }}>
                    <span aria-hidden style={{ width: 10, height: 10, borderRadius: '50%', background: g.color, boxShadow: `0 0 10px ${g.color}` }} />{g.label}
                  </div>
                  <div style={{ fontSize: 40, fontWeight: 300, lineHeight: 1.1, fontVariantNumeric: 'tabular-nums', color: g.color }}>{conteo[id]}</div>
                  <div className="bit-note" style={{ fontSize: 12.5 }}>
                    {id === 'operativo' ? `${porLlamada} responden llamada · ${porSms} por SMS` : g.ayuda}
                  </div>
                </button>
              )
            })}
          </div>
        </div>

        <div style={{ ...card, display: 'flex', flexDirection: 'column', justifyContent: 'center', gap: 8, background: 'linear-gradient(160deg, #72BF4438 0%, rgb(var(--s1) / 0.55) 100%)' }}>
          <div style={{ fontSize: 14, fontWeight: 600, letterSpacing: '0.08em', textTransform: 'uppercase', color: '#72BF44' }}>Postes operativos</div>
          <div style={{ fontSize: 64, fontWeight: 300, letterSpacing: '-0.035em', lineHeight: 1, fontVariantNumeric: 'tabular-nums', color: 'light-dark(oklch(0.50 0.14 140), #B6EA94)' }}>
            {pct}<span style={{ fontSize: 32 }}>%</span>
          </div>
          <div style={{ height: 9, borderRadius: 999, background: 'rgb(var(--ov) / 0.07)', overflow: 'hidden' }}>
            <div style={{ width: `${pct}%`, height: '100%', borderRadius: 999, background: 'linear-gradient(90deg, #0DB14B, #72BF44)' }} />
          </div>
          <div style={{ fontSize: 15, fontWeight: 500, color: 'var(--tx-dim)' }}>{vivos} de {total} postes contestan{conteo.sinSms ? ` · ${conteo.sinSms} sin SMS` : ''}</div>
        </div>
      </div>

      <div style={{ ...card, padding: '16px 22px 22px' }}>
        <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 16, marginBottom: 14 }}>
          <div style={{ fontSize: 24, fontWeight: 600, letterSpacing: '-0.01em' }}>
            {filtro ? `${GRUPOS[filtro].label} · ${postes.length}` : 'Postes en campo'}
          </div>
          <div style={{ display: 'flex', alignItems: 'center', gap: 20, fontSize: 15, fontWeight: 500, color: 'var(--tx-muted)' }}>
            <span><PhoneIcon className="w-4 h-4 inline-block align-[-3px]" /> responde llamada</span>
            <span><ExclamationTriangleIcon className="w-4 h-4 inline-block align-[-3px]" /> posible buzón</span>
            <span><ChatBubbleLeftIcon className="w-4 h-4 inline-block align-[-3px]" /> confirmado por SMS</span>
            <span><SignalSlashIcon className="w-4 h-4 inline-block align-[-3px]" /> vivo sin SMS</span>
            {filtro && <button className="bit-chip" onClick={() => setFiltro(null)}>Quitar filtro</button>}
          </div>
        </div>

        {!data && !err && <div className="bit-note py-6 text-center">Cargando…</div>}
        {data && postes.length === 0 && <div className="bit-note py-6 text-center">Sin postes con ese criterio</div>}

        <div style={{ display: 'grid', gridTemplateColumns: `repeat(${Math.max(8, Math.ceil(total / 3))}, minmax(0, 1fr))`, gap: 10 }}>
          {postes.map(p => <Tarjeta key={p.numero} p={p} onClick={() => setAbierto(p.numero)} />)}
        </div>
      </div>

      {abierto != null && (
        <DialogoPoste numero={abierto} puedeEditar={puedeEditar} onClose={() => setAbierto(null)} onGuardado={() => { setAbierto(null); cargar() }} />
      )}
    </ScaledPage>
  )
}

function Tarjeta({ p, onClick }: { p: PosteSos; onClick: () => void }) {
  const id = grupoDe(p.estado), g = estiloDe(p.estado)
  const porLlamada = p.estado === 'ACTIVO_SIN_SMS'
  const Icono = id === 'caido' ? PhoneXMarkIcon : id === 'noConfirmado' ? ExclamationTriangleIcon : id === 'verificar' ? QuestionMarkCircleIcon
    : id === 'sinSms' ? SignalSlashIcon : porLlamada ? PhoneIcon : ChatBubbleLeftIcon
  // En "vivo sin SMS" se muestra cuánto lleva sin SMS (lo que hay que resolver)
  const nota = id === 'verificar' ? (p.sinTelefono ? 'sin tel.' : 'pendiente') : id === 'sinSms' ? (p.minSinSms == null ? 'nunca SMS' : corto(p.minSinSms))
    : corto(p.estado === 'ACTIVO' ? p.minSinSms : p.minDesdeLlamada)
  const texto = porLlamada || id === 'noConfirmado' || id === 'sinSms' || p.probable ? nombreDe(p) : null
  const detalle = [
    `Poste ${p.numero}: ${nombreDe(p)}`,
    p.llamadaFecha ? `Llamada ${hace(p.minDesdeLlamada)}: ${p.llamadaOk ? 'contestó' : 'sin respuesta'} (${p.llamadaDuracionSeg ?? 0} s)` : p.sinTelefono ? 'Sin teléfono: no se puede llamar' : 'Sin llamadas',
    `Último SMS: ${hace(p.minSinSms)}`,
    `Batería ${p.bateria != null ? p.bateria.toFixed(1) + ' V' : '—'} · señal ${p.senal ?? '—'}`,
    p.perfil ? `Contesta normalmente ${p.perfil === 'rapido' ? 'en 5–7 s' : 'en 8–9 s (como el buzón)'}` : '',
  ].filter(Boolean).join('\n')
  return (
    <button type="button" onClick={onClick} title={detalle} aria-label={detalle.replace(/\n/g, '. ')} className="poste-chip" style={{
      cursor: 'pointer', fontFamily: 'inherit', border: 'none', borderRadius: 12, padding: '10px 4px 8px', minWidth: 0,
      display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 5, background: g.bg, color: g.fg, boxShadow: g.sh,
      animation: id === 'caido' ? 'blinkPoste 2s ease-in-out infinite' : undefined,
    }}>
      <span style={{ fontSize: 30, fontWeight: 700, lineHeight: 1, fontVariantNumeric: 'tabular-nums' }}>{p.numero}</span>
      <span style={{ display: 'flex', alignItems: 'center', gap: 4, fontSize: 11.5, fontWeight: 600, whiteSpace: 'nowrap', opacity: 0.85 }}>
        <Icono aria-hidden className="w-3.5 h-3.5" />{nota}
      </span>
      {texto && <span style={{ fontSize: 10.5, fontWeight: 700, lineHeight: 1.2, textAlign: 'center' }}>{texto}</span>}
    </button>
  )
}

function DialogoPoste({ numero, puedeEditar, onClose, onGuardado }: {
  numero: number | 'nuevo'; puedeEditar: boolean; onClose: () => void; onGuardado: () => void
}) {
  const nuevo = numero === 'nuevo'
  const [det, setDet] = useState<DetallePoste | null>(null)
  const [num, setNum] = useState('')
  const [tel, setTel] = useState('')
  const [llamar, setLlamar] = useState('')
  const [activo, setActivo] = useState(true)
  const [err, setErr] = useState('')
  const [guardando, setGuardando] = useState(false)

  useEffect(() => {
    if (nuevo) return
    postesSosApi.detalle(numero).then(d => {
      setDet(d); setTel(d.poste.telefonoSms ?? ''); setLlamar(d.poste.numeroLlamada ?? ''); setActivo(d.poste.activo)
    }).catch(e => setErr(e.message))
  }, [numero, nuevo])
  useEffect(() => {
    const tecla = (e: KeyboardEvent) => { if (e.key === 'Escape') onClose() }
    document.addEventListener('keydown', tecla)
    return () => document.removeEventListener('keydown', tecla)
  }, [onClose])

  const guardar = async () => {
    const cuerpo = { telefonoSms: tel.trim() || null, numeroLlamada: llamar.trim() || null, activo }
    setGuardando(true)
    try {
      if (nuevo) {
        if (!/^\d{1,4}$/.test(num) || +num < 1) { setErr('Escribe el número de poste (1 a 9999)'); return }
        await postesSosApi.crear({ ...cuerpo, numero: +num })
      } else await postesSosApi.editar(numero, cuerpo)
      onGuardado()
    } catch (e) { setErr((e as Error).message) } finally { setGuardando(false) }
  }

  const p = det?.poste
  return (
    <EnVentana>
    <div role="dialog" aria-modal="true" aria-label={nuevo ? 'Agregar poste' : `Poste ${numero}`}
      style={{ position: 'fixed', inset: 0, zIndex: 60, background: 'rgb(0 0 0 / 0.6)', display: 'flex', justifyContent: 'center', padding: 20, overflowY: 'auto' }}>
      <form className="bit-card w-full max-w-2xl" style={{ background: 'var(--panel-b)', margin: 'auto' }} onSubmit={ev => { ev.preventDefault(); if (puedeEditar) guardar() }}>
        <h2 className="bit-title mb-3">{nuevo ? 'Agregar poste' : `Poste ${numero}`}
          {p && <span className="bit-tag ml-3" style={{ color: p.activo ? estiloDe(p.estado).color : undefined }}>{p.activo ? nombreDe(p) : 'Deshabilitado'}</span>}
        </h2>

        {nuevo && <Campo label="Número de poste (el de “Poste: NN” en el SMS)"><input className="bit-input w-full" inputMode="numeric" maxLength={4} value={num} onChange={x => { setNum(x.target.value); setErr('') }} /></Campo>}

        {p && (
          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '10px 18px', marginBottom: 14 }}>
            <Dato t="Último SMS" v={`${fecha(p.ultimoSms)} (${hace(p.minSinSms)})`} />
            <Dato t="Señal · batería" v={`${p.senal ?? '—'} · ${p.bateria != null ? p.bateria.toFixed(1) + ' V' : '—'}`} />
            <Dato t="Última llamada" v={p.llamadaFecha ? `${fecha(p.llamadaFecha)} — ${p.llamadaOk ? 'contestó' : 'sin respuesta'} (${p.llamadaDuracionSeg ?? 0} s)` : 'Nunca'} />
            <Dato t="Fallos seguidos" v={String(p.llamadaIntentos)} />
          </div>
        )}
        {det?.ultimoSmsTexto && (
          <Campo label="Texto del último SMS" ancho>
            <pre className="bit-note" style={{ whiteSpace: 'pre-wrap', margin: 0, padding: 10, borderRadius: 10, background: 'rgb(var(--ov) / 0.05)' }}>{det.ultimoSmsTexto}</pre>
          </Campo>
        )}

        {puedeEditar && (
          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12, marginTop: 12 }}>
            <Campo label="Teléfono del módulo (remitente del SMS)"><input className="bit-input w-full" maxLength={20} value={tel} onChange={x => { setTel(x.target.value); setErr('') }} /></Campo>
            <Campo label="Número a llamar (opcional)"><input className="bit-input w-full" maxLength={20} value={llamar} onChange={x => { setLlamar(x.target.value); setErr('') }} placeholder="Si se deja vacío, se llama al remitente" /></Campo>
            <label className="bit-note flex items-center gap-2 cursor-pointer" style={{ gridColumn: '1 / -1' }}>
              <input type="checkbox" className="accent-brand w-4 h-4" checked={activo} onChange={x => setActivo(x.target.checked)} /> Poste en servicio (si lo desmarcas no se le llama ni se muestra; se habilita en Admin → Configuración → Postes SOS)
            </label>
          </div>
        )}

        {det && det.llamadas.length > 0 && (
          <div style={{ marginTop: 14 }}>
            <div className="bit-label">Últimas llamadas</div>
            <div style={{ maxHeight: 150, overflowY: 'auto' }}>
              {det.llamadas.map((l, i) => (
                <div key={i} className="bit-note" style={{ display: 'grid', gridTemplateColumns: '1fr 90px 120px', gap: 8, padding: '3px 0', borderBottom: '1px solid var(--line)' }}>
                  <span>{fecha(l.fecha)}</span><span>{l.duracionSeg} s</span><span>{resultadoLlamada(l.ok, l.posibleBuzon)}</span>
                </div>
              ))}
            </div>
          </div>
        )}

        {err && <div role="alert" className="bit-error mt-3">{err}</div>}
        <div className="flex justify-end gap-2 mt-4">
          <button type="button" className="bit-btn-sec" onClick={onClose}>{puedeEditar ? 'Cancelar' : 'Cerrar'}</button>
          {puedeEditar && <button type="submit" disabled={guardando} className="sigma-btn rounded-xl py-2 px-6 font-bold tracking-[0.15em] disabled:opacity-60">{guardando ? 'GUARDANDO…' : 'GUARDAR'}</button>}
        </div>
      </form>
    </div>
    </EnVentana>
  )
}

const Dato = ({ t, v }: { t: string; v: string }) => (
  <div><div className="bit-label" style={{ marginBottom: 2 }}>{t}</div><div style={{ fontSize: 15, color: 'var(--tx)' }}>{v}</div></div>
)
