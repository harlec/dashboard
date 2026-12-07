import { ChevronLeftIcon, ChevronRightIcon, ChevronUpDownIcon } from '@heroicons/react/24/outline'
import { useEffect, useId, useRef, useState, type ReactNode } from 'react'

import { EnVentana } from '../../components/EnVentana'

// Piezas compartidas por las pantallas de Inventario (reutilizan los estilos bit-* de la Bitácora)

export function Campo({ label, children, ancho }: { label: string; children: ReactNode; ancho?: boolean }) {
  return (
    <label style={{ display: 'block', minWidth: 0, gridColumn: ancho ? '1 / -1' : undefined }}>
      <span className="bit-label">{label}</span>
      {children}
    </label>
  )
}

// Lista desplegable con búsqueda (tipo Select2): se escribe para filtrar, flechas + Enter para elegir, Esc para cerrar.
export interface OpcionCombo { id: string | number; texto: string }
const sinTildes = (s: string) => s.normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase()

export function Combo({ value, onChange, opciones, disabled, placeholder = 'Buscar…' }: {
  value: string | number; onChange: (id: string | number) => void; opciones: OpcionCombo[]; disabled?: boolean; placeholder?: string
}) {
  const idLista = useId()
  const [abierto, setAbierto] = useState(false)
  const [q, setQ] = useState('')
  const [cursor, setCursor] = useState(0)
  const lista = useRef<HTMLDivElement>(null)

  const actual = opciones.find(o => o.id === value)
  const t = sinTildes(q.trim())
  const visibles = t ? opciones.filter(o => sinTildes(o.texto).includes(t)) : opciones

  useEffect(() => { lista.current?.children[cursor]?.scrollIntoView({ block: 'nearest' }) }, [cursor, abierto])

  const abrir = () => {
    if (disabled) return
    setQ(''); setCursor(Math.max(0, opciones.findIndex(o => o.id === value))); setAbierto(true)
  }
  const elegir = (o: OpcionCombo) => { onChange(o.id); setAbierto(false) }

  const tecla = (e: React.KeyboardEvent) => {
    if (!abierto) {
      if (e.key === 'ArrowDown' || e.key === 'ArrowUp') { e.preventDefault(); abrir() }
      return
    }
    if (e.key === 'ArrowDown') { e.preventDefault(); setCursor(c => Math.min(c + 1, visibles.length - 1)) }
    else if (e.key === 'ArrowUp') { e.preventDefault(); setCursor(c => Math.max(c - 1, 0)) }
    else if (e.key === 'Enter') { e.preventDefault(); if (visibles[cursor]) elegir(visibles[cursor]) }
    else if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); setAbierto(false) }   // no cierra el formulario
    else if (e.key === 'Tab') setAbierto(false)
  }

  return (
    <div style={{ position: 'relative' }}>
      <input className="bit-input w-full" style={{ paddingRight: 30, cursor: disabled ? 'default' : 'text', opacity: disabled ? 0.6 : 1 }}
        role="combobox" aria-expanded={abierto} aria-controls={idLista} aria-autocomplete="list" autoComplete="off"
        aria-activedescendant={abierto && visibles[cursor] ? `${idLista}-${cursor}` : undefined}
        disabled={disabled} placeholder={abierto ? (actual?.texto ?? placeholder) : placeholder}
        value={abierto ? q : actual?.texto ?? ''}
        onFocus={abrir} onClick={() => !abierto && abrir()} onBlur={() => setAbierto(false)} onKeyDown={tecla}
        onChange={e => { setQ(e.target.value); setCursor(0); setAbierto(true) }} />
      <ChevronUpDownIcon aria-hidden style={{ position: 'absolute', right: 8, top: 9, width: 16, height: 16, color: 'var(--tx-muted)', pointerEvents: 'none' }} />
      {abierto && (
        <div ref={lista} id={idLista} role="listbox" onClick={e => e.preventDefault()} style={{   // el <label> del campo no debe reenfocar el input
          position: 'absolute', left: 0, right: 0, top: 'calc(100% + 4px)', zIndex: 70, maxHeight: 240, overflowY: 'auto',
          background: 'var(--panel-b)', border: '1px solid var(--line)', borderRadius: 10, boxShadow: '0 8px 24px rgb(0 0 0 / 0.35)', padding: 4,
        }}>
          {visibles.length === 0 && <div className="bit-note" style={{ padding: '8px 10px' }}>Sin coincidencias</div>}
          {visibles.map((o, i) => (
            <div key={o.id} id={`${idLista}-${i}`} role="option" aria-selected={o.id === value}
              onMouseDown={e => { e.preventDefault(); elegir(o) }} onMouseEnter={() => setCursor(i)}
              style={{
                padding: '7px 10px', borderRadius: 7, cursor: 'pointer', fontSize: '.9rem', color: 'var(--tx)',
                fontWeight: o.id === value ? 700 : 400, background: i === cursor ? 'rgb(var(--ov) / 0.12)' : 'transparent',
              }}>{o.texto}</div>
          ))}
        </div>
      )}
    </div>
  )
}

// "2 años 3 meses" desde una fecha AAAA-MM-DD hasta hoy
export function antiguedad(desde?: string | null): string {
  if (!desde) return ''
  const [a, m, d] = desde.slice(0, 10).split('-').map(Number)
  const hoy = new Date()
  let meses = (hoy.getFullYear() - a) * 12 + (hoy.getMonth() + 1 - m) - (hoy.getDate() < d ? 1 : 0)
  if (meses < 0) return ''
  if (meses < 1) return 'menos de 1 mes'
  const años = Math.floor(meses / 12); meses %= 12
  return [años && `${años} ${años === 1 ? 'año' : 'años'}`, meses && `${meses} ${meses === 1 ? 'mes' : 'meses'}`].filter(Boolean).join(' ')
}

// Vigencia de la garantía respecto a hoy (fecha AAAA-MM-DD)
export function garantia(fin?: string | null): { texto: string; vencida: boolean } | null {
  if (!fin) return null
  const f = fin.slice(0, 10)
  const vencida = f < new Date().toLocaleDateString('sv-SE')
  const [a, m, d] = f.split('-')
  return { texto: `${vencida ? 'Garantía vencida' : 'Garantía hasta'} ${d}/${m}/${a}`, vencida }
}

export function Modal({ titulo, onClose, onGuardar, guardando, error, children, textoGuardar = 'GUARDAR' }: {
  titulo: string; onClose: () => void; onGuardar: () => void; guardando: boolean; error: string; children: ReactNode; textoGuardar?: string
}) {
  useEffect(() => {
    const tecla = (e: KeyboardEvent) => { if (e.key === 'Escape') onClose() }
    document.addEventListener('keydown', tecla)
    return () => document.removeEventListener('keydown', tecla)
  }, [onClose])

  // Sin cerrar al hacer clic fuera: son formularios largos y se perdería lo escrito
  return (
    <EnVentana>
    <div role="dialog" aria-modal="true" aria-label={titulo}
      style={{ position: 'fixed', inset: 0, zIndex: 60, background: 'rgb(0 0 0 / 0.6)', display: 'flex', alignItems: 'flex-start', justifyContent: 'center', padding: 20, overflowY: 'auto' }}>
      <form className="bit-card w-full max-w-3xl" style={{ background: 'var(--panel-b)', margin: 'auto' }}
        onSubmit={e => { e.preventDefault(); onGuardar() }}>
        <h2 className="bit-title mb-3">{titulo}</h2>
        {children}
        {error && <div role="alert" className="bit-error mt-3">{error}</div>}
        <div className="flex justify-end gap-2 mt-4">
          <button type="button" className="bit-btn-sec" onClick={onClose}>Cancelar</button>
          <button type="submit" disabled={guardando} className="sigma-btn rounded-xl py-2 px-6 font-bold tracking-[0.15em] disabled:opacity-60">
            {guardando ? 'GUARDANDO…' : textoGuardar}
          </button>
        </div>
      </form>
    </div>
    </EnVentana>
  )
}

export function Tabla({ columnas, encabezados, children }: { columnas: string; encabezados: string[]; children: ReactNode }) {
  return (
    <div>
      <div style={{ display: 'grid', gridTemplateColumns: columnas, gap: 12, padding: '8px 4px', fontSize: 13, fontWeight: 600, letterSpacing: '0.06em', textTransform: 'uppercase', color: 'var(--tx-dim)', borderBottom: '1px solid var(--line)' }}>
        {encabezados.map((h, i) => <div key={i}>{h}</div>)}
      </div>
      {children}
    </div>
  )
}

export function Fila({ columnas, apagada, children }: { columnas: string; apagada?: boolean; children: ReactNode }) {
  return (
    <div style={{ display: 'grid', gridTemplateColumns: columnas, gap: 12, alignItems: 'center', padding: '9px 4px', fontSize: 15, borderBottom: '1px solid var(--line)', opacity: apagada ? 0.5 : 1, color: 'var(--tx)' }}>
      {children}
    </div>
  )
}

export function Paginas({ page, total, pageSize, onPage }: { page: number; total: number; pageSize: number; onPage: (p: number) => void }) {
  const paginas = Math.max(1, Math.ceil(total / pageSize))
  return (
    <div className="flex items-center justify-between mt-3">
      <span className="bit-note">{total.toLocaleString('es-PE')} registros</span>
      <div className="flex items-center gap-3">
        <button className="bit-btn-sec" disabled={page <= 1} onClick={() => onPage(page - 1)}><ChevronLeftIcon className="w-4 h-4 inline-block align-[-3px]" /> Anterior</button>
        <span className="bit-note">Página {page} de {paginas}</span>
        <button className="bit-btn-sec" disabled={page >= paginas} onClick={() => onPage(page + 1)}>Siguiente <ChevronRightIcon className="w-4 h-4 inline-block align-[-3px]" /></button>
      </div>
    </div>
  )
}
