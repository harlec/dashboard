import { PlusIcon } from '@heroicons/react/24/outline'
import { useEffect, useState } from 'react'
import { inventarioApi, type Activo, type ActivoInput, type Catalogos, type Equipo, type Filtros, type Host, type Instalado, type Persona } from '../../api/inventario'
import { CargaMasiva } from './CargaMasiva'
import { antiguedad, Campo, Combo, Fila, garantia, Modal, Paginas, Tabla } from './comun'

const POR_PAGINA = 20
// Deben coincidir con InventarioReglas (Virtualizaciones y SoloFisico)
const SERVIDORES = [{ id: 'Fisico', texto: 'Físico' }, { id: 'VMware', texto: 'Virtual VMware' }, { id: 'HyperV', texto: 'Virtual Hyper-V' }]
const SOLO_FISICO = ['marca', 'modelo', 'serie', 'codigoInventario', 'fechaCompra', 'garantiaFin', 'costo']
const esVirtual = (v: string) => v === 'VMware' || v === 'HyperV'
const OPERADORES = ['Bitel', 'Claro', 'Entel', 'Movistar']
const COLUMNAS = '210px 1.4fr 1fr 1fr 1.1fr 130px 150px'

export function Activos({ cat }: { cat: Catalogos }) {
  const [filtros, setFiltros] = useState<Filtros>({})
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [data, setData] = useState<{ total: number; items: Activo[]; hosts: Record<number, string>; contenedores: Record<number, string> } | null>(null)
  const [personas, setPersonas] = useState<Persona[]>([])
  const [form, setForm] = useState<{ activo: Activo | null } | null>(null)
  const [cargando, setCargando] = useState(false)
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

  const filtrado = Object.values(filtros).some(v => v !== undefined && v !== '')

  const setF = (p: Partial<Filtros>) => { setFiltros(f => ({ ...f, ...p })); setPage(1) }
  const nombreEstado = (id: string) => cat.estados.find(e => e.id === id)?.nombre ?? id
  // Categorías del tipo elegido (todas si no hay tipo)
  const categoriasFiltro = cat.categorias.filter(c => (!filtros.tipo || c.tipo === filtros.tipo) && (c.activo || c.id === filtros.categoriaId))

  // Describe lo que se está viendo, con los mismos filtros que la lista
  const descripcion = (() => {
    if (!data) return ''
    if (!filtrado) return `Mostrando todo el inventario · ${data.total.toLocaleString('es-PE')} activos`
    const clase = [cat.tipos.find(t => t.id === filtros.tipo)?.nombre, cat.categorias.find(c => c.id === filtros.categoriaId)?.nombre].filter(Boolean).join(' › ')
    return [
      `Mostrando ${data.total.toLocaleString('es-PE')} ${data.total === 1 ? 'activo' : 'activos'}${clase ? ` de ${clase}` : ''}`,
      filtros.sedeId ? `en ${cat.sedes.find(s => s.id === filtros.sedeId)?.nombre ?? 'la sede elegida'}` : '',
      filtros.estado ? `estado ${nombreEstado(filtros.estado)}` : '',
      filtros.personaId ? `a cargo de ${personas.find(p => p.id === filtros.personaId)?.apellidos ?? 'la persona elegida'}` : '',
      filtros.q ? `que contienen “${filtros.q}”` : '',
    ].filter(Boolean).join(' · ')
  })()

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
          <button className="bit-btn-sec" onClick={() => { setAviso(''); setCargando(true) }}>Carga masiva</button>
          <a className="bit-btn-sec" href={inventarioApi.exportarUrl(filtros)} download>Exportar a Excel</a>
        </div>
        <div className="flex items-center gap-3" style={{ minWidth: 0 }}>
          <div className="bit-card" style={{ padding: '6px 14px', minWidth: 110 }}>
            <div className="bit-eyebrow">{filtrado ? 'Filtrados' : 'Activos'}</div>
            <div style={{ fontSize: 22, fontWeight: 700, lineHeight: 1.15, fontVariantNumeric: 'tabular-nums' }}>{data?.total.toLocaleString('es-PE') ?? '–'}</div>
          </div>
          <div className="bit-note" role="status" style={{ maxWidth: 520 }}>{descripcion}</div>
        </div>
      </div>
      {aviso && <div role="status" className="bit-tag mb-3" style={{ fontSize: 15, padding: '6px 12px', width: 'fit-content' }}>{aviso}</div>}

      <div style={{ display: 'grid', gridTemplateColumns: '2fr 1fr 1fr 1fr 1fr 1fr', gap: 10, marginBottom: 12 }}>
        <Campo label="Buscar"><input type="search" className="bit-input w-full" placeholder="Código, nombre, serie, IP, línea, operador…" value={q} onChange={e => setQ(e.target.value)} /></Campo>
        <Campo label="Tipo"><Combo value={filtros.tipo ?? ''} onChange={v => setF({ tipo: String(v), categoriaId: '' })}
          opciones={[{ id: '', texto: 'Todos' }, ...cat.tipos.map(t => ({ id: t.id, texto: t.nombre }))]} /></Campo>
        <Campo label="Categoría"><Combo value={filtros.categoriaId ?? ''} onChange={v => setF({ categoriaId: v === '' ? '' : +v })}
          opciones={[{ id: '', texto: 'Todas' }, ...categoriasFiltro.map(c => ({ id: c.id, texto: c.nombre }))]} /></Campo>
        <Campo label="Sede"><Combo value={filtros.sedeId ?? ''} onChange={v => setF({ sedeId: v === '' ? '' : +v })}
          opciones={[{ id: '', texto: 'Todas' }, ...cat.sedes.map(s => ({ id: s.id, texto: s.nombre }))]} /></Campo>
        <Campo label="Estado"><Combo value={filtros.estado ?? ''} onChange={v => setF({ estado: String(v) })}
          opciones={[{ id: '', texto: 'Todos' }, ...cat.estados.map(s => ({ id: s.id, texto: s.nombre }))]} /></Campo>
        <Campo label="Responsable"><Combo value={filtros.personaId ?? ''} onChange={v => setF({ personaId: v === '' ? '' : +v })}
          opciones={[{ id: '', texto: 'Todos' }, ...personas.map(p => ({ id: p.id, texto: `${p.apellidos} ${p.nombres}`.trim() }))]} /></Campo>
      </div>

      {err && <div role="alert" className="bit-error mb-2">{err}</div>}

      <Tabla columnas={COLUMNAS} encabezados={['Código', 'Nombre', 'Categoría', 'Sede / zona', 'Responsable', 'Estado', '']}>
        {data?.items.map(a => (
          <Fila key={a.id} columnas={COLUMNAS}>
            <div style={{ fontWeight: 700, fontVariantNumeric: 'tabular-nums' }}>{a.codigo}</div>
            <div style={{ overflowWrap: 'anywhere' }}>{a.nombre}<div className="bit-note">{[SERVIDORES.find(s => s.id === a.virtualizacion)?.texto, a.hostId ? `en ${data.hosts[a.hostId] ?? '—'}` : null, a.instaladoEnId ? `instalado en ${data.contenedores[a.instaladoEnId] ?? '—'}` : null, a.numeroLinea, a.operador, a.planTarifario, a.marca, a.modelo, a.serie, a.dominio].filter(Boolean).join(' · ')}</div></div>
            <div>{a.categoria}<div className="bit-note">{cat.tipos.find(t => t.id === a.tipo)?.nombre ?? a.tipo}</div></div>
            <div>{a.sede}<div className="bit-note">{[a.zona, a.zonaTexto].filter(Boolean).join(' · ')}</div></div>
            <div>{a.persona ?? <span className="bit-note">Sin responsable</span>}</div>
            <div>{nombreEstado(a.estado)}
              {a.fechaCompra && <div className="bit-note">{antiguedad(a.fechaCompra)}</div>}
              {garantia(a.garantiaFin) && <div className="bit-note" style={garantia(a.garantiaFin)!.vencida ? { color: 'var(--bad, #e5484d)' } : undefined}>{garantia(a.garantiaFin)!.texto}</div>}
            </div>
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

      {cargando && <CargaMasiva cat={cat} onClose={() => setCargando(false)}
        onCargado={n => { setCargando(false); setPage(1); setVersion(v => v + 1); setAviso(`Se registraron ${n} activos`) }} />}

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
    estado: activo?.estado ?? 'En uso', criticidad: activo?.criticidad ?? 'Media',
    marca: activo?.marca ?? '', modelo: activo?.modelo ?? '', serie: activo?.serie ?? '', hostname: activo?.hostname ?? '',
    ip: activo?.ip ?? '', mac: activo?.mac ?? '', codigoInventario: activo?.codigoInventario ?? '',
    fechaCompra: activo?.fechaCompra?.slice(0, 10) ?? '', garantiaFin: activo?.garantiaFin?.slice(0, 10) ?? '', notas: activo?.notas ?? '',
    costo: activo?.costo != null ? String(activo.costo) : '', moneda: activo?.moneda ?? 'USD',
    centroCosto: activo?.centroCosto ?? '', numeroLinea: activo?.numeroLinea ?? '', planTarifario: activo?.planTarifario ?? '',
    dominio: activo?.dominio ?? '', virtualizacion: activo?.virtualizacion ?? 'Fisico', hostId: activo?.hostId ?? 0,
    instaladoEnId: activo?.instaladoEnId ?? 0, operador: activo?.operador ?? '',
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

  // Cada categoría decide qué campos se ven (Ajustes → Categorías)
  const campos = cat.categorias.find(c => c.id === f.categoriaId)?.campos
  const virtual = !!campos?.includes('virtualizacion') && esVirtual(f.virtualizacion)
  const ver = (id: string) => !!campos?.includes(id) && !(virtual && SOLO_FISICO.includes(id))
  const [hosts, setHosts] = useState<Host[]>([])
  useEffect(() => { inventarioApi.hosts().then(setHosts).catch(() => {}) }, [])
  const [equipos, setEquipos] = useState<Equipo[]>([])
  const [instalados, setInstalados] = useState<Instalado[]>([])
  useEffect(() => { inventarioApi.equipos().then(setEquipos).catch(() => {}) }, [])
  useEffect(() => { if (activo) inventarioApi.instalados(activo.id).then(setInstalados).catch(() => {}) }, [activo])
  // Cada equipo seguido de lo que tiene dentro: router, y debajo su línea
  const enArbol = (padre: number): Instalado[] => instalados.filter(i => i.instaladoEnId === padre).flatMap(i => [i, ...enArbol(i.id)])
  const telefonia = ver('numeroLinea') || ver('plan')
  const obligatorio = (id: string, label: string) => tipo === 'Hardware' && ver(id) ? `${label} *` : label

  // Marca y modelo salen del catálogo; se conserva lo que el activo ya tuviera aunque no esté en él
  const disponibles = cat.modelos.filter(m => m.activo)
  const opciones = (valores: string[], actual: string, vacio: string) => [{ id: '', texto: vacio },
    ...[...new Set([...valores, actual].filter(Boolean))].sort((a, b) => a.localeCompare(b, 'es', { numeric: true })).map(v => ({ id: v, texto: v }))]

  // Vista previa del código al elegir la categoría (solo en altas)
  useEffect(() => {
    if (activo) return
    setCodigo('')
    if (!f.categoriaId) return
    let vigente = true
    inventarioApi.siguienteCodigo(f.categoriaId)
      .then(r => { if (vigente) setCodigo(r.codigo) }).catch(e => { if (vigente) setErr(e.message) })
    return () => { vigente = false }
  }, [activo, f.categoriaId])

  const vistaCodigo = manual && correlativo && codigo
    ? codigo.replace(/-\d+$/, `-${correlativo.padStart(3, '0')}`) : codigo

  const guardar = async () => {
    if (!f.categoriaId) { setErr('Elige la categoría'); return }
    if (!f.sedeId) { setErr('Elige la sede'); return }
    if (tipo === 'Hardware') {
      if (ver('fechaCompra') && !f.fechaCompra) { setErr('En equipos la fecha de compra es obligatoria'); return }
      if (ver('garantiaFin') && !f.garantiaFin) { setErr('En equipos el fin de garantía es obligatorio'); return }
      if (ver('costo') && f.costo === '') { setErr('En equipos el costo es obligatorio'); return }
    }
    if (f.fechaCompra && f.garantiaFin && f.garantiaFin < f.fechaCompra) { setErr('El fin de garantía no puede ser anterior a la compra'); return }
    const o = (s: string) => s.trim() || null
    const completo: ActivoInput = {
      nombre: f.nombre.trim(), categoriaId: f.categoriaId, sedeId: f.sedeId, zonaId: f.zonaId || null, personaId: f.personaId || null,
      estado: f.estado, criticidad: f.criticidad, marca: o(f.marca), modelo: o(f.modelo), serie: o(f.serie), hostname: o(f.hostname),
      ip: o(f.ip), mac: o(f.mac), codigoInventario: o(f.codigoInventario), fechaCompra: f.fechaCompra || null,
      garantiaFin: f.garantiaFin || null, costo: f.costo === '' ? null : +f.costo, moneda: f.moneda, notas: o(f.notas), correlativo: manual && correlativo ? +correlativo : null,
      centroCosto: o(f.centroCosto), numeroLinea: o(f.numeroLinea), planTarifario: o(f.planTarifario),
      dominio: o(f.dominio), virtualizacion: f.virtualizacion, hostId: virtual ? f.hostId || null : null,
      instaladoEnId: f.instaladoEnId || null, operador: o(f.operador),
    }
    // Lo que la categoría oculta no se toca: conserva lo que el activo ya tenía
    const ocultos = Object.fromEntries(cat.campos.filter(c => !ver(c.id)).map(c => {
      const k = ({ zona: 'zonaId', instaladoEn: 'instaladoEnId', responsable: 'personaId', plan: 'planTarifario' } as Record<string, string>)[c.id] ?? c.id
      return [k, activo?.[k as keyof Activo] ?? (k === 'criticidad' ? f.criticidad : null)]
    }))
    if ('virtualizacion' in ocultos) ocultos.hostId = activo?.hostId ?? null
    // Una zona de otra sede no es válida
    if ('zonaId' in ocultos && f.sedeId !== activo?.sedeId) ocultos.zonaId = null
    const cuerpo = { ...completo, ...ocultos } as ActivoInput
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
            onClick={() => { setTipo(t.id); set({ categoriaId: 0 }) }}>{t.nombre} ({t.prefijo})</button>
        ))}
      </div>

      <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr 1fr', gap: 12 }}>
        <Campo label="Categoría"><Combo value={f.categoriaId} onChange={v => {
          const c = cat.categorias.find(x => x.id === +v)
          // La telefonía se factura en soles
          set({ categoriaId: +v, ...(!activo && c ? { moneda: c.campos.includes('plan') ? 'PEN' : 'USD' } : {}) })
        }}
          opciones={[{ id: 0, texto: 'Elige…' }, ...categorias.map(c => ({ id: c.id, texto: `${c.codigo} · ${c.nombre}` }))]} /></Campo>
        <Campo label="Sede"><Combo value={f.sedeId} onChange={v => set({ sedeId: +v, zonaId: 0 })}
          opciones={[{ id: 0, texto: 'Elige…' }, ...sedes.map(s => ({ id: s.id, texto: `${s.codigo} · ${s.nombre}` }))]} /></Campo>
        {(!campos || ver('zona')) && <Campo label="Zona / vía"><Combo value={f.zonaId} disabled={!f.sedeId} onChange={v => set({ zonaId: +v })}
          opciones={[{ id: 0, texto: 'Sin zona' }, ...zonas.map(z => ({ id: z.id, texto: `${z.codigo} · ${z.nombre}` }))]} /></Campo>}
      </div>

      <div style={{ margin: '12px 0', padding: '12px 16px', borderRadius: 14, background: 'rgb(var(--ov) / 0.06)', display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 16, flexWrap: 'wrap' }}>
        <div>
          <div className="bit-label" style={{ marginBottom: 2 }}>Código</div>
          <div style={{ fontSize: 24, fontWeight: 700, letterSpacing: '0.04em', fontVariantNumeric: 'tabular-nums', color: 'var(--tx)' }}>
            {vistaCodigo || <span className="bit-note">Elige la categoría</span>}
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
        <Campo label="Nombre (opcional)" ancho>
          <input className="bit-input w-full" maxLength={150} value={f.nombre} onChange={e => set({ nombre: e.target.value })}
            placeholder={categorias.find(c => c.id === f.categoriaId)?.nombre ?? 'Si se deja vacío, se usa el de la categoría'} />
        </Campo>
        {ver('instaladoEn') && <Campo label="Instalado en"><Combo value={f.instaladoEnId} onChange={v => set({ instaladoEnId: +v })}
          opciones={[{ id: 0, texto: 'Sin indicar' }, ...equipos.filter(e => e.id !== activo?.id).map(e => ({ id: e.id, texto: `${e.nombre} · ${e.codigo}` }))]} /></Campo>}
        {ver('responsable') && <Campo label="Responsable"><Combo value={f.personaId} onChange={v => set({ personaId: +v })}
          opciones={[{ id: 0, texto: 'Sin responsable' }, ...personas.filter(p => p.activo || p.id === activo?.personaId).map(p => ({ id: p.id, texto: `${p.apellidos} ${p.nombres}`.trim() }))]} /></Campo>}
        <Campo label="Estado"><Combo value={f.estado} onChange={v => set({ estado: String(v) })}
          opciones={cat.estados.map(s => ({ id: s.id, texto: s.nombre }))} /></Campo>
        {ver('criticidad') && <Campo label="Criticidad"><Combo value={f.criticidad} onChange={v => set({ criticidad: String(v) })}
          opciones={cat.criticidades.map(s => ({ id: s.id, texto: s.nombre }))} /></Campo>}
        {ver('virtualizacion') && <Campo label="Tipo de servidor"><Combo value={f.virtualizacion} onChange={v => set({ virtualizacion: String(v) })} opciones={SERVIDORES} /></Campo>}
        {virtual && <Campo label="Host físico"><Combo value={f.hostId} onChange={v => set({ hostId: +v })}
          opciones={[{ id: 0, texto: 'Sin indicar' }, ...hosts.filter(h => h.id !== activo?.id).map(h => ({ id: h.id, texto: [h.codigo, h.hostname ?? h.nombre].join(' · ') }))]} /></Campo>}
        {ver('numeroLinea') && <Campo label="N.º de línea">{txt('numeroLinea', 20)}</Campo>}
        {ver('operador') && <Campo label="Operador"><Combo value={f.operador} onChange={v => set({ operador: String(v) })}
          opciones={opciones(OPERADORES, f.operador, 'Sin indicar')} /></Campo>}
        {ver('plan') && <Campo label="Plan tarifario">{txt('planTarifario')}</Campo>}
        {ver('centroCosto') && <Campo label="Centro de costo">{txt('centroCosto', 50)}</Campo>}
        {ver('marca') && <Campo label="Marca"><Combo value={f.marca} onChange={v => set({ marca: String(v), ...(v !== f.marca ? { modelo: '' } : {}) })}
          opciones={opciones(disponibles.map(m => m.marca), f.marca, 'Sin marca')} /></Campo>}
        {ver('modelo') && <Campo label="Modelo"><Combo value={f.modelo} disabled={ver('marca') && !f.marca} onChange={v => set({ modelo: String(v) })}
          opciones={opciones(disponibles.filter(m => !f.marca || m.marca === f.marca).map(m => m.nombre), f.modelo, 'Sin modelo')} /></Campo>}
        {ver('serie') && <Campo label="Número de serie">{txt('serie')}</Campo>}
        {ver('hostname') && <Campo label="Hostname">{txt('hostname')}</Campo>}
        {ver('dominio') && <Campo label="Dominio"><Combo value={f.dominio} onChange={v => set({ dominio: String(v) })}
          opciones={opciones(cat.dominios, f.dominio, 'Sin dominio')} /></Campo>}
        {ver('ip') && <Campo label="Dirección IP">{txt('ip', 45)}</Campo>}
        {ver('mac') && <Campo label="MAC">{txt('mac', 45)}</Campo>}
        {ver('codigoInventario') && <Campo label="Código de inventario">{txt('codigoInventario')}</Campo>}
        {ver('fechaCompra') && <Campo label={obligatorio('fechaCompra', 'Fecha de compra')}>{txt('fechaCompra', 10, 'date')}</Campo>}
        {ver('garantiaFin') && <Campo label={obligatorio('garantiaFin', 'Fin de garantía')}>{txt('garantiaFin', 10, 'date')}</Campo>}
        {ver('costo') && <Campo label={obligatorio('costo', telefonia ? 'Costo sin IGV' : 'Costo')}>
          <div className="flex gap-2">
            <input type="number" min={0} step="0.01" className="bit-input w-full" value={f.costo} onChange={e => set({ costo: e.target.value })} />
            <div style={{ width: 110, flex: '0 0 auto' }}><Combo value={f.moneda} onChange={v => set({ moneda: String(v) })} opciones={[{ id: 'USD', texto: 'USD' }, { id: 'PEN', texto: 'PEN' }]} /></div>
          </div>
          {telefonia && f.costo !== '' && <div className="bit-note">Con IGV (18 %): {(+f.costo * 1.18).toFixed(2)} {f.moneda}</div>}
        </Campo>}
        {(f.fechaCompra || f.garantiaFin) && (
          <div className="bit-note" style={{ gridColumn: '1 / -1' }}>
            {f.fechaCompra && <>Antigüedad: <b>{antiguedad(f.fechaCompra) || '—'}</b></>}
            {f.fechaCompra && f.garantiaFin && ' · '}
            {garantia(f.garantiaFin) && <span style={garantia(f.garantiaFin)!.vencida ? { color: 'var(--bad, #e5484d)' } : undefined}>{garantia(f.garantiaFin)!.texto}</span>}
          </div>
        )}
        <Campo label="Notas" ancho><textarea rows={2} maxLength={1000} className="bit-field sigma-input" value={f.notas} onChange={e => set({ notas: e.target.value })} /></Campo>
      </div>

      {activo && instalados.length > 0 && (
        <div style={{ marginTop: 12 }}>
          <div className="bit-label">Instalado aquí</div>
          {enArbol(activo.id).map(i => (
            <div key={i.id} style={{ padding: '4px 0', paddingLeft: (i.nivel - 1) * 20, color: 'var(--tx)' }}>
              {i.nombre} <span className="bit-note">{[i.categoria, i.codigo, i.numeroLinea, i.operador].filter(Boolean).join(' · ')}</span>
            </div>
          ))}
        </div>
      )}
    </Modal>
  )
}
