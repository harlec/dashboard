import { PlusIcon } from '@heroicons/react/24/outline'
import { useEffect, useState } from 'react'
import { inventarioApi, type Catalogos, type Persona, type PersonaInput } from '../../api/inventario'
import { Campo, Fila, Modal, Tabla } from './comun'

const COLUMNAS = '1.6fr 1fr 1fr 1.4fr 1fr 90px 90px'
const VACIA: PersonaInput = { apellidos: '', nombres: '', codigoSap: '', area: '', puesto: '', correo: '', sedeId: null, activo: true }

export function Personas({ cat }: { cat: Catalogos }) {
  const [lista, setLista] = useState<Persona[] | null>(null)
  const [q, setQ] = useState('')
  const [edit, setEdit] = useState<{ id: number | null; datos: PersonaInput } | null>(null)
  const [err, setErr] = useState('')
  const [errForm, setErrForm] = useState('')
  const [guardando, setGuardando] = useState(false)

  const cargar = () => inventarioApi.personas().then(setLista).catch(e => setErr(e.message))
  useEffect(() => { cargar() }, [])

  const guardar = async () => {
    if (!edit) return
    if (!edit.datos.apellidos.trim() || !edit.datos.nombres.trim()) { setErrForm('Apellidos y nombres son obligatorios'); return }
    setGuardando(true)
    try { await inventarioApi.guardarPersona(edit.id, edit.datos); setEdit(null); await cargar() }
    catch (e) { setErrForm((e as Error).message) } finally { setGuardando(false) }
  }
  const set = (p: Partial<PersonaInput>) => { setEdit(e => e && { ...e, datos: { ...e.datos, ...p } }); setErrForm('') }
  const txt = (campo: 'apellidos' | 'nombres' | 'codigoSap' | 'area' | 'puesto' | 'correo') =>
    <input className="bit-input w-full" maxLength={100} value={edit?.datos[campo] ?? ''} onChange={e => set({ [campo]: e.target.value })} />

  const t = q.trim().toLowerCase()
  const visibles = (lista ?? []).filter(p => !t || `${p.apellidos} ${p.nombres} ${p.area ?? ''} ${p.codigoSap ?? ''}`.toLowerCase().includes(t))

  return (
    <section className="bit-card">
      <div className="flex items-center justify-between gap-2 mb-3">
        <button className="sigma-btn rounded-xl py-2 px-5 font-bold" onClick={() => { setErrForm(''); setEdit({ id: null, datos: VACIA }) }}>
          <PlusIcon className="w-4 h-4 inline-block align-[-3px]" /> Agregar persona
        </button>
        <input type="search" className="bit-input" style={{ width: 320 }} placeholder="Buscar por nombre, área o código SAP…" aria-label="Buscar persona" value={q} onChange={e => setQ(e.target.value)} />
      </div>
      {err && <div role="alert" className="bit-error mb-2">{err}</div>}

      <Tabla columnas={COLUMNAS} encabezados={['Apellidos y nombres', 'Área', 'Puesto', 'Correo', 'Sede', 'Activos', '']}>
        {visibles.map(p => (
          <Fila key={p.id} columnas={COLUMNAS} apagada={!p.activo}>
            <div style={{ fontWeight: 600 }}>{p.apellidos} {p.nombres}<div className="bit-note">{[p.codigoSap && `SAP ${p.codigoSap}`, !p.activo && 'De baja'].filter(Boolean).join(' · ')}</div></div>
            <div>{p.area}</div>
            <div>{p.puesto}</div>
            <div style={{ overflowWrap: 'anywhere' }}>{p.correo}</div>
            <div>{p.sede}</div>
            <div style={{ fontVariantNumeric: 'tabular-nums' }}>{p.activos}</div>
            <div className="text-right"><button className="bit-btn-sec" onClick={() => { setErrForm(''); setEdit({ id: p.id, datos: p }) }}>Editar</button></div>
          </Fila>
        ))}
      </Tabla>
      {lista && visibles.length === 0 && <div className="bit-note py-6 text-center">Sin personas registradas</div>}

      {edit && (
        <Modal titulo={edit.id == null ? 'Agregar persona' : 'Editar persona'} onClose={() => setEdit(null)} onGuardar={guardar} guardando={guardando} error={errForm}>
          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12 }}>
            <Campo label="Apellidos">{txt('apellidos')}</Campo>
            <Campo label="Nombres">{txt('nombres')}</Campo>
            <Campo label="Código SAP">{txt('codigoSap')}</Campo>
            <Campo label="Correo">{txt('correo')}</Campo>
            <Campo label="Área">{txt('area')}</Campo>
            <Campo label="Puesto">{txt('puesto')}</Campo>
            <Campo label="Sede"><select className="bit-select w-full" value={edit.datos.sedeId ?? ''} onChange={e => set({ sedeId: e.target.value ? +e.target.value : null })}>
              <option value="">Sin sede</option>{cat.sedes.map(s => <option key={s.id} value={s.id}>{s.nombre}</option>)}</select></Campo>
            <label className="bit-note flex items-center gap-2 cursor-pointer self-end pb-2">
              <input type="checkbox" className="accent-brand w-4 h-4" checked={edit.datos.activo} onChange={e => set({ activo: e.target.checked })} /> Sigue en la empresa
            </label>
          </div>
        </Modal>
      )}
    </section>
  )
}
