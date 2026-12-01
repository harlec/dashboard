import { ChevronLeftIcon, ChevronRightIcon } from '@heroicons/react/24/outline'
import { useEffect, type ReactNode } from 'react'

// Piezas compartidas por las pantallas de Inventario (reutilizan los estilos bit-* de la Bitácora)

export function Campo({ label, children, ancho }: { label: string; children: ReactNode; ancho?: boolean }) {
  return (
    <label style={{ display: 'block', minWidth: 0, gridColumn: ancho ? '1 / -1' : undefined }}>
      <span className="bit-label">{label}</span>
      {children}
    </label>
  )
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
