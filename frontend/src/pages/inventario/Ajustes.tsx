import { PlusIcon } from '@heroicons/react/24/outline'
import { useState } from 'react'
import { inventarioApi, type Catalogos } from '../../api/inventario'
import { useAuth } from '../../hooks/useAuth'
import { Campo, Fila, Modal, Tabla } from './comun'

type Seccion = 'sedes' | 'zonas' | 'categorias' | 'alertas' | 'conciliacion'
type Edicion = { id: number | null; codigo: string; nombre: string; tipo: string; sedeId: number; activo: boolean }

const PESTANAS: { id: Seccion; label: string }[] = [
  { id: 'sedes', label: 'Sedes' }, { id: 'zonas', label: 'Zonas / vías' }, { id: 'categorias', label: 'Categorías' },
  { id: 'alertas', label: 'Alertas' }, { id: 'conciliacion', label: 'Conciliación' },
]
const SINGULAR = { sedes: 'sede', zonas: 'zona', categorias: 'categoría' } as const
const COLUMNAS = '110px 1.6fr 1fr 110px 90px'

export function Ajustes({ cat, onCambio }: { cat: Catalogos; onCambio: () => Promise<unknown> }) {
  const { user } = useAuth()
  const esAdmin = user?.rol === 'admin'
  const [sec, setSec] = useState<Seccion>('sedes')
  const [edit, setEdit] = useState<Edicion | null>(null)
  const [err, setErr] = useState('')
  const [guardando, setGuardando] = useState(false)

  const catalogo = sec === 'sedes' || sec === 'zonas' || sec === 'categorias' ? sec : null
  const nombreSede = (id: number) => cat.sedes.find(s => s.id === id)?.nombre ?? ''

  const filas = catalogo === 'sedes' ? cat.sedes.map(s => ({ ...s, extra: '', tipo: '', sedeId: 0 }))
    : catalogo === 'zonas' ? cat.zonas.map(z => ({ ...z, extra: nombreSede(z.sedeId), tipo: '' }))
    : catalogo === 'categorias' ? cat.categorias.map(c => ({ ...c, extra: c.tipo, sedeId: 0 })) : []

  const abrir = (e: Edicion) => { setErr(''); setEdit(e) }
  const set = (p: Partial<Edicion>) => { setEdit(e => e && { ...e, ...p }); setErr('') }

  const guardar = async () => {
    if (!edit || !catalogo) return
    if (!edit.codigo.trim() || !edit.nombre.trim()) { setErr('Código y nombre son obligatorios'); return }
    setGuardando(true)
    try {
      await inventarioApi.guardarCatalogo(catalogo, edit.id, {
        codigo: edit.codigo, nombre: edit.nombre, activo: edit.activo,
        tipo: catalogo === 'categorias' ? edit.tipo : null, sedeId: catalogo === 'zonas' ? edit.sedeId : null,
      })
      await onCambio(); setEdit(null)
    } catch (e) { setErr((e as Error).message) } finally { setGuardando(false) }
  }

  return (
    <section className="bit-card">
      <div className="flex flex-wrap gap-2 mb-4" role="tablist">
        {PESTANAS.map(p => <button key={p.id} role="tab" className="bit-chip" aria-pressed={sec === p.id} onClick={() => setSec(p.id)}>{p.label}</button>)}
      </div>

      {!catalogo ? (
        <div className="py-10 text-center">
          <div style={{ fontSize: 18, fontWeight: 600, color: 'var(--tx)' }}>Sección en preparación</div>
          <div className="bit-note">{sec === 'alertas' ? 'Avisos de garantías, licencias y contratos por vencer.' : 'Comparación entre lo registrado y lo encontrado en cada sede.'}</div>
        </div>
      ) : (
        <>
          <div className="flex items-center justify-between gap-3 mb-3">
            <div className="bit-note">El código forma parte del identificador (TIPO-SEDE-CATEGORÍA-ZONA-NNN). Cambiarlo no altera los códigos ya entregados.</div>
            {esAdmin && (
              <button className="sigma-btn rounded-xl py-2 px-5 font-bold whitespace-nowrap"
                onClick={() => abrir({ id: null, codigo: '', nombre: '', tipo: 'Hardware', sedeId: cat.sedes[0]?.id ?? 0, activo: true })}>
                <PlusIcon className="w-4 h-4 inline-block align-[-3px]" /> Agregar {SINGULAR[catalogo]}
              </button>
            )}
          </div>
          {!esAdmin && <div className="bit-note mb-2">Solo un administrador puede cambiar estos catálogos.</div>}
          <Tabla columnas={COLUMNAS} encabezados={['Código', 'Nombre', catalogo === 'zonas' ? 'Sede' : catalogo === 'categorias' ? 'Tipo' : '', 'Estado', '']}>
            {filas.map(f => (
              <Fila key={f.id} columnas={COLUMNAS} apagada={!f.activo}>
                <div style={{ fontWeight: 700 }}>{f.codigo}</div>
                <div>{f.nombre}</div>
                <div>{f.extra}</div>
                <div>{f.activo ? 'Activo' : 'Desactivado'}</div>
                <div className="text-right">{esAdmin && <button className="bit-btn-sec" onClick={() => abrir({ id: f.id, codigo: f.codigo, nombre: f.nombre, tipo: f.tipo, sedeId: f.sedeId, activo: f.activo })}>Editar</button>}</div>
              </Fila>
            ))}
          </Tabla>
          {filas.length === 0 && <div className="bit-note py-6 text-center">Todavía no hay registros</div>}
        </>
      )}

      {edit && catalogo && (
        <Modal titulo={`${edit.id == null ? 'Agregar' : 'Editar'} ${SINGULAR[catalogo]}`} onClose={() => setEdit(null)} onGuardar={guardar} guardando={guardando} error={err}>
          <div style={{ display: 'grid', gridTemplateColumns: '1fr 2fr', gap: 12 }}>
            <Campo label="Código (máx. 4)"><input className="bit-input w-full" maxLength={4} value={edit.codigo} onChange={e => set({ codigo: e.target.value.toUpperCase() })} /></Campo>
            <Campo label="Nombre"><input className="bit-input w-full" maxLength={100} value={edit.nombre} onChange={e => set({ nombre: e.target.value })} /></Campo>
            {catalogo === 'zonas' && (
              <Campo label="Sede" ancho><select className="bit-select w-full" disabled={edit.id != null} value={edit.sedeId} onChange={e => set({ sedeId: +e.target.value })}>
                {cat.sedes.map(s => <option key={s.id} value={s.id}>{s.nombre}</option>)}</select></Campo>
            )}
            {catalogo === 'categorias' && (
              <Campo label="Tipo" ancho><select className="bit-select w-full" value={edit.tipo} onChange={e => set({ tipo: e.target.value })}>
                {cat.tipos.map(t => <option key={t.id} value={t.id}>{t.id} ({t.prefijo})</option>)}</select></Campo>
            )}
          </div>
          <label className="bit-note flex items-center gap-2 cursor-pointer mt-3">
            <input type="checkbox" className="accent-brand w-4 h-4" checked={edit.activo} onChange={e => set({ activo: e.target.checked })} /> Disponible para nuevos registros
          </label>
        </Modal>
      )}
    </section>
  )
}
