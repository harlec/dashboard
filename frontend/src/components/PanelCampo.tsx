import { ChatBubbleLeftIcon, EnvelopeIcon, PhoneIcon, SignalSlashIcon } from '@heroicons/react/24/outline'
import type { CSSProperties } from 'react'

// Panel de un grupo de puntos de campo con la distribución del mockup "Postes SOS en campo": título con leyenda,
// cuatro tarjetas de resumen y una grilla de cuadritos (número + icono + último contacto) con los colores de vías.
// Lo usan "Comunicaciones de campo" y, más adelante, el Muro NOC.

const VERDE = '#72BF44', MUSGO = '#0DB14B', NARANJA = '#F99B1C'
export type EstadoCuadro = 'up' | 'degraded' | 'down' | 'pending' | 'na'
interface Estilo { bg: string; fg: string; sh: string; borde?: boolean }
// Mismos colores que los cuadritos de "Equipos en campo" del Muro NOC (NocMuro.tsx)
export const ESTILO: Record<EstadoCuadro, Estilo> = {
  up: { bg: `linear-gradient(180deg, ${VERDE}, ${MUSGO})`, fg: 'light-dark(oklch(0.942 0.045 147), #0B2E12)', sh: `0 0 14px ${VERDE}59, inset 0 1px 0 rgb(var(--ov) / 0.30)` },
  degraded: { bg: `linear-gradient(180deg, light-dark(oklch(0.485 0.139 75), #FCC067), ${NARANJA})`, fg: 'light-dark(oklch(0.938 0.039 67), #3A2205)', sh: `0 0 18px ${NARANJA}6B, inset 0 1px 0 rgb(var(--ov) / 0.35)` },
  down: {
    bg: 'linear-gradient(180deg, light-dark(oklch(0.587 0.170 15), oklch(0.66 0.17 15)), light-dark(oklch(0.658 0.170 15), oklch(0.53 0.16 15)))',
    fg: 'light-dark(oklch(0.200 0.020 15), oklch(0.99 0.02 15))', sh: '0 0 20px light-dark(oklch(0.587 0.170 15 / 0.55), oklch(0.66 0.18 15 / 0.55)), inset 0 1px 0 rgb(var(--ov) / 0.28)',
  },
  pending: { bg: 'linear-gradient(180deg, #A9B4C4, #7C889B)', fg: '#121821', sh: 'inset 0 1px 0 rgb(255 255 255 / 0.30)' },
  // Sin fuente de monitoreo o sin datos: como "no instalado" de vías, borde punteado
  na: { bg: 'transparent', fg: 'light-dark(oklch(0.55 0.012 265), oklch(0.62 0.012 265))', sh: 'none', borde: true },
}
export const COLOR_ESTADO: Record<EstadoCuadro, string> = { up: VERDE, degraded: NARANJA, down: 'light-dark(oklch(0.587 0.17 25), #F04545)', pending: '#8A96A8', na: 'var(--tx-dim)' }

export interface Cuadro {
  clave: string; etiqueta: string; estado: EstadoCuadro
  icono?: 'sms' | 'llamada' | 'correo' | 'sinSms' | null; nota?: string; titulo: string; onClick?: () => void
}
export interface TarjetaResumen { label: string; valor: number | string; estado: EstadoCuadro }

const ICONO = { sms: ChatBubbleLeftIcon, llamada: PhoneIcon, correo: EnvelopeIcon, sinSms: SignalSlashIcon }

export function PanelCampo({ titulo, subtitulo, leyenda, resumen, cuadros, columnas = 13, aviso, style }: {
  titulo: string; subtitulo?: string; leyenda?: string; resumen: TarjetaResumen[]; cuadros: Cuadro[]
  columnas?: number; aviso?: string | null; style?: CSSProperties
}) {
  return (
    <section style={{
      boxSizing: 'border-box', borderRadius: 22, padding: '16px 20px', display: 'flex', flexDirection: 'column', gap: 12, minHeight: 0,
      background: 'linear-gradient(180deg, rgb(var(--s1) / 0.92) 0%, rgb(var(--s0) / 0.92) 100%)',
      boxShadow: 'inset 0 1px 0 rgb(var(--ov) / 0.07), 0 14px 40px rgb(var(--shadow) / 0.32)', ...style,
    }}>
      <header style={{ display: 'flex', alignItems: 'baseline', justifyContent: 'space-between', gap: 12 }}>
        <div style={{ display: 'flex', alignItems: 'baseline', gap: 12, minWidth: 0 }}>
          <h2 style={{ margin: 0, fontSize: 18, fontWeight: 700, letterSpacing: '0.14em', textTransform: 'uppercase', color: 'light-dark(oklch(0.45 0.11 175), oklch(0.85 0.11 175))' }}>{titulo}</h2>
          {subtitulo && <span style={{ fontSize: 14, fontWeight: 500, color: 'var(--tx-dim)' }}>{subtitulo}</span>}
        </div>
        {leyenda && <span className="inv-mono" style={{ fontSize: 13, color: 'var(--tx-muted)', whiteSpace: 'nowrap' }}>{leyenda}</span>}
      </header>

      <div style={{ display: 'grid', gridTemplateColumns: `repeat(${resumen.length}, 1fr)`, gap: 10 }}>
        {resumen.map(t => (
          <div key={t.label} style={{
            borderRadius: 12, padding: '7px 12px',
            background: `color-mix(in srgb, ${COLOR_ESTADO[t.estado]} 10%, transparent)`,
            boxShadow: `inset 0 0 0 1px color-mix(in srgb, ${COLOR_ESTADO[t.estado]} 32%, transparent)`,
          }}>
            <div style={{ fontSize: 13, fontWeight: 500, color: 'var(--tx-muted)' }}>{t.label}</div>
            <div style={{ fontSize: 26, fontWeight: 300, lineHeight: 1.1, fontVariantNumeric: 'tabular-nums', color: COLOR_ESTADO[t.estado] }}>{t.valor}</div>
          </div>
        ))}
      </div>

      {aviso && <div style={{ fontSize: 13.5, color: 'oklch(var(--c-warn))' }}>{aviso}</div>}

      <div style={{ display: 'grid', gridTemplateColumns: `repeat(${columnas}, minmax(0, 1fr))`, gap: 7 }}>
        {cuadros.map(c => {
          const e = ESTILO[c.estado]
          const Icono = c.icono ? ICONO[c.icono] : null
          const largo = c.etiqueta.length > 3
          return (
            <button key={c.clave} type="button" title={c.titulo} aria-label={c.titulo.replace(/\n/g, '. ')} onClick={c.onClick}
              className="poste-chip" style={{
                height: 64, minWidth: 0, borderRadius: 10, border: 'none', fontFamily: 'inherit', cursor: c.onClick ? 'pointer' : 'default',
                display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'center', gap: 3, padding: '0 2px',
                background: e.bg, color: e.fg, boxShadow: e.borde ? 'inset 0 0 0 1px rgb(var(--s3))' : e.sh,
                outline: e.borde ? '1px dashed rgb(var(--s3))' : undefined, outlineOffset: -3,
                animation: c.estado === 'down' ? 'blinkPoste 2s ease-in-out infinite' : undefined,
              }}>
              <span style={{ fontSize: largo ? 15 : 22, fontWeight: 700, lineHeight: 1, fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }}>{c.etiqueta}</span>
              {(Icono || c.nota) && (
                <span style={{ display: 'flex', alignItems: 'center', gap: 3, fontSize: 11, fontWeight: 600, opacity: 0.85, whiteSpace: 'nowrap' }}>
                  {Icono && <Icono aria-hidden style={{ width: 12, height: 12 }} />}{c.nota}
                </span>
              )}
            </button>
          )
        })}
      </div>
    </section>
  )
}
