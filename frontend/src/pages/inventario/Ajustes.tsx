import { PlusIcon } from '@heroicons/react/24/outline'
import { useState } from 'react'
import { inventarioApi, type Catalogos } from '../../api/inventario'
import { useAuth } from '../../hooks/useAuth'
import { Campo, Combo, Fila, Modal, Paginas, Tabla } from './comun'
import { Conciliacion } from './Conciliacion'

type Seccion = 'sedes' | 'zonas' | 'categorias' | 'areas' | 'modelos' | 'alertas' | 'conciliacion'
type Edicion = { id: number | null; codigo: string; nombre: string; tipo: string; sedeId: number; activo: boolean; campos: string[]; claseId: number }

const PESTANAS: { id: Seccion; label: string }[] = [
  { id: 'sedes', label: 'Sedes' }, { id: 'zonas', label: 'Zonas / vías' }, { id: 'categorias', label: 'Categorías' }, { id: 'areas', label: 'Áreas' }, { id: 'modelos', label: 'Marcas y modelos' },
  { id: 'alertas', label: 'Alertas' }, { id: 'conciliacion', label: 'Conciliación' },
]
const SINGULAR = { sedes: 'sede', zonas: 'zona', categorias: 'categoría', areas: 'área', modelos: 'modelo' } as const
const COLUMNAS = '110px 1.6fr 1fr 110px 90px'
const COLUMNAS_AREAS = '1fr 110px 90px'
const COLUMNAS_MODELOS = '1fr 1.6fr 110px 90px'
const POR_PAGINA = 15
const SIN_FILTROS = { q: '', grupo: '', estado: '' }

// Debe coincidir con InventarioReglas.CamposPorDefecto (para una categoría nueva)
const NO_POR_DEFECTO = ['numeroLinea', 'operador', 'plan', 'centroCosto', 'virtualizacion']
// Debe coincidir con InventarioReglas.ClasePorTipo: clase que se propone a una categoría nueva
const CLASE_POR_TIPO: Record<string, string> = { Hardware: 'cmp', Network: 'red', Service: 'tel', License: 'sw', Power: 'cam' }

export function Ajustes({ cat, onCambio }: { cat: Catalogos; onCambio: () => Promise<unknown> }) {
  const { user } = useAuth()
  const esAdmin = user?.rol === 'admin'
  const [sec, setSec] = useState<Seccion>('sedes')
  const [edit, setEdit] = useState<Edicion | null>(null)
  const [err, setErr] = useState('')
  const [guardando, setGuardando] = useState(false)
  const [importando, setImportando] = useState(false)
  const [aviso, setAviso] = useState('')
  const [filtro, setFiltro] = useState(SIN_FILTROS)
  const [page, setPage] = useState(1)

  const catalogo = sec === 'sedes' || sec === 'zonas' || sec === 'categorias' || sec === 'areas' || sec === 'modelos' ? sec : null
  const esModelos = catalogo === 'modelos'
  const sinCodigo = catalogo === 'areas' || esModelos
  const columnas = esModelos ? COLUMNAS_MODELOS : sinCodigo ? COLUMNAS_AREAS : COLUMNAS
  const nombreSede = (id: number) => cat.sedes.find(s => s.id === id)?.nombre ?? ''

  const filas = catalogo === 'sedes' ? cat.sedes.map(s => ({ ...s, extra: '', tipo: '', sedeId: 0 }))
    : catalogo === 'zonas' ? cat.zonas.map(z => ({ ...z, extra: nombreSede(z.sedeId), tipo: '' }))
    : catalogo === 'categorias' ? cat.categorias.map(c => ({ ...c, extra: cat.tipos.find(t => t.id === c.tipo)?.nombre ?? c.tipo, sedeId: 0 }))
    : catalogo === 'modelos' ? cat.modelos.map(m => ({ ...m, codigo: '', extra: m.marca, tipo: m.marca, sedeId: 0 }))
    : catalogo === 'areas' ? cat.areas.map(a => ({ ...a, codigo: '', extra: '', tipo: '', sedeId: 0 })) : []

  // Zonas se filtran por sede y categorías por tipo
  const grupos = catalogo === 'zonas' ? cat.sedes.map(s => ({ id: String(s.id), texto: s.nombre }))
    : catalogo === 'categorias' ? cat.tipos.map(t => ({ id: t.id, texto: t.nombre }))
    : esModelos ? [...new Set(cat.modelos.map(m => m.marca))].map(m => ({ id: m, texto: m })) : null
  const limpiar = (s: string) => s.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase()
  const buscado = limpiar(filtro.q.trim())
  const filtradas = filas.filter(f =>
    (!buscado || limpiar(`${f.codigo} ${f.extra} ${f.nombre}`).includes(buscado))
    && (!filtro.grupo || filtro.grupo === (catalogo === 'zonas' ? String(f.sedeId) : f.tipo))
    && (!filtro.estado || f.activo === (filtro.estado === 'si')))
  // Si al editar se reduce la lista, no se queda en una página vacía
  const pagina = Math.min(page, Math.max(1, Math.ceil(filtradas.length / POR_PAGINA)))
  const filtrar = (p: Partial<typeof filtro>) => { setFiltro(f => ({ ...f, ...p })); setPage(1) }
  const cambiarSeccion = (id: Seccion) => { setSec(id); setFiltro(SIN_FILTROS); setPage(1); setAviso('') }

  const porDefecto = cat.campos.map(c => c.id).filter(id => !NO_POR_DEFECTO.includes(id))
  const claseDeTipo = (tipo: string) => cat.clases.find(c => c.clave === CLASE_POR_TIPO[tipo])?.id ?? 0
  const abrir = (e: Omit<Edicion, 'campos' | 'claseId'>) => {
    setErr('')
    const existente = cat.categorias.find(c => c.id === e.id)
    setEdit({ ...e, campos: existente?.campos ?? porDefecto, claseId: existente ? existente.claseId ?? 0 : claseDeTipo(e.tipo) })
  }
  const set = (p: Partial<Edicion>) => { setEdit(e => e && { ...e, ...p }); setErr('') }

  const importarVias = async () => {
    setImportando(true); setAviso(''); setErr('')
    try {
      const r = await inventarioApi.importarVias()
      await onCambio()
      setAviso(`${r.creadas} zonas nuevas, ${r.yaEstaban} ya existían`
        + (r.sinSede.length ? `. Sin sede equivalente: ${r.sinSede.join(', ')}` : '') + (r.omitidas.length ? `. Omitidas: ${r.omitidas.join(', ')}` : ''))
    } catch (e) { setErr((e as Error).message) } finally { setImportando(false) }
  }

  const guardar = async () => {
    if (!edit || !catalogo) return
    if (esModelos ? !edit.tipo.trim() : !edit.nombre.trim() || (!sinCodigo && !edit.codigo.trim())) {
      setErr(esModelos ? 'La marca es obligatoria' : sinCodigo ? 'El nombre es obligatorio' : 'Código y nombre son obligatorios'); return
    }
    setGuardando(true)
    try {
      await inventarioApi.guardarCatalogo(catalogo, edit.id, {
        codigo: edit.codigo, nombre: edit.nombre, activo: edit.activo, marca: esModelos ? edit.tipo : null,
        campos: catalogo === 'categorias' ? edit.campos : null,
        tipo: catalogo === 'categorias' ? edit.tipo : null, sedeId: catalogo === 'zonas' ? edit.sedeId : null,
        claseId: catalogo === 'categorias' ? edit.claseId : null,
      })
      await onCambio(); setEdit(null)
    } catch (e) { setErr((e as Error).message) } finally { setGuardando(false) }
  }

  return (
    <section className="bit-card">
      <div className="flex flex-wrap gap-2 mb-4" role="tablist">
        {PESTANAS.map(p => <button key={p.id} role="tab" className="bit-chip" aria-pressed={sec === p.id} onClick={() => cambiarSeccion(p.id)}>{p.label}</button>)}
      </div>

      {sec === 'conciliacion' ? <Conciliacion /> : !catalogo ? (
        <div className="py-10 text-center">
          <div style={{ fontSize: 18, fontWeight: 600, color: 'var(--tx)' }}>Sección en preparación</div>
          <div className="bit-note">{sec === 'alertas' ? 'Avisos de garantías, licencias y contratos por vencer.' : 'Comparación entre lo registrado y lo encontrado en cada sede.'}</div>
        </div>
      ) : (
        <>
          <div className="flex items-center justify-between gap-3 mb-3">
            <div className="bit-note">{esModelos
              ? 'Se eligen al registrar un activo. Si corriges un nombre, se actualiza en los activos que lo tienen.'
              : sinCodigo
              ? 'Las áreas se eligen al agregar o editar una persona. Si cambias un nombre, se actualiza en todas las personas que la tienen.'
              : catalogo === 'categorias'
                ? 'El código de la categoría forma parte del identificador del activo (TIPO-CATEGORÍA-NNN). Cambiarlo no altera los códigos ya entregados.'
                : 'Cada código es único y tiene de 1 a 4 letras o números.'}</div>
            {esAdmin && catalogo === 'zonas' && (
              <button className="bit-btn-sec whitespace-nowrap" disabled={importando} onClick={importarVias}>
                {importando ? 'Importando…' : 'Importar vías de Configuración'}
              </button>
            )}
            {esAdmin && (
              <button className="sigma-btn rounded-xl py-2 px-5 font-bold whitespace-nowrap"
                onClick={() => abrir({ id: null, codigo: '', nombre: '', tipo: esModelos ? filtro.grupo : 'Hardware', sedeId: cat.sedes[0]?.id ?? 0, activo: true })}>
                <PlusIcon className="w-4 h-4 inline-block align-[-3px]" /> Agregar {SINGULAR[catalogo]}
              </button>
            )}
          </div>
          {aviso && <div role="status" className="bit-note mb-2">{aviso}</div>}
          {err && !edit && <div role="alert" className="bit-error mb-2">{err}</div>}
          {!esAdmin && <div className="bit-note mb-2">Solo un administrador puede cambiar estos catálogos.</div>}
          <div style={{ display: 'grid', gridTemplateColumns: grupos ? '2fr 1fr 1fr' : '2fr 1fr', gap: 10, marginBottom: 12 }}>
            <Campo label="Buscar"><input type="search" className="bit-input w-full" placeholder={sinCodigo ? 'Nombre…' : 'Código o nombre…'}
              value={filtro.q} onChange={e => filtrar({ q: e.target.value })} /></Campo>
            {grupos && <Campo label={catalogo === 'zonas' ? 'Sede' : esModelos ? 'Marca' : 'Tipo'}><Combo value={filtro.grupo} onChange={v => filtrar({ grupo: String(v) })}
              opciones={[{ id: '', texto: catalogo === 'categorias' ? 'Todos' : 'Todas' }, ...grupos]} /></Campo>}
            <Campo label="Estado"><Combo value={filtro.estado} onChange={v => filtrar({ estado: String(v) })}
              opciones={[{ id: '', texto: 'Todos' }, { id: 'si', texto: 'Activo' }, { id: 'no', texto: 'Desactivado' }]} /></Campo>
          </div>
          <Tabla columnas={columnas}
            encabezados={esModelos ? ['Marca', 'Modelo', 'Estado', ''] : sinCodigo ? ['Nombre', 'Estado', ''] : ['Código', 'Nombre', catalogo === 'zonas' ? 'Sede' : catalogo === 'categorias' ? 'Tipo' : '', 'Estado', '']}>
            {filtradas.slice((pagina - 1) * POR_PAGINA, pagina * POR_PAGINA).map(f => (
              <Fila key={f.id} columnas={columnas} apagada={!f.activo}>
                {esModelos ? <><div style={{ fontWeight: 600 }}>{f.extra}</div><div>{f.nombre}</div></>
                : sinCodigo ? <div style={{ fontWeight: 600 }}>{f.nombre}</div> : <>
                  <div style={{ fontWeight: 700 }}>{f.codigo}</div>
                  <div>{f.nombre}</div>
                  <div>{f.extra}</div>
                </>}
                <div>{f.activo ? 'Activo' : 'Desactivado'}</div>
                <div className="text-right">{esAdmin && <button className="bit-btn-sec" onClick={() => abrir({ id: f.id, codigo: f.codigo, nombre: f.nombre, tipo: f.tipo, sedeId: f.sedeId, activo: f.activo })}>Editar</button>}</div>
              </Fila>
            ))}
          </Tabla>
          {filtradas.length === 0 && <div className="bit-note py-6 text-center">{filas.length === 0 ? 'Todavía no hay registros' : 'Nada coincide con esos filtros'}</div>}
          {filtradas.length > POR_PAGINA && <Paginas page={pagina} total={filtradas.length} pageSize={POR_PAGINA} onPage={setPage} />}
        </>
      )}

      {edit && catalogo && (
        <Modal titulo={`${edit.id == null ? 'Agregar' : 'Editar'} ${SINGULAR[catalogo]}`} onClose={() => setEdit(null)} onGuardar={guardar} guardando={guardando} error={err}>
          <div style={{ display: 'grid', gridTemplateColumns: sinCodigo ? '1fr' : '1fr 2fr', gap: 12 }}>
            {!sinCodigo && <Campo label="Código (máx. 4)"><input className="bit-input w-full" maxLength={4} value={edit.codigo} onChange={e => set({ codigo: e.target.value.toUpperCase() })} /></Campo>}
            {esModelos && <Campo label="Marca"><input className="bit-input w-full" maxLength={100} list="inv-marcas" value={edit.tipo} onChange={e => set({ tipo: e.target.value })} />
              <datalist id="inv-marcas">{grupos?.map(g => <option key={g.id} value={g.id} />)}</datalist></Campo>}
            <Campo label={esModelos ? 'Modelo' : 'Nombre'}><input className="bit-input w-full" maxLength={100} value={edit.nombre} onChange={e => set({ nombre: e.target.value })} /></Campo>
            {catalogo === 'zonas' && (
              <Campo label="Sede" ancho><Combo disabled={edit.id != null} value={edit.sedeId} onChange={v => set({ sedeId: +v })}
                opciones={cat.sedes.map(s => ({ id: s.id, texto: s.nombre }))} /></Campo>
            )}
            {catalogo === 'categorias' && (
              <>
                <Campo label="Tipo"><Combo value={edit.tipo} onChange={v => set({ tipo: String(v), ...(edit.id == null ? { claseId: claseDeTipo(String(v)) } : {}) })}
                  opciones={cat.tipos.map(t => ({ id: t.id, texto: `${t.nombre} (${t.prefijo})` }))} /></Campo>
                <Campo label="Clase (pestaña del inventario)"><Combo value={edit.claseId} onChange={v => set({ claseId: +v })}
                  opciones={[{ id: 0, texto: 'Sin clase (solo en “Todos”)' }, ...cat.clases.map(c => ({ id: c.id, texto: c.nombre }))]} /></Campo>
              </>
            )}
          </div>
          {catalogo === 'categorias' && (
            <fieldset className="mt-3">
              <legend className="bit-label">Campos que muestra al registrar</legend>
              <div className="bit-note mb-2">Categoría, sede, nombre, estado y notas salen siempre.</div>
              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr 1fr', gap: 8 }}>
                {cat.campos.map(c => (
                  <label key={c.id} className="bit-note flex items-center gap-2 cursor-pointer">
                    <input type="checkbox" className="accent-brand w-4 h-4" checked={edit.campos.includes(c.id)}
                      onChange={e => set({ campos: e.target.checked ? [...edit.campos, c.id] : edit.campos.filter(x => x !== c.id) })} /> {c.nombre}
                  </label>
                ))}
              </div>
            </fieldset>
          )}
          <label className="bit-note flex items-center gap-2 cursor-pointer mt-3">
            <input type="checkbox" className="accent-brand w-4 h-4" checked={edit.activo} onChange={e => set({ activo: e.target.checked })} /> Disponible para nuevos registros
          </label>
        </Modal>
      )}
    </section>
  )
}
