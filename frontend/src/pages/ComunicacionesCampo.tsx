import { useCallback, useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { comunicacionesCampo, type ComunicacionesCampo as Datos, type EstadoSos, type InventarioPunto } from '../api/campo'
import { COLOR_ESTADO, PanelCampo, type Cuadro, type EstadoCuadro } from '../components/PanelCampo'
import { ScaledPage } from '../components/ScaledStage'
import { WallTopbar } from '../components/WallTopbar'

// Comunicaciones de campo: postes SOS, sus cámaras, postes de monitoreo y puentes, con la distribución del panel
// "Postes SOS en campo" del mockup del muro. Monitoreo y puentes aún no tienen fuente: sus cuadros quedan punteados
// ("sin monitoreo") hasta conectar la aplicación de Gmail; las cámaras SOS usan el correo de cada cámara.

const corto = (min: number | null | undefined) =>
  min == null ? '—' : min < 1 ? 'ahora' : min < 60 ? `${min}m` : min < 1440 ? `${Math.floor(min / 60)}h` : `${Math.floor(min / 1440)}d`
const fechaCorta = (iso: string | null) => iso ? new Date(iso).toLocaleDateString('es-PE', { day: '2-digit', month: '2-digit', year: 'numeric' }) : '—'

const ESTADO_SOS: Record<EstadoSos, EstadoCuadro> = {
  ACTIVO: 'up', ACTIVO_SIN_SMS: 'up', VIVO_SIN_SMS: 'degraded', NO_CONFIRMADO: 'degraded', SIN_COMUNICACION: 'down', VERIFICANDO: 'pending',
}
const TEXTO_SOS: Record<EstadoSos, string> = {
  ACTIVO: 'Operativo (por SMS)', ACTIVO_SIN_SMS: 'Responde llamada', VIVO_SIN_SMS: 'Vivo sin SMS', NO_CONFIRMADO: 'No confirmado (posible buzón)',
  SIN_COMUNICACION: 'Sin comunicación', VERIFICANDO: 'Por verificar',
}

// Lo que dice el inventario del punto, para el tooltip
function detalleInventario(i: InventarioPunto | null): string[] {
  if (!i) return ['No figura en el inventario']
  const eq = (e: InventarioPunto['router'], nombre: string) =>
    e ? `${nombre}: ${e.codigo}${e.marca ? ` · ${e.marca}` : ''}${e.linea ? ` · chip ${e.linea}${e.operador ? ` ${e.operador}` : ''}` : ''}` : null
  return [`${i.codigo}${i.zona ? ` · ${i.zona}` : ''}`, eq(i.modulo, 'Módulo CAPE'), eq(i.router, 'Router')].filter((x): x is string => !!x)
}

export function ComunicacionesCampo() {
  const navigate = useNavigate()
  const [d, setD] = useState<Datos | null>(null)
  const [err, setErr] = useState('')
  const cargar = useCallback(() => comunicacionesCampo().then(x => { setD(x); setErr('') }).catch(e => setErr(e.message)), [])
  useEffect(() => {
    cargar()
    const id = setInterval(cargar, 30_000)
    return () => clearInterval(id)
  }, [cargar])

  const alInventario = (i: InventarioPunto | null) => i ? () => navigate(`/inventario/activos?q=${encodeURIComponent(i.codigo)}&estado=todos`) : undefined
  const contar = (estados: EstadoCuadro[], e: EstadoCuadro) => estados.filter(x => x === e).length

  // ── Postes SOS ──
  const sos: Cuadro[] = (d?.sos ?? []).map(p => {
    const estado = ESTADO_SOS[p.estado]
    const porSms = p.estado === 'ACTIVO'
    return {
      clave: `s${p.numero}`, etiqueta: p.etiqueta, estado,
      icono: p.estado === 'VIVO_SIN_SMS' ? 'sinSms' : porSms ? 'sms' : 'llamada',
      nota: corto(p.minSinSms),
      titulo: [`Poste SOS ${p.etiqueta}: ${TEXTO_SOS[p.estado]}${p.probable ? ' (probable)' : ''}`,
        `Último SMS: ${p.minSinSms == null ? 'nunca' : `hace ${corto(p.minSinSms)}`}`,
        p.llamadaOk != null ? `Última llamada: ${p.llamadaOk ? `contestó en ${p.llamadaDuracionSeg ?? 0} s` : 'sin respuesta'}` : '',
        p.bateria != null ? `Batería ${p.bateria} V · señal ${p.senal ?? '—'}` : '',
        ...detalleInventario(p.inventario)].filter(Boolean).join('\n'),
      onClick: () => navigate('/postes-sos'),
    }
  })
  const eSos = sos.map(c => c.estado)

  // ── Cámaras de los postes SOS ──
  const camaras: Cuadro[] = (d?.camaras ?? []).map(c => ({
    clave: `c${c.numero}`, etiqueta: c.etiqueta,
    estado: c.estado === 'operativo' ? 'up' : c.estado === 'caido' ? 'down' : 'na',
    icono: 'correo', nota: corto(c.minSinCorreo),
    titulo: [`Cámara del poste SOS ${c.etiqueta}: ${c.estado === 'operativo' ? 'operativa' : c.estado === 'caido' ? 'sin correo reciente' : 'sin datos'}`,
      `Último correo: ${c.minSinCorreo == null ? 'nunca' : `hace ${corto(c.minSinCorreo)}`}`, ...detalleInventario(c.inventario)].join('\n'),
    onClick: alInventario(c.inventario),
  }))
  const eCam = camaras.map(c => c.estado)
  const camarasSinDatos = camaras.length > 0 && camaras.every(c => c.estado === 'na')

  // ── Postes de monitoreo y puentes (sin fuente todavía) ──
  const puntos = (lista: Datos['monitoreo'], prefijo: string, nombre: (e: string) => string): Cuadro[] => lista.map(p => ({
    clave: `${prefijo}${p.etiqueta}`, etiqueta: p.etiqueta, estado: 'na', nota: 'sin dato',
    titulo: [`${nombre(p.etiqueta)}: sin monitoreo todavía`, ...detalleInventario(p.inventario)].join('\n'),
    onClick: alInventario(p.inventario),
  }))
  const monitoreo = puntos(d?.monitoreo ?? [], 'm', e => `Poste de monitoreo ${e}`)
  const puentes = puntos(d?.puentes ?? [], 'p', e => `Puente ${e}`)

  // ── Banda superior ──
  const vivosSos = contar(eSos, 'up') + (d?.sos ?? []).filter(p => p.estado === 'VIVO_SIN_SMS').length
  const kpis: { label: string; valor: string; detalle: string; estado: EstadoCuadro; pct: number | null }[] = [
    { label: 'Postes SOS', valor: `${vivosSos}`, detalle: `de ${sos.length} · ${sos.length ? Math.round(vivosSos / sos.length * 100) : 0}% contestan`, estado: contar(eSos, 'down') ? 'down' : 'up', pct: sos.length ? vivosSos / sos.length : null },
    { label: 'Cámaras SOS', valor: camarasSinDatos ? '—' : `${contar(eCam, 'up')}`, detalle: camarasSinDatos ? `sin correos desde ${fechaCorta(d?.ultimoCorreoCamaras ?? null)}` : `de ${camaras.length} en línea`, estado: camarasSinDatos ? 'na' : contar(eCam, 'down') ? 'down' : 'up', pct: camarasSinDatos || !camaras.length ? null : contar(eCam, 'up') / camaras.length },
    { label: 'Postes de monitoreo', valor: `${monitoreo.length}`, detalle: 'en inventario · monitoreo pendiente', estado: 'na', pct: null },
    { label: 'Puentes', valor: `${puentes.length}`, detalle: 'en inventario · monitoreo pendiente', estado: 'na', pct: null },
  ]

  return (
    <ScaledPage>
      <WallTopbar activo="Comunicaciones de campo" />
      <style>{`
        @keyframes blinkPoste { 0%,100% { opacity:1; } 50% { opacity:.55; } }
        .poste-chip { transition: transform .12s ease, filter .12s ease; }
        .poste-chip:hover { transform: scale(1.07); filter: brightness(1.12); z-index: 5; }
      `}</style>

      {err && <div role="alert" className="bit-card bit-error">No se pudo cargar: {err}</div>}

      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(4, 1fr)', gap: 18 }}>
        {kpis.map(k => (
          <div key={k.label} style={{
            boxSizing: 'border-box', borderRadius: 20, padding: '14px 22px', display: 'flex', flexDirection: 'column', gap: 6,
            background: `linear-gradient(160deg, color-mix(in srgb, ${COLOR_ESTADO[k.estado]} 22%, transparent) 0%, rgb(var(--s1) / 0.55) 100%)`,
            boxShadow: 'inset 0 1px 0 rgb(var(--ov) / 0.09), 0 12px 34px rgb(var(--shadow) / 0.30)',
          }}>
            <div style={{ fontSize: 15, fontWeight: 600, letterSpacing: '0.1em', textTransform: 'uppercase', color: COLOR_ESTADO[k.estado] }}>{k.label}</div>
            <div style={{ display: 'flex', alignItems: 'baseline', gap: 10 }}>
              <span style={{ fontSize: 40, fontWeight: 300, lineHeight: 1, fontVariantNumeric: 'tabular-nums', color: 'var(--tx)' }}>{k.valor}</span>
              <span style={{ fontSize: 15, color: 'var(--tx-muted)' }}>{k.detalle}</span>
            </div>
            <div style={{ height: 6, borderRadius: 999, background: 'rgb(var(--ov) / 0.08)', overflow: 'hidden' }}>
              {k.pct != null && <div style={{ width: `${Math.round(k.pct * 100)}%`, height: '100%', borderRadius: 999, background: COLOR_ESTADO[k.estado] }} />}
            </div>
          </div>
        ))}
      </div>

      <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 18, alignItems: 'start' }}>
        <PanelCampo titulo="Postes SOS en campo" subtitulo="módulo CAPE" leyenda="☎ llamada · ✉ SMS · último contacto"
          resumen={[
            { label: 'Operativos', valor: contar(eSos, 'up'), estado: 'up' },
            { label: 'Sin comunicación', valor: contar(eSos, 'down'), estado: 'down' },
            { label: 'No confirmado / sin SMS', valor: contar(eSos, 'degraded'), estado: 'degraded' },
            { label: 'Por verificar', valor: contar(eSos, 'pending'), estado: 'pending' },
          ]} cuadros={sos} />

        <PanelCampo titulo="Cámaras de postes SOS" subtitulo="correo de cada cámara" leyenda="✉ correo · último contacto"
          aviso={camarasSinDatos ? `Las cámaras no envían correos desde el ${fechaCorta(d?.ultimoCorreoCamaras ?? null)}: revisar el envío de las cámaras o la cuenta de correo.` : null}
          resumen={[
            { label: 'En línea', valor: contar(eCam, 'up'), estado: 'up' },
            { label: 'Sin correo reciente', valor: contar(eCam, 'down'), estado: 'down' },
            { label: 'Sin datos', valor: contar(eCam, 'na'), estado: 'na' },
            { label: 'Total', valor: camaras.length, estado: 'pending' },
          ]} cuadros={camaras} />

        <PanelCampo titulo="Postes de monitoreo" subtitulo="router 4G y cámara" leyenda="último contacto"
          aviso="Fuente pendiente: se conectará a la aplicación de Gmail. Mientras tanto se muestran los puntos del inventario."
          resumen={[
            { label: 'Operativos', valor: '—', estado: 'up' },
            { label: 'Sin comunicación', valor: '—', estado: 'down' },
            { label: 'Degradados', valor: '—', estado: 'degraded' },
            { label: 'Sin monitoreo', valor: monitoreo.length, estado: 'na' },
          ]} cuadros={monitoreo} />

        <PanelCampo titulo="Cámaras de puentes" subtitulo="router 4G y cámara" leyenda="último contacto"
          aviso="Fuente pendiente: se conectará a la aplicación de Gmail. Mientras tanto se muestran los puntos del inventario."
          resumen={[
            { label: 'Operativos', valor: '—', estado: 'up' },
            { label: 'Sin comunicación', valor: '—', estado: 'down' },
            { label: 'Degradados', valor: '—', estado: 'degraded' },
            { label: 'Sin monitoreo', valor: puentes.length, estado: 'na' },
          ]} cuadros={puentes} />
      </div>
    </ScaledPage>
  )
}
