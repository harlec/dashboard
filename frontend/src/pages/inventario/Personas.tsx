import { PlusIcon } from '@heroicons/react/24/outline'
import { useEffect, useState } from 'react'
import { inventarioApi, type Catalogos, type Persona, type PersonaInput } from '../../api/inventario'
import { Campo, Combo, Fila, Modal, Paginas, Tabla } from './comun'

const POR_PAGINA = 10
const COLUMNAS = '1.6fr 1fr 1fr 1.4fr 1fr 90px 90px'
const VACIA: PersonaInput = { apellidos: '', nombres: '', codigoSap: '', area: '', puesto: '', correo: '', sedeId: null, activo: true, esGrupo: false, integrantes: '' }

export function Personas({ cat }: { cat: Catalogos }) {
  const [lista, setLista] = useState<Persona[] | null>(null)
  const [q, setQ] = useState('')
  const [ver, setVer] = useState<'todos' | 'personas' | 'puestos'>('todos')
  const [page, setPage] = useState(1)
  const [edit, setEdit] = useState<{ id: number | null; datos: PersonaInput } | null>(null)
  const [err, setErr] = useState('')
  const [errForm, setErrForm] = useState('')
  const [guardando, setGuardando] = useState(false)

  const cargar = () => inventarioApi.personas().then(setLista).catch(e => setErr(e.message))
  useEffect(() => { cargar() }, [])

  const guardar = async () => {
    if (!edit) return
    if (edit.datos.esGrupo && !edit.datos.apellidos.trim()) { setErrForm('Escribe el nombre del puesto'); return }
    if (!edit.datos.esGrupo && (!edit.datos.apellidos.trim() || !edit.datos.nombres.trim())) { setErrForm('Apellidos y nombres son obligatorios'); return }
    setGuardando(true)
    try { await inventarioApi.guardarPersona(edit.id, edit.datos); setEdit(null); await cargar() }
    catch (e) { setErrForm((e as Error).message) } finally { setGuardando(false) }
  }
  const set = (p: Partial<PersonaInput>) => { setEdit(e => e && { ...e, datos: { ...e.datos, ...p } }); setErrForm('') }
  const txt = (campo: 'apellidos' | 'nombres' | 'codigoSap' | 'puesto' | 'correo') =>
    <input className="bit-input w-full" maxLength={100} value={edit?.datos[campo] ?? ''} onChange={e => set({ [campo]: e.target.value })} />
  // Solo las áreas vigentes, más la que ya tenga la persona aunque se haya desactivado
  const selectorArea = () => {
    const actual = edit?.datos.area ?? ''
    const nombres = cat.areas.filter(a => a.activo || a.nombre === actual).map(a => a.nombre)
    if (actual && !nombres.includes(actual)) nombres.push(actual)
    return <Combo value={actual} onChange={v => set({ area: String(v) })} opciones={[{ id: '', texto: 'Sin área' }, ...nombres.map(n => ({ id: n, texto: n }))]} />
  }

  const t = q.trim().toLowerCase()
  const visibles = (lista ?? []).filter(p => (ver === 'todos' || p.esGrupo === (ver === 'puestos'))
    && (!t || `${p.apellidos} ${p.nombres} ${p.area ?? ''} ${p.codigoSap ?? ''} ${p.integrantes ?? ''}`.toLowerCase().includes(t)))

  const pagina = Math.min(page, Math.max(1, Math.ceil(visibles.length / POR_PAGINA)))
  const enPagina = visibles.slice((pagina - 1) * POR_PAGINA, pagina * POR_PAGINA)

  return (
    <section className="bit-card">
      <div className="flex flex-wrap items-center justify-between gap-2 mb-3">
        <div className="flex flex-wrap gap-2">
          <button className="sigma-btn rounded-xl py-2 px-5 font-bold" onClick={() => { setErrForm(''); setEdit({ id: null, datos: VACIA }) }}>
            <PlusIcon className="w-4 h-4 inline-block align-[-3px]" /> Agregar responsable
          </button>
          {([['todos', 'Todos'], ['personas', 'Personas'], ['puestos', 'Puestos compartidos']] as const).map(([id, label]) => (
            <button key={id} type="button" className="bit-chip" aria-pressed={ver === id} onClick={() => { setVer(id); setPage(1) }}>{label}</button>
          ))}
        </div>
        <input type="search" className="bit-input" style={{ width: 320 }} placeholder="Buscar por nombre, área o código SAP…" aria-label="Buscar persona" value={q} onChange={e => { setQ(e.target.value); setPage(1) }} />
      </div>
      {err && <div role="alert" className="bit-error mb-2">{err}</div>}

      <Tabla columnas={COLUMNAS} encabezados={['Responsable', 'Área', 'Puesto', 'Correo', 'Sede', 'Activos', '']}>
        {enPagina.map(p => (
          <Fila key={p.id} columnas={COLUMNAS} apagada={!p.activo}>
            <div style={{ fontWeight: 600 }} title={p.integrantes ?? undefined}>{p.apellidos} {p.nombres}
              {p.esGrupo && <span className="bit-tag ml-2">Compartido</span>}
              <div className="bit-note">{[p.codigoSap && `SAP ${p.codigoSap}`, p.integrantes && p.integrantes.split('\n').filter(x => x.trim()).join(', '), !p.activo && 'De baja'].filter(Boolean).join(' · ')}</div></div>
            <div>{p.area}</div>
            <div>{p.puesto}</div>
            <div style={{ overflowWrap: 'anywhere' }}>{p.correo}</div>
            <div>{p.sede}</div>
            <div style={{ fontVariantNumeric: 'tabular-nums' }}>{p.activos}</div>
            <div className="text-right"><button className="bit-btn-sec" onClick={() => { setErrForm(''); setEdit({ id: p.id, datos: p }) }}>Editar</button></div>
          </Fila>
        ))}
      </Tabla>
      {visibles.length > POR_PAGINA && <Paginas page={pagina} total={visibles.length} pageSize={POR_PAGINA} onPage={setPage} />}
      {lista && visibles.length === 0 && <div className="bit-note py-6 text-center">Sin responsables con ese criterio</div>}

      {edit && (
        <Modal titulo={edit.id == null ? 'Agregar responsable' : 'Editar responsable'} onClose={() => setEdit(null)} onGuardar={guardar} guardando={guardando} error={errForm}>
          <div className="flex gap-2 mb-3">
            <button type="button" className="bit-chip" aria-pressed={!edit.datos.esGrupo} onClick={() => set({ esGrupo: false })}>Persona</button>
            <button type="button" className="bit-chip" aria-pressed={edit.datos.esGrupo} onClick={() => set({ esGrupo: true })}>Puesto compartido</button>
          </div>
          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12 }}>
            {edit.datos.esGrupo ? (
              <>
                <Campo label="Nombre del puesto" ancho>{txt('apellidos')}</Campo>
                <Campo label="Área">{selectorArea()}</Campo>
                <Campo label="Correo">{txt('correo')}</Campo>
                <Campo label="Integrantes (uno por línea, opcional)" ancho>
                  <textarea rows={5} maxLength={2000} className="bit-field sigma-input" value={edit.datos.integrantes ?? ''} onChange={e => set({ integrantes: e.target.value })} />
                </Campo>
              </>
            ) : (
              <>
                <Campo label="Apellidos">{txt('apellidos')}</Campo>
                <Campo label="Nombres">{txt('nombres')}</Campo>
                <Campo label="Código SAP">{txt('codigoSap')}</Campo>
                <Campo label="Correo">{txt('correo')}</Campo>
                <Campo label="Área">{selectorArea()}</Campo>
                <Campo label="Puesto">{txt('puesto')}</Campo>
              </>
            )}
            <Campo label="Sede"><Combo value={edit.datos.sedeId ?? ''} onChange={v => set({ sedeId: v === '' ? null : +v })}
              opciones={[{ id: '', texto: 'Sin sede' }, ...cat.sedes.map(s => ({ id: s.id, texto: s.nombre }))]} /></Campo>
            <label className="bit-note flex items-center gap-2 cursor-pointer self-end pb-2">
              <input type="checkbox" className="accent-brand w-4 h-4" checked={edit.datos.activo} onChange={e => set({ activo: e.target.checked })} /> {edit.datos.esGrupo ? 'Puesto vigente' : 'Sigue en la empresa'}
            </label>
          </div>
        </Modal>
      )}
    </section>
  )
}
