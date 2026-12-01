import { ChevronDownIcon } from '@heroicons/react/24/outline'
import { useEffect, useRef, useState, type CSSProperties } from 'react'
import { Link } from 'react-router-dom'
import { esGrupo, type NavEntrada, type NavGrupo, type NavLink } from './navLinks'

const item = (activo: boolean): CSSProperties => ({
  display: 'flex', alignItems: 'center', gap: 10, whiteSpace: 'nowrap', padding: '9px 14px', borderRadius: 8,
  textDecoration: 'none', fontSize: 15, fontWeight: 500,
  color: activo ? 'var(--tx)' : 'light-dark(oklch(0.370 0.012 265), oklch(0.80 0.006 265))',
  background: activo ? 'rgb(var(--ov) / 0.08)' : 'transparent',
})

const panel: CSSProperties = {
  position: 'absolute', zIndex: 50, minWidth: 220, borderRadius: 12, padding: 6,
  background: 'rgb(var(--s0) / 0.98)', boxShadow: 'inset 0 1px 0 rgb(var(--ov) / 0.07), 0 14px 40px rgb(var(--shadow) / 0.45)',
  display: 'flex', flexDirection: 'column', gap: 2,
}
export { panel as panelMenu }

function Enlace({ l, activo, onElegir }: { l: NavLink; activo: boolean; onElegir: () => void }) {
  return (
    <Link to={l.to} onClick={onElegir} style={item(activo)}>
      <l.Icon style={{ width: 18, height: 18, flex: '0 0 auto' }} />{l.label}
    </Link>
  )
}

// Contenido de los menús desplegables "hamburguesa": los grupos van como secciones.
export function NavLista({ menu, activo, onElegir }: { menu: NavEntrada[]; activo?: string; onElegir: () => void }) {
  return (
    <>
      {menu.map(e => esGrupo(e) ? (
        <div key={e.label} style={{ display: 'flex', flexDirection: 'column', gap: 2 }}>
          <div style={{ padding: '8px 14px 2px', fontSize: 11, fontWeight: 700, letterSpacing: '0.1em', textTransform: 'uppercase', color: 'var(--tx-dim)' }}>{e.label}</div>
          {e.hijos.map(l => <Enlace key={l.to} l={l} activo={l.label === activo} onElegir={onElegir} />)}
        </div>
      ) : <Enlace key={e.to} l={e} activo={e.label === activo} onElegir={onElegir} />)}
    </>
  )
}

const pestana = (activo: boolean): CSSProperties => ({
  display: 'flex', alignItems: 'center', gap: 6, padding: '8px 15px', borderRadius: 11, border: 'none', cursor: 'pointer',
  fontFamily: 'inherit', fontSize: 16, fontWeight: activo ? 600 : 500, letterSpacing: '0.01em',
  textDecoration: 'none', whiteSpace: 'nowrap',
  color: activo ? 'var(--tx)' : 'var(--tx-muted)',
  background: activo ? 'light-dark(oklch(0.916 0.032 210 / 0.75), oklch(0.34 0.045 210 / 0.75))' : 'transparent',
  boxShadow: activo ? 'inset 0 0 0 1px light-dark(oklch(0.565 0.099 200 / 0.35), oklch(0.70 0.09 200 / 0.35))' : 'none',
})

function Desplegable({ grupo, activo }: { grupo: NavGrupo; activo: string }) {
  const [abierto, setAbierto] = useState(false)
  const ref = useRef<HTMLDivElement>(null)

  useEffect(() => {
    if (!abierto) return
    const fuera = (e: MouseEvent) => { if (!ref.current?.contains(e.target as Node)) setAbierto(false) }
    const tecla = (e: KeyboardEvent) => { if (e.key === 'Escape') setAbierto(false) }
    document.addEventListener('mousedown', fuera)
    document.addEventListener('keydown', tecla)
    return () => { document.removeEventListener('mousedown', fuera); document.removeEventListener('keydown', tecla) }
  }, [abierto])

  return (
    <div ref={ref} style={{ position: 'relative' }}>
      <button type="button" aria-haspopup="true" aria-expanded={abierto} onClick={() => setAbierto(v => !v)}
        style={pestana(grupo.hijos.some(h => h.label === activo))}>
        {grupo.label}
        <ChevronDownIcon style={{ width: 14, height: 14, transform: abierto ? 'rotate(180deg)' : undefined }} />
      </button>
      {abierto && (
        <div style={{ ...panel, left: 0, top: 'calc(100% + 8px)' }}>
          {grupo.hijos.map(l => <Enlace key={l.to} l={l} activo={l.label === activo} onElegir={() => setAbierto(false)} />)}
        </div>
      )}
    </div>
  )
}

// Pestañas de la barra superior; cada grupo abre su desplegable.
export function NavBarra({ menu, activo }: { menu: NavEntrada[]; activo: string }) {
  return (
    <div style={{ display: 'flex', alignItems: 'center', gap: 4, marginLeft: 10 }}>
      {menu.map(e => esGrupo(e)
        ? <Desplegable key={e.label} grupo={e} activo={activo} />
        : <Link key={e.to} to={e.to} style={pestana(e.label === activo)}>{e.label}</Link>)}
    </div>
  )
}
