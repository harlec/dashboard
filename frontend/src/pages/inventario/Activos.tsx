import { PlusIcon } from '@heroicons/react/24/outline'
import { useEffect, useState } from 'react'
import { inventarioApi, type Activo, type ActivoInput, type Catalogos, type Filtros, type Persona } from '../../api/inventario'
import { Campo, Fila, Modal, Paginas, Tabla } from './comun'

const POR_PAGINA = 20
const COLUMNAS = '210px 1.4fr 1fr 1fr 1.1fr 130px 150px'

export function Activos({ cat }: { cat: Catalogos }) {
  const [filtros, setFiltros] = useState<Filtros>({})
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [data, setData] = useState<{ total: number; items: Activo[] } | null>(null)
  const [personas, setPersonas] = useState<Persona[]>([])
  const [form, setForm] = useState<{ activo: Activo | null } | null>(null)
  const [borrando, setBorrando] = useState<number | null>(null)
  const [version, setVersion] = useState(0)
  const [err, setErr] = useState('')
  const [aviso, setAviso] = useState('')

  useEffect(() => { inventarioApi.personas().then(setPersonas).catch(() => {}) }, [])
  useEffect(() => {
    const t = setTimeout(() => { setFiltros(f => ({ ...f, q })); setPage(1) }, 350)
    return () => clearTimeout(t)
  }, [q])
  useEffect(() => {
    let vigente = true
    inventarioApi.activos({ ...filtros, page, pageSize: POR_PAGINA })
      .then(d => { if (vigente) { setData(d); setErr('') } })
      .catch(e => { if (vigente) setErr(e.message) })
    return () => { vigente = false }
  }, [filtros, page, version])

  const setF = (p: Partial<Filtros>) => { setFiltros(f => ({ ...f, ...p })); setPage(1) }
  const nombreEstado = (id: string) => cat.estados.find(e => e.id === id)?.nombre ?? id

  const eliminar = async (id: number) => {
    try { await inventarioApi.eliminar(id); setBorrando(null); setVersion(v => v + 1) }
    catch (e) { setErr((e as Error).message) }
  }

  return (
    <section className="bit-card">
      <div className="flex flex-wrap items-center justify-between gap-2 mb-3">
        <div className="flex gap-2">
          <button className="sigma-btn rounded-xl py-2 px-5 font-bold" onClick={() => { setAviso(''); setForm({ activo: null }) }}>
            <PlusIcon className="w-4 h-4 inline-block align-[-3px]" /> Agregar activo
          </button>
          <a className="bit-btn-sec" href={inventarioApi.exportarUrl(filtros)} download>Exportar a Excel</a>
        </div>
        {aviso && <div role="status" className="bit-tag" style={{ fontSize: 15, padding: '6px 12px' }}>{aviso}</div>}
      </div>

      <div style={{ display: 'grid', gridTemplateColumns: '2fr 1fr 1fr 1fr 1fr', gap: 10, marginBottom: 12 }}>
        <Campo label="Buscar"><input type="search" className="bit-input w-full" placeholder="Código, nombre, serie, IP…" value={q} onChange={e => setQ(e.target.value)} /></Campo>
        <Campo label="Tipo"><select className="bit-select w-full" value={filtros.tipo ?? ''} onChange={e => setF({ tipo: e.target.value })}>
          <option value="">Todos</option>{cat.tipos.map(t => <option key={t.id} value={t.id}>{t.id}</option>)}</select></Campo>
        <Campo label="Sede"><select className="bit-select w-full" value={filtros.sedeId ?? ''} onChange={e => setF({ sedeId: e.target.value ? +e.target.value : '' })}>
          <option value="">Todas</option>{cat.sedes.map(s => <option key={s.id} value={s.id}>{s.nombre}</option>)}</select></Campo>
        <Campo label="Estado"><select className="bit-select w-full" value={filtros.estado ?? ''} onChange={e => setF({ estado: e.target.value })}>
          <option value="">Todos</option>{cat.estados.map(s => <option key={s.id} value={s.id}>{s.nombre}</option>)}</select></Campo>
        <Campo label="Responsable"><select className="bit-select w-full" value={filtros.personaId ?? ''} onChange={e => setF({ personaId: e.target.value ? +e.target.value : '' })}>
          <option value="">Todos</option>{personas.map(p => <option key={p.id} value={p.id}>{p.apellidos} {p.nombres}</option>)}</select></Campo>
      </div>

      {err && <div role="alert" className="bit-error mb-2">{err}</div>}

      <Tabla columnas={COLUMNAS} encabezados={['Código', 'Nombre', 'Categoría', 'Sede / zona', 'Responsable', 'Estado', '']}>
        {data?.items.map(a => (
          <Fila key={a.id} columnas={COLUMNAS}>
            <div style={{ fontWeight: 700, fontVariantNumeric: 'tabular-nums' }}>{a.codigo}</div>
            <div style={{ overflowWrap: 'anywhere' }}>{a.nombre}<div className="bit-note">{[a.marca, a.modelo, a.serie].filter(Boolean).join(' · ')}</div></div>
            <div>{a.categoria}<div className="bit-note">{a.tipo}</div></div>
            <div>{a.sede}<div className="bit-note">{a.zona}</div></div>
            <div>{a.persona ?? <span className="bit-note">Sin responsable</span>}</div>
            <div>{nombreEstado(a.estado)}</div>
            <div className="flex justify-end gap-1">
              {borrando === a.id ? (
                <>
                  <button className="bit-btn-sec bit-btn-danger" onClick={() => eliminar(a.id)}>Eliminar</button>
                  <button className="bit-btn-sec" onClick={() => setBorrando(null)}>No</button>
                </>
              ) : (
                <>
                  <button className="bit-btn-sec" onClick={() => { setAviso(''); setForm({ activo: a }) }}>Editar</button>
                  <button className="bit-btn-sec" onClick={() => setBorrando(a.id)}>Quitar</button>
                </>
              )}
            </div>
          </Fila>
        ))}
      </Tabla>
      {data && data.total === 0 && <div className="bit-note py-6 text-center">Sin activos con esos filtros</div>}
      {data && data.total > POR_PAGINA && <Paginas page={page} total={data.total} pageSize={POR_PAGINA} onPage={setPage} />}

      {form && <FormActivo cat={cat} personas={personas} activo={form.activo} onClose={() => setForm(null)}
        onGuardado={codigo => { setForm(null); setVersion(v => v + 1); setAviso(codigo ? `Registrado con el código ${codigo}` : 'Cambios guardados') }} />}
    </section>
  )
}

function FormActivo({ cat, personas, activo, onClose, onGuardado }: {
  cat: Catalogos; personas: Persona[]; activo: Activo | null; onClose: () => void; onGuardado: (codigo?: string) => void
}) {
  const [tipo, setTipo] = useState(activo?.tipo ?? 'Hardware')
  const [f, setF] = useState({
    nombre: activo?.nombre ?? '', categoriaId: activo?.categoriaId ?? 0, sedeId: activo?.sedeId ?? 0,
    zonaId: activo?.zonaId ?? 0, personaId: activo?.personaId ?? 0,
    estado: activo?.estado ?? 'Active', criticidad: activo?.criticidad ?? 'Medium',
    marca: activo?.marca ?? '', modelo: activo?.modelo ?? '', serie: activo?.serie ?? '', hostname: activo?.hostname ?? '',
    ip: activo?.ip ?? '', mac: activo?.mac ?? '', codigoInventario: activo?.codigoInventario ?? '',
    fechaCompra: activo?.fechaCompra?.slice(0, 10) ?? '', garantiaFin: activo?.garantiaFin?.slice(0, 10) ?? '', notas: activo?.notas ?? '',
  })
  const [codigo, setCodigo] = useState(activo?.codigo ?? '')
  const [manual, setManual] = useState(false)
  const [correlativo, setCorrelativo] = useState('')
  const [err, setErr] = useState('')
  const [guardando, setGuardando] = useState(false)

  const set = (p: Partial<typeof f>) => { setF(x => ({ ...x, ...p })); setErr('') }
  const txt = (campo: keyof typeof f, max = 100, type = 'text') =>
    <input type={type} className="bit-input w-full" maxLength={max} value={f[campo] as string} onChange={e => set({ [campo]: e.target.value })} />

  const categorias = cat.categorias.filter(c => c.tipo === tipo && (c.activo || c.id === activo?.categoriaId))
  const sedes = cat.sedes.filter(s => s.activo || s.id === activo?.sedeId)
  const zonas = cat.zonas.filter(z => z.sedeId === f.sedeId && (z.activo || z.id === activo?.zonaId))

  // Vista previa del código mientras se elige tipo, categoría, sede y zona (solo en altas)
  useEffect(() => {
    if (activo) return
    setCodigo('')
    if (!f.categoriaId || !f.sedeId) return
    let vigente = true
    inventarioApi.siguienteCodigo(f.categoriaId, f.sedeId, f.zonaId || null)
      .then(r => { if (vigente) setCodigo(r.codigo) }).catch(e => { if (vigente) setErr(e.message) })
    return () => { vigente = false }
  }, [activo, f.categoriaId, f.sedeId, f.zonaId])

  const vistaCodigo = manual && correlativo && codigo
    ? codigo.replace(/-\d+$/, `-${correlativo.padStart(3, '0')}`) : codigo

  const guardar = async () => {
    if (!f.categoriaId) { setErr('Elige la categoría'); return }
    if (!f.sedeId) { setErr('Elige la sede'); return }
    if (!f.nombre.trim()) { setErr('Escribe el nombre del activo'); return }
    const o = (s: string) => s.trim() || null
    const cuerpo: ActivoInput = {
      nombre: f.nombre.trim(), categoriaId: f.categoriaId, sedeId: f.sedeId, zonaId: f.zonaId || null, personaId: f.personaId || null,
      estado: f.estado, criticidad: f.criticidad, marca: o(f.marca), modelo: o(f.modelo), serie: o(f.serie), hostname: o(f.hostname),
      ip: o(f.ip), mac: o(f.mac), codigoInventario: o(f.codigoInventario), fechaCompra: f.fechaCompra || null,
      garantiaFin: f.garantiaFin || null, notas: o(f.notas), correlativo: manual && correlativo ? +correlativo : null,
    }
    setGuardando(true)
    try {
      if (activo) { await inventarioApi.editar(activo.id, cuerpo); onGuardado() }
      else onGuardado((await inventarioApi.crear(cuerpo)).codigo)
    } catch (e) { setErr((e as Error).message) } finally { setGuardando(false) }
  }

  return (
    <Modal titulo={activo ? 'Editar activo' : 'Agregar activo'} onClose={onClose} onGuardar={guardar} guardando={guardando} error={err}>
      <div className="bit-label">Tipo</div>
      <div className="flex flex-wrap gap-2 mb-3">
        {cat.tipos.map(t => (
          <button key={t.id} type="button" className="bit-chip" aria-pressed={tipo === t.id}
            onClick={() => { setTipo(t.id); set({ categoriaId: 0 }) }}>{t.id} ({t.prefijo})</button>
        ))}
      </div>

      <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr 1fr', gap: 12 }}>
        <Campo label="Categoría"><select className="bit-select w-full" value={f.categoriaId} onChange={e => set({ categoriaId: +e.target.value })}>
          <option value={0}>Elige…</option>{categorias.map(c => <option key={c.id} value={c.id}>{c.codigo} · {c.nombre}</option>)}</select></Campo>
        <Campo label="Sede"><select className="bit-select w-full" value={f.sedeId} onChange={e => set({ sedeId: +e.target.value, zonaId: 0 })}>
          <option value={0}>Elige…</option>{sedes.map(s => <option key={s.id} value={s.id}>{s.codigo} · {s.nombre}</option>)}</select></Campo>
        <Campo label="Zona / vía"><select className="bit-select w-full" value={f.zonaId} disabled={!f.sedeId} onChange={e => set({ zonaId: +e.target.value })}>
          <option value={0}>Sin zona (NNN)</option>{zonas.map(z => <option key={z.id} value={z.id}>{z.codigo} · {z.nombre}</option>)}</select></Campo>
      </div>

      <div style={{ margin: '12px 0', padding: '12px 16px', borderRadius: 14, background: 'rgb(var(--ov) / 0.06)', display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 16, flexWrap: 'wrap' }}>
        <div>
          <div className="bit-label" style={{ marginBottom: 2 }}>Código</div>
          <div style={{ fontSize: 24, fontWeight: 700, letterSpacing: '0.04em', fontVariantNumeric: 'tabular-nums', color: 'var(--tx)' }}>
            {vistaCodigo || <span className="bit-note">Elige categoría y sede</span>}
          </div>
          {activo && <div className="bit-note">El código no cambia aunque se corrija la sede o la categoría</div>}
        </div>
        {!activo && (
          <div className="flex items-center gap-2">
            <label className="bit-note flex items-center gap-2 cursor-pointer">
              <input type="checkbox" className="accent-brand w-4 h-4" checked={manual} onChange={e => setManual(e.target.checked)} />
              El equipo ya tiene número
            </label>
            {manual && <input type="number" min={1} max={99999} aria-label="Número correlativo" className="bit-input" style={{ width: 110 }}
              value={correlativo} onChange={e => setCorrelativo(e.target.value)} />}
          </div>
        )}
      </div>

      <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr 1fr', gap: 12 }}>
        <Campo label="Nombre" ancho>{txt('nombre', 150)}</Campo>
        <Campo label="Responsable"><select className="bit-select w-full" value={f.personaId} onChange={e => set({ personaId: +e.target.value })}>
          <option value={0}>Sin responsable</option>
          {personas.filter(p => p.activo || p.id === activo?.personaId).map(p => <option key={p.id} value={p.id}>{p.apellidos} {p.nombres}</option>)}</select></Campo>
        <Campo label="Estado"><select className="bit-select w-full" value={f.estado} onChange={e => set({ estado: e.target.value })}>
          {cat.estados.map(s => <option key={s.id} value={s.id}>{s.nombre}</option>)}</select></Campo>
        <Campo label="Criticidad"><select className="bit-select w-full" value={f.criticidad} onChange={e => set({ criticidad: e.target.value })}>
          {cat.criticidades.map(s => <option key={s.id} value={s.id}>{s.nombre}</option>)}</select></Campo>
        <Campo label="Marca">{txt('marca')}</Campo>
        <Campo label="Modelo">{txt('modelo')}</Campo>
        <Campo label="Número de serie">{txt('serie')}</Campo>
        <Campo label="Hostname">{txt('hostname')}</Campo>
        <Campo label="Dirección IP">{txt('ip', 45)}</Campo>
        <Campo label="MAC">{txt('mac', 45)}</Campo>
        <Campo label="Código de inventario">{txt('codigoInventario')}</Campo>
        <Campo label="Fecha de compra">{txt('fechaCompra', 10, 'date')}</Campo>
        <Campo label="Fin de garantía">{txt('garantiaFin', 10, 'date')}</Campo>
        <Campo label="Notas" ancho><textarea rows={2} maxLength={1000} className="bit-field sigma-input" value={f.notas} onChange={e => set({ notas: e.target.value })} /></Campo>
      </div>
    </Modal>
  )
}
