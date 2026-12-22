import { ChevronLeftIcon, ChevronRightIcon, EllipsisHorizontalIcon, PlusIcon } from '@heroicons/react/24/outline'
import { useEffect, useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { useAuth } from '../../hooks/useAuth'
import { inventarioApi, type Activo, type ActivoInput, type ArubaPlan, type AtributoDef, type Catalogos, type Clase, type Detalle, type CambioHistorial, type Equipo, type Filtros, type Host, type Instalado, type Monitoreo, type Persona, type TipoRelacion } from '../../api/inventario'
import { CargaMasiva } from './CargaMasiva'
import { antiguedad, Campo, Combo, garantia, Modal } from './comun'

const POR_PAGINA = 20
// Deben coincidir con InventarioReglas (Virtualizaciones y SoloFisico)
const SERVIDORES = [{ id: 'Fisico', texto: 'Físico' }, { id: 'VMware', texto: 'Virtual VMware' }, { id: 'HyperV', texto: 'Virtual Hyper-V' }]
const SOLO_FISICO = ['marca', 'modelo', 'serie', 'codigoInventario', 'fechaCompra', 'garantiaFin', 'costo']
const esVirtual = (v: string) => v === 'VMware' || v === 'HyperV'
const OPERADORES = ['Bitel', 'Claro', 'Entel', 'Movistar']
// [›] · Código · Elemento · Ubicación · Custodio · Estado · Criticidad · [⋯]
const COLUMNAS = '36px 128px minmax(0,2.4fr) minmax(0,1.3fr) minmax(0,1.1fr) 136px 80px 40px'
const ENCABEZADOS = ['', 'Código', 'Elemento', 'Ubicación', 'Custodio', 'Estado', 'Criticidad', '']
// Vista por clase: [›] · Código · Nombre · columnas de la clase · Ubicación · Estado · Criticidad · [⋯]
const columnasClase = (n: number) => `36px 128px minmax(0,1.5fr) repeat(${n}, minmax(0,1fr)) minmax(0,1.2fr) 136px 80px 40px`

// Colores del tema (theme.css): estado con punto y criticidad en texto
const ESTADO_TONO: Record<string, string> = { 'En uso': '--c-ok', 'En stock': '--c-info', 'En reparación': '--c-warn' }
const CRITICIDAD_COLOR: Record<string, string> = { Alta: 'oklch(var(--c-danger))', Media: 'oklch(var(--c-warn))', Baja: 'var(--tx-muted)' }

function EstadoBadge({ estado }: { estado: string }) {
  const tono = ESTADO_TONO[estado]
  return <span className="inv-estado" style={tono
    ? { background: `oklch(var(${tono}) / 0.14)`, color: `oklch(var(${tono}))` }
    : { background: 'rgb(var(--ov) / 0.07)', color: 'var(--tx-muted)' }}>{estado}</span>
}

// Debe coincidir con InventarioReglas.DiasAvisoSuscripcion
const DIAS_AVISO_SUSCRIPCION = 90
// Suscripción de Aruba Central (GreenLake) o licencia de Meraki (atributo suscripcionVence): aviso si vence pronto o ya venció
function avisoSuscripcion(a: Activo): { texto: string; titulo: string; vencida: boolean } | null {
  let vence: unknown
  try { vence = a.atributos ? (JSON.parse(a.atributos) as Record<string, unknown>).suscripcionVence : null } catch { vence = null }
  if (typeof vence !== 'string' || !/^\d{4}-\d{2}-\d{2}/.test(vence) || a.estado === 'Retirado') return null
  const dias = Math.ceil((new Date(`${vence.slice(0, 10)}T00:00:00`).getTime() - new Date().setHours(0, 0, 0, 0)) / 86_400_000)
  if (dias > DIAS_AVISO_SUSCRIPCION) return null
  const fecha = fechaCorta(vence)
  return dias < 0
    ? { texto: 'SUSCRIPCIÓN VENCIDA', titulo: `La suscripción o licencia venció el ${fecha}`, vencida: true }
    : { texto: `SUSCRIPCIÓN ${fecha}`, titulo: `La suscripción o licencia vence en ${dias} día${dias === 1 ? '' : 's'} (${fecha})`, vencida: false }
}

const fechaCorta = (iso: string) => { const [a, m, d] = iso.slice(0, 10).split('-'); return `${d}/${m}/${a}` }

// Valor de un atributo de la clase para un activo de la lista
function valorAtributo(a: Activo, d: AtributoDef, contenedores: Record<number, string>): string | null {
  // "Nombre (CÓDIGO) › punto" → CÓDIGO
  if (d.origen === 'rel') return d.clave === 'instalado_en' && a.instaladoEnId ? /\(([^)]+)\)/.exec(contenedores[a.instaladoEnId] ?? '')?.[1] ?? null : null
  let v: unknown
  if (d.origen === 'col') v = (a as unknown as Record<string, unknown>)[d.clave]
  else { try { v = a.atributos ? (JSON.parse(a.atributos) as Record<string, unknown>)[d.clave] : null } catch { v = null } }
  if (v == null || v === '') return null
  if (d.tipo === 'fecha') return fechaCorta(String(v))
  if (d.tipo === 'bool') return v === true || v === 'true' ? 'Sí' : 'No'
  return String(v)
}

// Filtros y pestaña viven en la URL: se puede recargar o compartir la vista
const CLAVES_URL = { clase: 'clase', q: 'q', categoria: 'categoria', sede: 'sede', estado: 'estado', criticidad: 'criticidad', custodio: 'custodio', alerta: 'alerta', pagina: 'pagina' }

export function Activos({ cat }: { cat: Catalogos }) {
  const [params, setParams] = useSearchParams()
  const leer = (k: string) => params.get(k) ?? ''
  const numero = (k: string): number | '' => (params.get(k) ?? '') === '' ? '' : +params.get(k)!
  const clase: Clase | null = cat.clases.find(c => c.clave === leer(CLAVES_URL.clase)) ?? null
  const filtros: Filtros = {
    q: leer('q'), claseId: clase?.id ?? '', categoriaId: numero('categoria'), sedeId: numero('sede'), estado: leer('estado'),
    criticidad: leer('criticidad'), personaId: numero('custodio'), alerta: leer('alerta'),
    orden: clase ? leer('orden') : '', dir: clase && leer('dir') === 'desc' ? 'desc' : '',
  }
  const page = Math.max(1, +leer('pagina') || 1)
  const clave = JSON.stringify(filtros)

  const setP = (cambios: Record<string, string | number>, volverAPrimera = true) => setParams(p => {
    const n = new URLSearchParams(p)
    for (const [k, v] of Object.entries(cambios)) if (v === '') n.delete(k); else n.set(k, String(v))
    if (volverAPrimera) n.delete('pagina')
    return n
  }, { replace: true })

  const [q, setQ] = useState(leer('q'))
  const [data, setData] = useState<{ total: number; items: Activo[]; hosts: Record<number, string>; contenedores: Record<number, string> } | null>(null)
  const [conteos, setConteos] = useState<{ total: number; porClase: { claseId: number | null; total: number }[] } | null>(null)
  const [personas, setPersonas] = useState<Persona[]>([])
  const [form, setForm] = useState<{ activo: Activo | null } | null>(null)
  const [cargando, setCargando] = useState(false)
  const [version, setVersion] = useState(0)
  const [err, setErr] = useState('')
  const [aviso, setAviso] = useState('')
  const [abiertos, setAbiertos] = useState<Set<number>>(new Set())
  const [detalles, setDetalles] = useState<Record<number, Detalle | 'cargando' | 'error'>>({})
  const [menu, setMenu] = useState<number | null>(null)
  const [confirmar, setConfirmar] = useState<{ id: number; accion: 'retirar' | 'quitar' } | null>(null)
  const [rapida, setRapida] = useState<{ a: Activo; accion: 'estado' | 'custodio' } | null>(null)
  // Selección múltiple para eliminar (solo admin). Se conserva al cambiar de página; se limpia al cambiar los filtros.
  const { user } = useAuth()
  const esAdmin = user?.rol === 'admin'
  const [seleccion, setSeleccion] = useState<Set<number>>(new Set())
  const [confirmarVarios, setConfirmarVarios] = useState(false)
  const [borrando, setBorrando] = useState(false)
  const [nube, setNube] = useState<'aruba' | 'meraki' | null>(null)
  // Estado en vivo (Meraki / Aruba Central) por serie; se refresca cada minuto
  const [enVivo, setEnVivo] = useState<Record<string, { fuente: string; estado?: string; enLinea: boolean; visto?: string }>>({})
  useEffect(() => {
    const cargar = () => { inventarioApi.estadoNube().then(r => setEnVivo(r.porSerie)).catch(() => {}) }
    cargar()
    const id = setInterval(cargar, 60_000)
    return () => clearInterval(id)
  }, [])
  useEffect(() => { setSeleccion(new Set()); setConfirmarVarios(false) }, [clave])

  useEffect(() => { inventarioApi.personas().then(setPersonas).catch(() => {}) }, [])
  // El buscador escribe en la URL con una pausa
  useEffect(() => {
    if (q === leer('q')) return
    const t = setTimeout(() => setP({ q: q.trim() }), 350)
    return () => clearTimeout(t)
  }, [q]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    let vigente = true
    inventarioApi.activos({ ...filtros, page, pageSize: POR_PAGINA })
      .then(d => { if (vigente) { setData(d); setErr('') } })
      .catch(e => { if (vigente) setErr(e.message) })
    return () => { vigente = false }
  }, [clave, page, version]) // eslint-disable-line react-hooks/exhaustive-deps
  // Conteos de las pestañas: mismos filtros, sin la clase
  useEffect(() => {
    let vigente = true
    inventarioApi.conteos(filtros).then(c => { if (vigente) setConteos(c) }).catch(() => {})
    return () => { vigente = false }
  }, [JSON.stringify({ ...filtros, claseId: '' }), version]) // eslint-disable-line react-hooks/exhaustive-deps
  // Tras guardar, el detalle abierto se vuelve a pedir
  useEffect(() => { setDetalles({}); abiertos.forEach(id => cargarDetalle(id)) }, [version]) // eslint-disable-line react-hooks/exhaustive-deps
  // El menú ⋯ se cierra al hacer clic fuera
  useEffect(() => {
    if (menu == null) return
    const cerrar = () => setMenu(null)
    document.addEventListener('mousedown', cerrar)
    return () => document.removeEventListener('mousedown', cerrar)
  }, [menu])

  const cargarDetalle = (id: number) => {
    setDetalles(d => ({ ...d, [id]: 'cargando' }))
    inventarioApi.detalle(id).then(r => setDetalles(d => ({ ...d, [id]: r }))).catch(() => setDetalles(d => ({ ...d, [id]: 'error' })))
  }
  const alternar = (id: number) => setAbiertos(p => {
    const n = new Set(p)
    if (n.has(id)) n.delete(id)
    else { n.add(id); if (!detalles[id] || detalles[id] === 'error') cargarDetalle(id) }
    return n
  })
  const items = data?.items ?? []
  const todosAbiertos = items.length > 0 && items.every(a => abiertos.has(a.id))
  const expandirTodo = () => {
    if (todosAbiertos) { setAbiertos(new Set()); return }
    items.filter(a => !detalles[a.id]).forEach(a => cargarDetalle(a.id))
    setAbiertos(new Set(items.map(a => a.id)))
  }
  // Ir a un CI relacionado: se abre aquí si está en la página; si no, se busca por su código
  const irA = (id: number, codigo: string | null) => {
    setAbiertos(p => new Set(p).add(id))
    if (!detalles[id]) cargarDetalle(id)
    if (items.some(a => a.id === id)) document.getElementById(`ci-${id}`)?.scrollIntoView({ behavior: 'smooth', block: 'center' })
    else if (codigo) { setQ(codigo); setP({ q: codigo, clase: '', categoria: '', estado: 'todos' }) }
  }

  const ejecutar = async () => {
    if (!confirmar) return
    const a = items.find(x => x.id === confirmar.id)
    try {
      if (confirmar.accion === 'retirar') await inventarioApi.retirar(confirmar.id)
      else await inventarioApi.eliminar(confirmar.id)
      setAviso(`${a?.codigo ?? 'El elemento'} ${confirmar.accion === 'retirar' ? 'quedó retirado (se conserva en el historial)' : 'se eliminó del inventario'}`)
      setConfirmar(null); setSeleccion(p => { const n = new Set(p); n.delete(confirmar.id); return n }); setVersion(v => v + 1)
    } catch (e) { setErr((e as Error).message); setConfirmar(null) }
  }

  const marcar = (id: number) => setSeleccion(p => { const n = new Set(p); if (n.has(id)) n.delete(id); else n.add(id); return n })
  const paginaMarcada = items.length > 0 && items.every(a => seleccion.has(a.id))
  const marcarPagina = () => setSeleccion(p => {
    const n = new Set(p)
    items.forEach(a => paginaMarcada ? n.delete(a.id) : n.add(a.id))
    return n
  })
  const eliminarSeleccion = async () => {
    setBorrando(true); setErr('')
    try {
      const r = await inventarioApi.eliminarVarios([...seleccion])
      const omitidos = r.omitidos.length ? ` · No se eliminaron ${r.omitidos.length}: ${r.omitidos.map(o => `${o.codigo} (${o.motivo})`).join('; ')}` : ''
      setAviso(`Se eliminaron ${r.quitados.length} del inventario${omitidos}`)
      setSeleccion(new Set()); setConfirmarVarios(false); setVersion(v => v + 1)
    } catch (e) { setErr((e as Error).message); setConfirmarVarios(false) }
    finally { setBorrando(false) }
  }

  const categoriasFiltro = cat.categorias.filter(c => (!clase || c.claseId === clase.id) && (c.activo || c.id === filtros.categoriaId))
  const nombreEstado = (id: string) => cat.estados.find(e => e.id === id)?.nombre ?? id
  const conteoDe = (claseId: number) => conteos ? conteos.porClase.find(p => p.claseId === claseId)?.total ?? 0 : undefined
  const pestañas = [{ clave: '', nombre: 'Todos', n: conteos?.total }, ...cat.clases.map(c => ({ clave: c.clave, nombre: c.nombre, n: conteoDe(c.id) }))]

  // Atributos 1-3 de la clase para la línea gris bajo el nombre
  const resumen = (a: Activo) => {
    const c = cat.clases.find(x => x.id === a.claseId)
    const defs = (c?.atributos ?? []).filter(d => d.en_lista && d.en_lista <= 3).sort((x, y) => x.en_lista! - y.en_lista!)
    const valores = defs.map(d => valorAtributo(a, d, data?.contenedores ?? {}))
    return [a.categoria, ...valores].filter(Boolean).join(' · ')
  }

  // Columnas propias de la clase elegida (en_lista 1-4)
  const colsClase = clase ? clase.atributos.filter(d => d.en_lista).sort((x, y) => x.en_lista! - y.en_lista!).slice(0, 4) : []
  const columnas = (esAdmin ? '22px ' : '') + (clase ? columnasClase(colsClase.length) : COLUMNAS)
  const ordenar = (k: string) => setP({ orden: k, dir: filtros.orden === k && filtros.dir !== 'desc' ? 'desc' : '' }, true)
  const Orden = ({ k, children }: { k: string; children: string }) => {
    const activo = filtros.orden === k
    return (
      <button onClick={() => ordenar(k)} aria-sort={activo ? (filtros.dir === 'desc' ? 'descending' : 'ascending') : undefined}
        style={{ background: 'none', border: 0, padding: 0, font: 'inherit', letterSpacing: 'inherit', textTransform: 'inherit', textAlign: 'left', cursor: 'pointer',
          color: activo ? 'light-dark(oklch(0.38 0.11 195), oklch(0.85 0.10 195))' : 'inherit' }}>
        {children} <span aria-hidden>{activo ? (filtros.dir === 'desc' ? '↓' : '↑') : '↕'}</span>
      </button>
    )
  }
  const casillaPagina = esAdmin
    ? [<input key="sel" type="checkbox" className="accent-brand w-4 h-4" aria-label="Seleccionar todos los de esta página"
        checked={paginaMarcada} disabled={items.length === 0} onChange={marcarPagina} />]
    : []
  const encabezados = [...casillaPagina, ...(clase
    ? [<span key="x" />, <Orden key="c" k="codigo">Código</Orden>, <Orden key="n" k="nombre">Nombre</Orden>,
       ...colsClase.map(d => <Orden key={d.clave} k={d.clave}>{d.etiqueta}</Orden>),
       <Orden key="u" k="ubicacion">Ubicación</Orden>, <Orden key="e" k="estado">Estado</Orden>, <span key="k">Criticidad</span>, <span key="m" />]
    : ENCABEZADOS.map((h, i) => <span key={i}>{h}</span>))]

  const total = data?.total ?? 0
  const paginas = Math.max(1, Math.ceil(total / POR_PAGINA))
  const descripcion = [
    clase?.nombre,
    filtros.categoriaId ? cat.categorias.find(c => c.id === filtros.categoriaId)?.nombre : '',
    filtros.sedeId ? `en ${cat.sedes.find(s => s.id === filtros.sedeId)?.nombre ?? 'la sede elegida'}` : '',
    filtros.estado === 'todos' ? 'incluye retirados' : filtros.estado ? nombreEstado(filtros.estado) : '',
    filtros.criticidad ? `criticidad ${filtros.criticidad.toLowerCase()}` : '',
    filtros.personaId === 0 ? 'sin custodio' : filtros.personaId ? `a cargo de ${personas.find(p => p.id === filtros.personaId)?.apellidos ?? 'la persona elegida'}` : '',
    filtros.alerta === 'suscripcion' ? `suscripción o licencia por vencer en ${DIAS_AVISO_SUSCRIPCION} días o vencida`
      : filtros.alerta ? ({ revisar: 'por revisar', faltan: 'con datos faltantes' }[filtros.alerta] ?? 'con alertas') + (filtros.estado ? '' : ' (incluye retirados)') : '',
    filtros.q ? `que contienen “${filtros.q}”` : '',
  ].filter(Boolean).join(' · ')

  return (
    <section className="bit-card" style={{ padding: 0, overflow: 'visible' }}>
      <div className="flex flex-wrap items-center justify-between gap-2" style={{ padding: '14px 16px 0' }}>
        <div role="status" className="bit-note">{aviso}</div>
        <div className="flex flex-wrap gap-2">
          {esAdmin && <button className="bit-btn-sec" title="Completa los switches con lo que reportan Aruba Central y HPE GreenLake (serie, MAC, IP, firmware, suscripción) y avisa los que faltan"
            onClick={() => { setAviso(''); setNube('aruba') }}>Traer de Aruba Central</button>}
          {esAdmin && <button className="bit-btn-sec" title="Completa los equipos Meraki (serie, MAC, IP, firmware, vencimiento de licencia) y avisa los que faltan"
            onClick={() => { setAviso(''); setNube('meraki') }}>Traer de Meraki</button>}
          <button className="bit-btn-sec" onClick={() => { setAviso(''); setCargando(true) }}>Carga masiva</button>
          <a className="bit-btn-sec" href={inventarioApi.exportarUrl(filtros)} download
            title={clase ? `Una hoja con las columnas de ${clase.nombre}, con los filtros actuales` : 'Una hoja por clase, con los filtros actuales'}>
            {clase ? `Exportar ${clase.nombre}` : 'Exportar a Excel'}{data ? ` (${total.toLocaleString('es-PE')})` : ''}
          </a>
          <button className="sigma-btn rounded-xl py-2 px-5 font-bold" onClick={() => { setAviso(''); setForm({ activo: null }) }}>
            <PlusIcon className="w-4 h-4 inline-block align-[-3px]" /> Registrar CI
          </button>
        </div>
      </div>

      <div role="tablist" aria-label="Clase de CI" className="flex flex-wrap" style={{ gap: 4, padding: '6px 12px 0', borderBottom: '1px solid var(--line)' }}>
        {pestañas.map(t => (
          <button key={t.clave} role="tab" className="inv-tab" aria-selected={(clase?.clave ?? '') === t.clave}
            onClick={() => setP({ clase: t.clave, categoria: '', orden: '', dir: '' })}>
            {t.nombre}<span className="inv-tab-n">{t.n?.toLocaleString('es-PE') ?? '–'}</span>
          </button>
        ))}
      </div>

      <div style={{ display: 'grid', gridTemplateColumns: '2fr repeat(6, minmax(0, 1fr))', gap: 10, padding: 16, borderBottom: '1px solid var(--line)' }}>
        <Campo label="Buscar"><input type="search" className="bit-input w-full" placeholder={'Código, nombre, marca, modelo, serie, IP, línea, custodio, sede… (palabras combinadas; "frase exacta")'}
          value={q} onChange={e => setQ(e.target.value)} /></Campo>
        <Campo label="Categoría"><Combo value={filtros.categoriaId ?? ''} onChange={v => setP({ categoria: v })}
          opciones={[{ id: '', texto: 'Todas' }, ...categoriasFiltro.map(c => ({ id: c.id, texto: c.nombre }))]} /></Campo>
        <Campo label="Sede"><Combo value={filtros.sedeId ?? ''} onChange={v => setP({ sede: v })}
          opciones={[{ id: '', texto: 'Todas' }, ...cat.sedes.map(s => ({ id: s.id, texto: s.nombre }))]} /></Campo>
        <Campo label="Estado"><Combo value={filtros.estado ?? ''} onChange={v => setP({ estado: v })}
          opciones={[{ id: '', texto: 'Todos' }, ...cat.estados.map(s => ({ id: s.id, texto: s.nombre })),
            // "todos" (incluye retirados) solo llega al abrir un CI por su código; no se ofrece en la lista
            ...(filtros.estado === 'todos' ? [{ id: 'todos', texto: 'Incluye retirados' }] : [])]} /></Campo>
        <Campo label="Criticidad"><Combo value={filtros.criticidad ?? ''} onChange={v => setP({ criticidad: v })}
          opciones={[{ id: '', texto: 'Todas' }, ...cat.criticidades.map(s => ({ id: s.id, texto: s.nombre }))]} /></Campo>
        <Campo label="Custodio"><Combo value={filtros.personaId ?? ''} onChange={v => setP({ custodio: v })}
          opciones={[{ id: '', texto: 'Todos' }, { id: 0, texto: 'Sin asignar' }, ...personas.map(p => ({ id: p.id, texto: `${p.apellidos} ${p.nombres}`.trim() }))]} /></Campo>
        <Campo label="Alertas"><Combo value={filtros.alerta ?? ''} onChange={v => setP({ alerta: v })}
          opciones={[{ id: '', texto: 'Todos' }, { id: 'todas', texto: 'Con alertas' }, { id: 'revisar', texto: 'Por revisar' }, { id: 'faltan', texto: 'Faltan datos' }, { id: 'suscripcion', texto: 'Suscripción por vencer' }]} /></Campo>
      </div>

      {clase && (
        <div className="bit-note" style={{ padding: '9px 16px', borderBottom: '1px solid var(--line)', background: 'light-dark(oklch(0.93 0.045 195 / 0.5), oklch(0.32 0.06 195 / 0.18))' }}>
          <b style={{ color: 'light-dark(oklch(0.38 0.11 195), oklch(0.85 0.10 195))' }}>Vista {clase.nombre}:</b> columnas propias de la clase. Haz clic en un encabezado para ordenar.
        </div>
      )}
      {err && <div role="alert" className="bit-error" style={{ margin: '12px 16px 0' }}>{err}</div>}

      {esAdmin && seleccion.size > 0 && (
        <div role={confirmarVarios ? 'alertdialog' : 'region'} aria-label="Elementos seleccionados" className="flex flex-wrap items-center gap-2"
          style={{ padding: '10px 16px', borderBottom: '1px solid var(--line)', background: 'oklch(var(--c-danger) / 0.07)' }}>
          <b style={{ fontSize: 14 }}>{seleccion.size} seleccionado{seleccion.size === 1 ? '' : 's'}</b>
          {seleccion.size > items.filter(a => seleccion.has(a.id)).length && <span className="bit-note">(incluye otras páginas)</span>}
          <span style={{ flex: 1 }} />
          {confirmarVarios ? <>
            <span className="bit-note">¿Eliminar {seleccion.size}? Dejan de aparecer en el inventario y sus códigos no se reutilizan.</span>
            <button className="bit-btn-sec bit-btn-danger" disabled={borrando} onClick={eliminarSeleccion}>{borrando ? 'Eliminando…' : `Eliminar ${seleccion.size}`}</button>
            <button className="bit-btn-sec" disabled={borrando} onClick={() => setConfirmarVarios(false)}>Cancelar</button>
          </> : <>
            <button className="bit-btn-sec bit-btn-danger" onClick={() => setConfirmarVarios(true)}>Eliminar seleccionados</button>
            <button className="bit-btn-sec" onClick={() => setSeleccion(new Set())}>Quitar selección</button>
          </>}
        </div>
      )}

      <div style={{ padding: '0 12px' }}>
        <div style={{ display: 'grid', gridTemplateColumns: columnas, gap: 12, alignItems: 'center', padding: '10px 4px', fontSize: 12, fontWeight: 600, letterSpacing: '0.07em', textTransform: 'uppercase', color: 'var(--tx-dim)', borderBottom: '1px solid var(--line)' }}>
          {encabezados}
        </div>

        {items.map(a => {
          const abierto = abiertos.has(a.id)
          const claseA = cat.clases.find(c => c.id === a.claseId)
          const custodio = a.persona ?? a.custodioArea
          const det = detalles[a.id]
          return (
            <div key={a.id} id={`ci-${a.id}`} style={{ borderBottom: '1px solid var(--line)', background: abierto ? 'rgb(var(--ov) / 0.025)' : undefined }}>
              <div style={{ display: 'grid', gridTemplateColumns: columnas, gap: 12, alignItems: 'center', padding: '9px 4px', fontSize: 15, color: 'var(--tx)' }}>
                {esAdmin && <input type="checkbox" className="accent-brand w-4 h-4" aria-label={`Seleccionar ${a.codigo}`}
                  checked={seleccion.has(a.id)} onChange={() => marcar(a.id)} />}
                <button className="inv-icon-btn" aria-expanded={abierto} aria-label={`Ver más de ${a.codigo}`} onClick={() => alternar(a.id)}>
                  <ChevronRightIcon aria-hidden style={{ width: 16, height: 16, transform: abierto ? 'rotate(90deg)' : 'none', transition: 'transform .15s' }} />
                </button>
                <div className="inv-mono" style={{ fontWeight: 600, fontSize: 13.5 }}>{a.codigo}</div>
                <div style={{ minWidth: 0 }}>
                  <div className="flex flex-wrap items-center" style={{ gap: 8 }}>
                    <span style={{ fontWeight: 600, overflowWrap: 'anywhere' }}>{a.nombre}</span>
                    {!clase && claseA && <span className="inv-badge">{claseA.nombre}</span>}
                    {a.posibleDuplicado && <span className="inv-badge inv-badge-warn" title="Mismo número de línea o serie que otro registro">REPETIDO</span>}
                    {a.revision.length > 0 && <span className="inv-badge inv-badge-warn" title={a.revision.join('\n')}>POR REVISAR</span>}
                    {(() => {
                      const v = a.serie ? enVivo[a.serie] : undefined
                      if (!v) return null
                      const titulo = `${v.fuente}: ${v.estado ?? 'sin estado'}${v.visto ? ` · visto ${new Date(v.visto).toLocaleString('es-PE')}` : ''}`
                      return v.enLinea
                        ? <span title={titulo} aria-label={titulo} style={{ width: 9, height: 9, borderRadius: '50%', background: 'oklch(var(--c-ok))', display: 'inline-block' }} />
                        : <span className="inv-badge" title={titulo} style={{ color: 'oklch(var(--c-danger))' }}>SIN CONEXIÓN</span>
                    })()}
                    {(() => {
                      const s = avisoSuscripcion(a)
                      return s && <span className="inv-badge inv-badge-warn" title={s.titulo}
                        style={s.vencida ? { color: 'oklch(var(--c-danger))' } : undefined}>{s.texto}</span>
                    })()}
                    {a.pendientes.length > 0 && <span className="inv-badge" style={{ color: 'oklch(var(--c-warn))' }} title={`Falta: ${a.pendientes.join(', ')}`}>FALTAN DATOS</span>}
                  </div>
                  {clase
                    ? <div className="bit-note">{a.categoria}</div>
                    : <div className="bit-note" style={{ whiteSpace: 'nowrap', overflow: 'hidden', textOverflow: 'ellipsis' }} title={resumen(a)}>{resumen(a)}</div>}
                </div>
                {colsClase.map(d => {
                  const v = valorAtributo(a, d, data?.contenedores ?? {})
                  return <div key={d.clave} className="inv-mono" title={v ?? undefined}
                    style={{ minWidth: 0, fontSize: 13, color: v ? 'var(--tx-2)' : 'var(--tx-dim)', whiteSpace: 'nowrap', overflow: 'hidden', textOverflow: 'ellipsis' }}>{v ?? '—'}</div>
                })}
                <div style={{ minWidth: 0 }}>{a.sede}<div className="bit-note" style={{ overflowWrap: 'anywhere' }}>{[a.zona, a.zonaTexto].filter(Boolean).join(' · ')}</div></div>
                {!clase && <div style={{ minWidth: 0, fontSize: 14, color: custodio ? 'var(--tx)' : 'var(--tx-muted)', overflowWrap: 'anywhere' }}>{custodio ?? 'Sin asignar'}</div>}
                <div><EstadoBadge estado={a.estado} /></div>
                <div style={{ fontSize: 14, fontWeight: 600, color: CRITICIDAD_COLOR[a.criticidad] ?? 'var(--tx)' }}>{a.criticidad}</div>
                <div style={{ position: 'relative' }} onMouseDown={e => e.stopPropagation()}>
                  <button className="inv-icon-btn" aria-label={`Acciones para ${a.codigo}`} aria-haspopup="menu" aria-expanded={menu === a.id}
                    style={{ background: 'transparent', boxShadow: 'none' }} onClick={() => setMenu(m => m === a.id ? null : a.id)}>
                    <EllipsisHorizontalIcon aria-hidden style={{ width: 20, height: 20 }} />
                  </button>
                  {menu === a.id && (
                    <div className="inv-menu" role="menu">
                      <button role="menuitem" onClick={() => { setMenu(null); setAviso(''); setForm({ activo: a }) }}>Editar</button>
                      <button role="menuitem" onClick={() => { setMenu(null); setRapida({ a, accion: 'estado' }) }}>Cambiar estado</button>
                      <button role="menuitem" onClick={() => { setMenu(null); setRapida({ a, accion: 'custodio' }) }}>Reasignar custodio</button>
                      {a.estado !== 'Retirado' && <button role="menuitem" onClick={() => { setMenu(null); setConfirmar({ id: a.id, accion: 'retirar' }) }}>Retirar</button>}
                      {esAdmin && <button role="menuitem" onClick={() => { setMenu(null); setConfirmar({ id: a.id, accion: 'quitar' }) }}>Eliminar</button>}
                    </div>
                  )}
                </div>
              </div>

              {confirmar?.id === a.id && (
                <div role="alertdialog" aria-label="Confirmar" className="flex flex-wrap items-center justify-end gap-2" style={{ padding: '0 4px 10px' }}>
                  <span className="bit-note">{confirmar.accion === 'retirar'
                    ? `¿Retirar ${a.codigo}? Se conserva con estado Retirado y deja de verse entre los vigentes.`
                    : `¿Eliminar ${a.codigo}? Deja de aparecer en el inventario y su código no se reutiliza. Si existió y se dio de baja, mejor Retirar.`}</span>
                  <button className="bit-btn-sec bit-btn-danger" onClick={ejecutar}>{confirmar.accion === 'retirar' ? 'Retirar' : 'Eliminar'}</button>
                  <button className="bit-btn-sec" onClick={() => setConfirmar(null)}>Cancelar</button>
                </div>
              )}

              {abierto && (
                <div style={{ padding: '2px 4px 16px 52px' }}>
                  {det === 'cargando' || det === undefined ? <div className="bit-note">Cargando…</div>
                  : det === 'error' ? <div className="bit-error">No se pudo cargar el detalle. <button className="inv-link" onClick={() => cargarDetalle(a.id)}>Reintentar</button></div>
                  : <>
                    <AlertasCI a={a} onRevisado={() => { setAviso(`${a.codigo} quedó revisado`); setVersion(v => v + 1) }} />
                    <DetalleCI d={det} onIr={irA} onEditar={() => { setAviso(''); setForm({ activo: a }) }} />
                  </>}
                </div>
              )}
            </div>
          )
        })}
        {data && total === 0 && <div className="bit-note py-10 text-center">Ningún CI coincide con la búsqueda</div>}
      </div>

      <div className="flex flex-wrap items-center justify-between gap-3" style={{ padding: '12px 16px' }}>
        <div className="bit-note">
          {data ? `Mostrando ${total === 0 ? 0 : (page - 1) * POR_PAGINA + 1}–${Math.min(page * POR_PAGINA, total)} de ${total.toLocaleString('es-PE')} elementos` : 'Cargando…'}
          {descripcion && ` · ${descripcion}`}
        </div>
        <div className="flex items-center gap-3">
          {items.length > 0 && <button className="bit-btn-sec" onClick={expandirTodo}>{todosAbiertos ? 'Contraer todo' : 'Expandir todo'}</button>}
          {total > POR_PAGINA && <>
            <button className="bit-btn-sec" disabled={page <= 1} onClick={() => setP({ pagina: page - 1 }, false)}><ChevronLeftIcon className="w-4 h-4 inline-block align-[-3px]" /> Anterior</button>
            <span className="bit-note">Página {page} de {paginas}</span>
            <button className="bit-btn-sec" disabled={page >= paginas} onClick={() => setP({ pagina: page + 1 }, false)}>Siguiente <ChevronRightIcon className="w-4 h-4 inline-block align-[-3px]" /></button>
          </>}
        </div>
      </div>

      {cargando && <CargaMasiva cat={cat} claseInicial={clase?.id ?? 0} onClose={() => setCargando(false)}
        onCargado={n => { setCargando(false); setP({}); setVersion(v => v + 1); setAviso(`Se registraron ${n} activos`) }} />}

      {nube && <SincronizarNube fuente={nube} onClose={() => setNube(null)} onListo={m => { setNube(null); setAviso(m); setVersion(v => v + 1) }} />}

      {rapida?.accion === 'estado' && <CambiarEstado a={rapida.a} cat={cat} onClose={() => setRapida(null)}
        onListo={m => { setRapida(null); setAviso(m); setVersion(v => v + 1) }} />}
      {rapida?.accion === 'custodio' && <Reasignar a={rapida.a} cat={cat} personas={personas} onClose={() => setRapida(null)}
        onListo={m => { setRapida(null); setAviso(m); setVersion(v => v + 1) }} />}

      {form && <FormActivo cat={cat} personas={personas} activo={form.activo} onClose={() => setForm(null)}
        onGuardado={codigo => { setForm(null); setVersion(v => v + 1); setAviso(codigo ? `Registrado con el código ${codigo}` : 'Cambios guardados') }} />}
    </section>
  )
}

// Qué falta o qué revisar. Desaparece al corregir el dato; "Marcar revisado" cierra el aviso si el dato estaba bien
function AlertasCI({ a, onRevisado }: { a: Activo; onRevisado: () => void }) {
  const [err, setErr] = useState('')
  const [guardando, setGuardando] = useState(false)
  if (a.revision.length === 0 && a.pendientes.length === 0) return null
  const revisar = async () => {
    setGuardando(true)
    try { await inventarioApi.marcarRevisado(a.id); onRevisado() }
    catch (e) { setErr((e as Error).message) } finally { setGuardando(false) }
  }
  return (
    <div className="inv-card" style={{ marginBottom: 12, background: 'oklch(var(--c-warn) / 0.10)' }}>
      {a.revision.map(n => <div key={n} style={{ fontSize: '.9rem', color: 'var(--tx)' }}><b>Por revisar:</b> {n}</div>)}
      {a.pendientes.length > 0 && <div style={{ fontSize: '.9rem', color: 'var(--tx)' }}><b>Faltan datos:</b> {a.pendientes.join(', ')}. Complétalos en Editar y la alerta se quita.</div>}
      {a.revision.length > 0 && <div><button className="bit-btn-sec" disabled={guardando} onClick={revisar}>Marcar revisado</button></div>}
      {err && <div role="alert" className="bit-error">{err}</div>}
    </div>
  )
}

// "Ver más": atributos de la clase, relaciones (directas e inversas) y ciclo de vida
function DetalleCI({ d, onIr, onEditar }: { d: Detalle; onIr: (id: number, codigo: string | null) => void; onEditar: () => void }) {
  const [verHistorial, setVerHistorial] = useState(false)
  const c = d.ciclo
  const ciclo: [string, string | null][] = [
    ['Adquisición', c.adquisicion], ['Garantía hasta', c.garantiaHasta], ['Alta en inventario', c.alta],
    ['Último cambio', [c.ultimoCambio.texto, c.ultimoCambio.fecha, c.ultimoCambio.usuario].filter(Boolean).join(' · ')],
    ['Incidencias abiertas', c.incidenciasAbiertas == null ? null : String(c.incidenciasAbiertas)],
  ]
  return (
    <div className="flex flex-col" style={{ gap: 12 }}>
      <div style={{ display: 'grid', gridTemplateColumns: `repeat(${d.monitoreo ? 4 : 3}, minmax(0, 1fr))`, gap: 12 }}>
        <div className="inv-card">
          <div className="inv-card-titulo">Atributos{d.clase ? ` · ${d.clase}` : ''}</div>
          {d.atributos.length === 0 && <div className="bit-note">Sin atributos registrados</div>}
          {d.atributos.map(x => (
            <div key={x.clave} className="inv-par"><span>{x.etiqueta}</span><span className="inv-mono" style={{ fontSize: '.85rem' }}>{x.valor ?? '—'}</span></div>
          ))}
        </div>
        <div className="inv-card">
          <div className="inv-card-titulo">Relaciones</div>
          {d.relaciones.length === 0 && <div className="bit-note">Sin relaciones</div>}
          {d.relaciones.map((r, i) => (
            <div key={i} style={{ display: 'flex', flexDirection: 'column', gap: 2, fontSize: '.88rem' }}>
              <span style={{ color: 'var(--tx-muted)' }}>{r.etiqueta}</span>
              {r.id != null
                ? <button className="inv-link" onClick={() => onIr(r.id!, r.codigo)}>{[r.codigo, r.nombre].filter(Boolean).join(' · ')}{r.texto && <span className="bit-note"> · {r.texto}</span>}</button>
                : <span>{r.nombre}</span>}
            </div>
          ))}
        </div>
        <div className="inv-card">
          <div className="inv-card-titulo">Ciclo de vida</div>
          {ciclo.map(([k, v]) => <div key={k} className="inv-par"><span>{k}</span><span>{v || '—'}</span></div>)}
        </div>
        {d.monitoreo && <TarjetaMonitoreo m={d.monitoreo} />}
      </div>
      {d.notas && <div className="bit-note"><b>Notas:</b> {d.notas}</div>}
      <div className="flex flex-wrap gap-2">
        <button className="bit-btn-sec" onClick={onEditar}>Editar</button>
        <button className="bit-btn-sec" aria-expanded={verHistorial} onClick={() => setVerHistorial(v => !v)}>{verHistorial ? 'Ocultar historial' : 'Historial de cambios'}</button>
      </div>
      {verHistorial && <HistorialCI id={d.id} />}
    </div>
  )
}

// Mismos colores que la pantalla Postes SOS: verde operativo, ámbar dudoso, rojo sin comunicación
const TONO_POSTE: Record<string, string> = {
  ACTIVO: '--c-ok', ACTIVO_SIN_SMS: '--c-info', VIVO_SIN_SMS: '--c-info', NO_CONFIRMADO: '--c-warn', VERIFICANDO: '--c-warn', SIN_COMUNICACION: '--c-danger',
}
const hace = (min: number | null | undefined) => min == null ? '' : min < 60 ? `hace ${min} min` : min < 2880 ? `hace ${Math.round(min / 60)} h` : `hace ${Math.round(min / 1440)} días`
const fechaHora = (iso: string | null | undefined) => iso ? new Date(iso).toLocaleString('es-PE', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' }) : null

function TarjetaMonitoreo({ m }: { m: Monitoreo }) {
  const tono = m.estado && m.activo ? TONO_POSTE[m.estado] : undefined
  return (
    <div className="inv-card">
      <div className="inv-card-titulo">Monitoreo{m.poste != null ? ` · Poste SOS ${m.poste}` : ''}</div>
      {m.poste != null && <>
        <div className="inv-par"><span>Estado</span>
          <span style={{ fontWeight: 600, color: tono ? `oklch(var(${tono}))` : 'var(--tx-muted)' }}>{m.estadoTexto}</span></div>
        <div className="inv-par"><span>Último SMS</span><span>{m.ultimoSms ? `${fechaHora(m.ultimoSms)} · ${hace(m.minSinSms)}` : 'Nunca'}</span></div>
        <div className="inv-par"><span>Señal</span><span>{m.senal ?? '—'}</span></div>
        <div className="inv-par"><span>Batería</span><span>{m.bateria != null ? `${m.bateria} V` : '—'}{m.batMin != null && m.batMax != null ? ` (${m.batMin}–${m.batMax})` : ''}</span></div>
        <div className="inv-par"><span>Última llamada</span>
          <span>{m.llamadaFecha ? `${fechaHora(m.llamadaFecha)} · ${m.llamadaOk ? 'contestó' : 'sin respuesta'}` : '—'}</span></div>
        <div className="inv-par"><span>Teléfono</span><span className="inv-mono" style={{ fontSize: '.85rem' }}>{m.telefonoPoste ?? '—'}</span></div>
      </>}
      {m.aviso && <div style={{ fontSize: '.85rem', color: 'oklch(var(--c-warn))' }}>{m.aviso}</div>}
      <Link to="/postes-sos" className="inv-link" style={{ fontSize: '.85rem' }}>Ver en Postes SOS</Link>
    </div>
  )
}

// Relaciones adicionales (depende de, conecta a, licencia asignada…). Se guardan al instante.
function Relaciones({ activoId }: { activoId: number }) {
  const [rels, setRels] = useState<Detalle['relaciones']>([])
  const [tipos, setTipos] = useState<TipoRelacion[]>([])
  const [cis, setCis] = useState<Equipo[]>([])
  const [nueva, setNueva] = useState({ tipo: '', destinoId: 0, texto: '' })
  const [err, setErr] = useState('')
  const cargar = () => inventarioApi.detalle(activoId).then(d => setRels(d.relaciones.filter(x => x.relacionId != null))).catch(e => setErr(e.message))
  useEffect(() => {
    cargar()
    inventarioApi.tiposRelacion().then(setTipos).catch(() => {})
    inventarioApi.opcionesActivos().then(setCis).catch(() => {})
  }, [activoId]) // eslint-disable-line react-hooks/exhaustive-deps
  const agregar = async () => {
    if (!nueva.tipo) { setErr('Elige el tipo de relación'); return }
    try {
      await inventarioApi.agregarRelacion(activoId, nueva.tipo, nueva.destinoId || null, nueva.destinoId ? null : nueva.texto.trim() || null)
      setNueva({ tipo: nueva.tipo, destinoId: 0, texto: '' }); setErr(''); cargar()
    } catch (e) { setErr((e as Error).message) }
  }
  const quitar = async (id: number) => {
    try { await inventarioApi.quitarRelacion(activoId, id); cargar() } catch (e) { setErr((e as Error).message) }
  }
  return (
    <fieldset style={{ marginTop: 14 }}>
      <legend className="bit-label">Otras relaciones <span style={{ textTransform: 'none', letterSpacing: 0, fontWeight: 400 }}>(se guardan al instante; "Instalado en" va arriba)</span></legend>
      {rels.map(x => (
        <div key={x.relacionId} className="flex items-center justify-between gap-2" style={{ padding: '4px 0', fontSize: '.9rem', color: 'var(--tx)' }}>
          <span><span className="bit-note">{x.etiqueta}:</span> {[x.codigo, x.nombre].filter(Boolean).join(' · ')}</span>
          <button type="button" className="bit-btn-sec" onClick={() => quitar(x.relacionId!)}>Quitar</button>
        </div>
      ))}
      <div style={{ display: 'grid', gridTemplateColumns: '1fr 1.6fr auto', gap: 10, alignItems: 'end', marginTop: 6 }}>
        <Campo label="Tipo"><Combo value={nueva.tipo} onChange={v => setNueva(n => ({ ...n, tipo: String(v) }))}
          opciones={[{ id: '', texto: 'Elige…' }, ...tipos.map(t => ({ id: t.clave, texto: t.directo }))]} /></Campo>
        {nueva.destinoId || !nueva.texto
          ? <Campo label="CI relacionado"><Combo value={nueva.destinoId} onChange={v => setNueva(n => ({ ...n, destinoId: +v }))}
              opciones={[{ id: 0, texto: 'Busca por código o nombre…' }, ...cis.filter(c => c.id !== activoId).map(c => ({ id: c.id, texto: `${c.codigo} · ${c.nombre}` }))]} /></Campo>
          : null}
        <button type="button" className="bit-btn-sec" onClick={agregar}>Agregar</button>
      </div>
      {!nueva.destinoId && (
        <div style={{ marginTop: 8 }}>
          <Campo label="…o algo que aún no es CI (texto libre)"><input className="bit-input w-full" maxLength={150} value={nueva.texto}
            placeholder="Ej.: Servicio de cobro de peaje · Virú" onChange={e => setNueva(n => ({ ...n, texto: e.target.value }))} /></Campo>
        </div>
      )}
      {err && <div role="alert" className="bit-error mt-2">{err}</div>}
    </fieldset>
  )
}

const ACCION: Record<string, string> = { alta: 'Alta', edicion: 'Edición', cambio_estado: 'Cambio de estado', reasignacion: 'Reasignación', retiro: 'Retiro' }
const ETIQUETA_CAMPO: Record<string, string> = {
  nombre: 'Nombre', categoria: 'Categoría', sede: 'Sede', zona: 'Zona', ubicacion: 'Ubicación', custodio: 'Responsable', custodioArea: 'Área custodia',
  estado: 'Estado', criticidad: 'Criticidad', marca: 'Marca', modelo: 'Modelo', serie: 'Serie', hostname: 'Hostname', ip: 'IP', mac: 'MAC',
  codigoInventario: 'Código de inventario', fechaCompra: 'Fecha de compra', garantiaFin: 'Fin de garantía', costo: 'Costo', moneda: 'Moneda',
  notas: 'Notas', dominio: 'Dominio', virtualizacion: 'Tipo de servidor', host: 'Host', centroCosto: 'Centro de costo', numeroLinea: 'Número',
  plan: 'Plan', instaladoEn: 'Instalado en', operador: 'Operador', origen: 'Origen', motivo: 'Motivo',
}
function HistorialCI({ id }: { id: number }) {
  const [filas, setFilas] = useState<CambioHistorial[] | null>(null)
  useEffect(() => { inventarioApi.historial(id).then(setFilas).catch(() => setFilas([])) }, [id])
  if (!filas) return <div className="bit-note">Cargando historial…</div>
  if (filas.length === 0) return <div className="bit-note">Sin cambios registrados todavía (el historial empezó con la CMDB).</div>
  return (
    <div className="inv-card" style={{ gap: 10 }}>
      <div className="inv-card-titulo">Historial de cambios</div>
      {filas.map(h => {
        let cambios: [string, (string | null)[]][] = []
        try { cambios = Object.entries(h.detalle ? JSON.parse(h.detalle) as Record<string, (string | null)[]> : {}) } catch { /* detalle libre */ }
        return (
          <div key={h.id} style={{ fontSize: '.88rem', color: 'var(--tx)', borderTop: '1px solid var(--line)', paddingTop: 8 }}>
            <div><b>{ACCION[h.accion] ?? h.accion}</b> <span className="bit-note">· {fechaHora(h.fecha)} · {h.usuario}</span></div>
            {cambios.map(([k, [a, b]]) => {
              const campo = k.startsWith('atributos.') ? k.slice(10) : k.startsWith('relacion.') ? `Relación (${k.slice(9).replace('_', ' ')})` : ETIQUETA_CAMPO[k] ?? k
              return <div key={k} className="bit-note">{campo}: {a ?? '—'} → <span style={{ color: 'var(--tx)' }}>{b ?? '—'}</span></div>
            })}
          </div>
        )
      })}
    </div>
  )
}

// Acciones rápidas del menú ⋯
const CAMPO_ARUBA: Record<string, string> = {
  marca: 'Marca', modelo: 'Modelo', hostname: 'Hostname', serie: 'Serie', mac: 'MAC', ip: 'IP', 'atributos.firmware': 'Firmware',
  garantiaFin: 'Fin de garantía', fechaCompra: 'Fecha de compra (fabricación)', 'atributos.fabricacion': 'Fabricación',
  'atributos.numeroParte': 'N.º de pieza', 'atributos.suscripcion': 'Suscripción', 'atributos.suscripcionVence': 'Vence suscripción',
}

// Vista previa de lo que Aruba Central o Meraki cambian en el inventario; se aplica con APLICAR. Lo que no está en el inventario solo se avisa
function SincronizarNube({ fuente, onClose, onListo }: { fuente: 'aruba' | 'meraki'; onClose: () => void; onListo: (m: string) => void }) {
  const nombre = fuente === 'aruba' ? 'Aruba Central' : 'Meraki'
  const [plan, setPlan] = useState<ArubaPlan | null>(null)
  const [err, setErr] = useState('')
  const [guardando, setGuardando] = useState(false)
  useEffect(() => {
    (fuente === 'aruba' ? inventarioApi.arubaVistaPrevia() : inventarioApi.merakiVistaPrevia()).then(setPlan).catch(e => setErr((e as Error).message))
  }, [fuente])
  const nada = !!plan && plan.actualizar.length === 0
  const aplicar = async () => {
    if (!plan || nada) { onClose(); return }
    setGuardando(true)
    try {
      const r = await (fuente === 'aruba' ? inventarioApi.arubaSincronizar() : inventarioApi.merakiSincronizar())
      onListo(`${nombre}: ${r.actualizados} CI actualizados${r.noEstan ? ` · ${r.noEstan} equipos de ${nombre} no están en el inventario (regístralos a mano)` : ''}`)
    } catch (e) { setErr((e as Error).message) } finally { setGuardando(false) }
  }
  const subtitulo = { fontWeight: 700, fontSize: 14, margin: '14px 0 4px', color: 'var(--tx)' } as const
  const fila = { padding: '6px 0', borderBottom: '1px solid var(--line)', fontSize: 14 } as const
  return (
    <Modal titulo={`Traer datos de ${nombre}`} onClose={onClose} onGuardar={aplicar} guardando={guardando} error={err} textoGuardar={nada ? 'CERRAR' : 'APLICAR'}>
      {!plan ? (!err && <div className="bit-note">Leyendo {nombre}…</div>) : <>
        <div className="bit-note">
          {plan.total} equipos en {nombre} · <b>{plan.actualizar.length}</b> CI por actualizar · {plan.sinCambios} ya al día · <b>{plan.noEstan.length}</b> no están en el inventario.
          Marca, modelo y hostname solo se llenan si están vacíos; serie, MAC, IP, firmware y el vencimiento de la suscripción o licencia siguen a {nombre}. Cada cambio queda en el historial del CI.
        </div>
        {plan.greenlake && <div className="bit-note mt-1">
          {!plan.greenlake.configurado ? 'HPE GreenLake sin configurar: no se traen garantía, fabricación ni suscripción (Admin → Configuración → Aruba Central).'
            : plan.greenlake.error ? <span style={{ color: 'oklch(var(--c-warn))' }}>GreenLake: {plan.greenlake.error}. Se trae solo lo de Aruba.</span>
            : `HPE GreenLake: ${plan.greenlake.dispositivos} dispositivos · garantía y suscripción siguen a GreenLake; la fecha de compra se llena con la de fabricación solo si está vacía.`}
        </div>}
        {plan.actualizar.length > 0 && <>
          <div style={subtitulo}>Por actualizar</div>
          <div style={{ maxHeight: 320, overflowY: 'auto' }}>
            {plan.actualizar.map(x => (
              <div key={x.id} style={fila}>
                <b className="inv-mono">{x.codigo}</b> {x.nombre} <span className="bit-note">(une por {x.por})</span>
                <div className="bit-note" style={{ overflowWrap: 'anywhere' }}>
                  {Object.entries(x.cambios).map(([k, [antes, despues]]) => `${CAMPO_ARUBA[k] ?? k}: ${antes || '—'} → ${despues}`).join(' · ')}
                </div>
              </div>
            ))}
          </div>
        </>}
        {plan.noEstan.length > 0 && <>
          <div style={subtitulo}>En {nombre} pero no en el inventario (regístralos con «Registrar CI»)</div>
          {plan.noEstan.map(x => (
            <div key={x.serial} style={fila}>
              <b>{x.nombre ?? x.serial}</b> <span className="bit-note">{[x.sede, x.modelo, x.ip, `serie ${x.serial}`, x.mac && `MAC ${x.mac}`].filter(Boolean).join(' · ')}</span>
            </div>
          ))}
        </>}
      </>}
    </Modal>
  )
}

function CambiarEstado({ a, cat, onClose, onListo }: { a: Activo; cat: Catalogos; onClose: () => void; onListo: (m: string) => void }) {
  const [estado, setEstado] = useState(a.estado)
  const [err, setErr] = useState('')
  const [guardando, setGuardando] = useState(false)
  const guardar = async () => {
    setGuardando(true)
    try { await inventarioApi.cambiarEstado(a.id, estado); onListo(`${a.codigo}: estado ${estado}`) }
    catch (e) { setErr((e as Error).message) } finally { setGuardando(false) }
  }
  return (
    <Modal titulo={`Cambiar estado · ${a.codigo}`} onClose={onClose} onGuardar={guardar} guardando={guardando} error={err}>
      <Campo label="Estado"><Combo value={estado} onChange={v => setEstado(String(v))} opciones={cat.estados.map(s => ({ id: s.id, texto: s.nombre }))} /></Campo>
      {estado === 'Retirado' && <div className="bit-note mt-2">Retirar conserva el registro y lo oculta de los vigentes.</div>}
    </Modal>
  )
}
function Reasignar({ a, cat, personas, onClose, onListo }: { a: Activo; cat: Catalogos; personas: Persona[]; onClose: () => void; onListo: (m: string) => void }) {
  const [personaId, setPersonaId] = useState(a.personaId ?? 0)
  const [area, setArea] = useState(a.custodioArea ?? '')
  const [err, setErr] = useState('')
  const [guardando, setGuardando] = useState(false)
  const guardar = async () => {
    setGuardando(true)
    try { await inventarioApi.reasignar(a.id, personaId || null, personaId ? null : area || null); onListo(`${a.codigo}: custodio actualizado`) }
    catch (e) { setErr((e as Error).message) } finally { setGuardando(false) }
  }
  return (
    <Modal titulo={`Reasignar custodio · ${a.codigo}`} onClose={onClose} onGuardar={guardar} guardando={guardando} error={err}>
      <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12 }}>
        <Campo label="Persona"><Combo value={personaId} onChange={v => setPersonaId(+v)}
          opciones={[{ id: 0, texto: 'Ninguna (área o sin asignar)' }, ...personas.filter(p => p.activo || p.id === a.personaId).map(p => ({ id: p.id, texto: `${p.apellidos} ${p.nombres}`.trim() }))]} /></Campo>
        {!personaId && <Campo label="Área custodia"><Combo value={area} onChange={v => setArea(String(v))}
          opciones={[{ id: '', texto: 'Sin asignar' }, ...cat.areas.filter(x => x.activo || x.nombre === area).map(x => ({ id: x.nombre, texto: x.nombre }))]} /></Campo>}
      </div>
    </Modal>
  )
}

function FormActivo({ cat, personas, activo, onClose, onGuardado }: {
  cat: Catalogos; personas: Persona[]; activo: Activo | null; onClose: () => void; onGuardado: (codigo?: string) => void
}) {
  // Primero la clase (Cómputo, Red…); la categoría define el tipo y el prefijo del código
  const sinClase = cat.categorias.some(c => c.claseId == null && c.activo)
  const [claseId, setClaseId] = useState<number>(activo
    ? cat.categorias.find(c => c.id === activo.categoriaId)?.claseId ?? 0
    : cat.clases[0]?.id ?? 0)
  const [attrs, setAttrs] = useState<Record<string, string>>(() => {
    try { return Object.fromEntries(Object.entries(activo?.atributos ? JSON.parse(activo.atributos) as Record<string, unknown> : {}).map(([k, v]) => [k, String(v)])) }
    catch { return {} }
  })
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
    zonaTexto: activo?.zonaTexto ?? '', custodioArea: activo?.custodioArea ?? '',
  })
  const [codigo, setCodigo] = useState(activo?.codigo ?? '')
  const [manual, setManual] = useState(false)
  const [correlativo, setCorrelativo] = useState('')
  const [err, setErr] = useState('')
  const [guardando, setGuardando] = useState(false)

  const set = (p: Partial<typeof f>) => { setF(x => ({ ...x, ...p })); setErr('') }
  const txt = (campo: keyof typeof f, max = 100, type = 'text') =>
    <input type={type} className="bit-input w-full" maxLength={max} value={f[campo] as string} onChange={e => set({ [campo]: e.target.value })} />

  const categorias = cat.categorias.filter(c => (claseId ? c.claseId === claseId : c.claseId == null) && (c.activo || c.id === activo?.categoriaId))
  const categoria = cat.categorias.find(c => c.id === f.categoriaId)
  const tipo = categoria?.tipo ?? ''
  const prefijo = (c: { tipo: string; codigo: string }) => `${cat.tipos.find(t => t.id === c.tipo)?.prefijo ?? c.tipo}-${c.codigo}`
  const sedes = cat.sedes.filter(s => s.activo || s.id === activo?.sedeId)
  const zonas = cat.zonas.filter(z => z.sedeId === f.sedeId && (z.activo || z.id === activo?.zonaId))

  // Se ven los campos que la categoría pide (Ajustes → Categorías) y, además, todos los atributos de su clase
  const campos = categoria?.campos
  const defClase = cat.clases.find(k => k.id === categoria?.claseId)?.atributos ?? []
  const CAMPO_DE: Record<string, string> = { planTarifario: 'plan', instalado_en: 'instaladoEn' }
  const deClase = new Set(defClase.filter(d => d.origen !== 'json').map(d => CAMPO_DE[d.clave] ?? d.clave))
  const atributosJson = defClase.filter(d => d.origen === 'json').sort((a, b) => (a.orden ?? 99) - (b.orden ?? 99))
  const virtual = !!campos?.includes('virtualizacion') && esVirtual(f.virtualizacion)
  const ver = (id: string) => (!!campos?.includes(id) || deClase.has(id)) && !(virtual && SOLO_FISICO.includes(id))
  const [hosts, setHosts] = useState<Host[]>([])
  useEffect(() => { inventarioApi.hosts().then(setHosts).catch(() => {}) }, [])
  const [equipos, setEquipos] = useState<Equipo[]>([])
  const [instalados, setInstalados] = useState<Instalado[]>([])
  useEffect(() => { inventarioApi.equipos().then(setEquipos).catch(() => {}) }, [])
  useEffect(() => { if (activo) inventarioApi.instalados(activo.id).then(setInstalados).catch(() => {}) }, [activo])
  // Cada equipo seguido de lo que tiene dentro: router, y debajo su línea
  const enArbol = (padre: number): Instalado[] => instalados.filter(i => i.instaladoEnId === padre).flatMap(i => [i, ...enArbol(i.id)])
  const telefonia = ver('numeroLinea') || ver('plan')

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
      // Se envían siempre (vacío = borrar): el backend conserva el valor solo si el campo no llega
      zonaTexto: f.zonaTexto.trim(), custodioArea: f.personaId ? null : f.custodioArea.trim(),
      atributos: Object.fromEntries(atributosJson.map(d => [d.clave, attrs[d.clave] ?? ''])),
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
      <div className="bit-label">Clase</div>
      <div className="flex flex-wrap gap-2 mb-3">
        {[...cat.clases.map(k => ({ id: k.id, nombre: k.nombre })), ...(sinClase ? [{ id: 0, nombre: 'Sin clase' }] : [])].map(k => (
          <button key={k.id} type="button" className="bit-chip" aria-pressed={claseId === k.id}
            onClick={() => { setClaseId(k.id); set({ categoriaId: 0 }) }}>{k.nombre}</button>
        ))}
      </div>

      <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr 1fr', gap: 12 }}>
        <Campo label="Categoría"><Combo value={f.categoriaId} onChange={v => {
          const c = cat.categorias.find(x => x.id === +v)
          // La telefonía se factura en soles
          set({ categoriaId: +v, ...(!activo && c ? { moneda: c.campos.includes('plan') ? 'PEN' : 'USD' } : {}) })
        }}
          opciones={[{ id: 0, texto: categorias.length ? 'Elige…' : 'Esta clase no tiene categorías' }, ...categorias.map(c => ({ id: c.id, texto: `${prefijo(c)} · ${c.nombre}` }))]} /></Campo>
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
        <Campo label="Ubicación (km, vía, ambiente…)"><input className="bit-input w-full" maxLength={120} value={f.zonaTexto}
          placeholder="km 440+000 · S-N, Vía 3, Sala de equipos…" onChange={e => set({ zonaTexto: e.target.value })} /></Campo>
        {ver('responsable') && !f.personaId && <Campo label="Área custodia"><Combo value={f.custodioArea} onChange={v => set({ custodioArea: String(v) })}
          opciones={opciones(cat.areas.filter(a => a.activo).map(a => a.nombre), f.custodioArea, 'Sin área')} /></Campo>}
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
        {ver('fechaCompra') && <Campo label="Fecha de compra">{txt('fechaCompra', 10, 'date')}</Campo>}
        {ver('garantiaFin') && <Campo label="Fin de garantía">{txt('garantiaFin', 10, 'date')}</Campo>}
        {ver('costo') && <Campo label={telefonia ? 'Costo sin IGV' : 'Costo'}>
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
        {tipo === 'Hardware' && !virtual && <div className="bit-note" style={{ gridColumn: '1 / -1' }}>Puedes guardar sin serie, compra, garantía o costo: queda con la alerta “Faltan datos” hasta completarlos.</div>}
        <Campo label="Notas" ancho><textarea rows={2} maxLength={1000} className="bit-field sigma-input" value={f.notas} onChange={e => set({ notas: e.target.value })} /></Campo>
      </div>

      {atributosJson.length > 0 && (
        <fieldset style={{ marginTop: 14 }}>
          <legend className="bit-label">Atributos · {cat.clases.find(k => k.id === categoria?.claseId)?.nombre}</legend>
          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr 1fr', gap: 12 }}>
            {atributosJson.map(d => {
              const v = attrs[d.clave] ?? ''
              const poner = (x: string) => { setAttrs(a => ({ ...a, [d.clave]: x })); setErr('') }
              return (
                <Campo key={d.clave} label={d.etiqueta}>
                  {d.tipo === 'lista' ? <Combo value={v} onChange={x => poner(String(x))} opciones={opciones(d.opciones ?? [], v, 'Sin indicar')} />
                  : d.tipo === 'bool' ? <Combo value={v} onChange={x => poner(String(x))} opciones={[{ id: '', texto: 'Sin indicar' }, { id: 'true', texto: 'Sí' }, { id: 'false', texto: 'No' }]} />
                  : <input className="bit-input w-full" maxLength={200} value={d.tipo === 'fecha' ? v.slice(0, 10) : v}
                      type={d.tipo === 'numero' ? 'number' : d.tipo === 'fecha' ? 'date' : 'text'} step={d.tipo === 'numero' ? 'any' : undefined}
                      onChange={e => poner(e.target.value)} />}
                </Campo>
              )
            })}
          </div>
        </fieldset>
      )}

      {activo && <Relaciones activoId={activo.id} />}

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
