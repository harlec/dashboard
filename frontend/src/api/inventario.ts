// Cliente de la API de Inventario (/api/inventario). Los errores del backend traen { error } en español.
const BASE = '/api/inventario'

export interface Sede { id: number; codigo: string; nombre: string; activo: boolean }
export interface Zona { id: number; sedeId: number; codigo: string; nombre: string; activo: boolean }
export interface Modelo { id: number; marca: string; nombre: string; activo: boolean }
export interface Area { id: number; nombre: string; activo: boolean }
export interface Categoria { id: number; tipo: string; codigo: string; nombre: string; activo: boolean; claseId: number | null; campos: string[] }
// Atributo de una clase CMDB. origen: col = columna propia del activo, json = dentro de "atributos", rel = sale de una relación
export interface AtributoDef {
  clave: string; etiqueta: string; tipo: 'texto' | 'numero' | 'fecha' | 'lista' | 'bool'; origen: 'col' | 'json' | 'rel'
  en_lista?: number; orden?: number; obligatorio?: boolean; opciones?: string[]
}
export interface Clase { id: number; clave: string; nombre: string; atributos: AtributoDef[] }
export interface Detalle {
  id: number; codigo: string; clase: string | null; notas: string | null
  atributos: { clave: string; etiqueta: string; valor: string | null }[]
  relaciones: { etiqueta: string; id: number | null; codigo: string | null; nombre: string; texto: string | null; relacionId: number | null }[]
  ciclo: {
    adquisicion: string | null; garantiaHasta: string | null; alta: string | null
    ultimoCambio: { texto: string; fecha: string | null; usuario: string | null }; incidenciasAbiertas: number | null
  }
  monitoreo: Monitoreo | null
}
// Datos en vivo del módulo Postes SOS para un poste, su módulo CAPE o el chip del módulo
export interface Monitoreo {
  poste: number | null; aviso: string | null; activo?: boolean
  estado?: 'ACTIVO' | 'ACTIVO_SIN_SMS' | 'SIN_COMUNICACION' | 'NO_CONFIRMADO' | 'VERIFICANDO' | 'VIVO_SIN_SMS'; estadoTexto?: string
  ultimoSms?: string | null; minSinSms?: number | null; senal?: number | null; bateria?: number | null; batMin?: number | null; batMax?: number | null
  llamadaFecha?: string | null; llamadaOk?: boolean | null; llamadaDuracionSeg?: number | null
  telefonoPoste?: string | null; telefonoInventario?: string | null
}
export interface CambioHistorial { id: number; fecha: string; usuario: string; accion: string; detalle: string | null }
export interface TipoRelacion { clave: string; directo: string; inverso: string }
export interface FilaConciliacion {
  poste: number | null; telefono: string | null
  estado: 'ok' | 'sin_telefono' | 'sin_modulo' | 'no_registrado' | 'otro_equipo' | 'sin_monitoreo'; mensaje: string
  linea: { id: number; codigo: string; nombre: string } | null; modulo: { id: number; codigo: string; nombre: string } | null
}
export interface Catalogos {
  sedes: Sede[]; zonas: Zona[]; categorias: Categoria[]; areas: Area[]; modelos: Modelo[]; clases: Clase[]
  tipos: { id: string; prefijo: string; nombre: string }[]
  campos: { id: string; nombre: string }[]
  dominios: string[]
  estados: { id: string; nombre: string }[]
  criticidades: { id: string; nombre: string }[]
}
export interface ActivoInput {
  nombre: string; categoriaId: number; sedeId: number; zonaId: number | null; personaId: number | null
  estado: string; criticidad: string
  marca: string | null; modelo: string | null; serie: string | null; hostname: string | null; ip: string | null; mac: string | null
  codigoInventario: string | null; fechaCompra: string | null; garantiaFin: string | null; costo: number | null; moneda: string; notas: string | null
  centroCosto: string | null; numeroLinea: string | null; planTarifario: string | null
  dominio: string | null; virtualizacion: string | null; hostId: number | null
  instaladoEnId: number | null; operador: string | null
  correlativo?: number | null
  // Fase 4: atributos de la clase guardados aparte (vacío = se borra), ubicación libre y área custodia
  atributos?: Record<string, string>; zonaTexto?: string | null; custodioArea?: string | null
}
export interface Activo extends Omit<ActivoInput, 'correlativo' | 'atributos' | 'zonaTexto' | 'custodioArea'> {
  id: number; codigo: string; categoria: string; tipo: string; claseId: number | null; atributos: string | null; sede: string; zona: string | null; zonaTexto: string | null; posibleDuplicado: boolean; custodioArea: string | null; persona: string | null
  pendientes: string[]   // datos que faltan ("fecha de compra"…): se vacía al completarlos
  revision: string[]     // avisos por revisar: se quitan al corregir el dato o con "Marcar revisado"
}
export interface Host { id: number; codigo: string; nombre: string; hostname: string | null }
export interface Equipo { id: number; codigo: string; nombre: string }
export interface Instalado extends Equipo { categoria: string; numeroLinea: string | null; operador: string | null; nivel: number; instaladoEnId: number }
export interface Persona {
  esGrupo: boolean; integrantes: string | null
  id: number; apellidos: string; nombres: string; codigoSap: string | null; area: string | null; puesto: string | null
  correo: string | null; sedeId: number | null; sede: string | null; activo: boolean; activos: number
}
export type PersonaInput = Omit<Persona, 'id' | 'sede' | 'activos'>
export interface Conteo { nombre: string; total: number }
export interface Resumen {
  total: number; retirados: number; criticos: number; sinResponsable: number; garantiaVencida: number; garantiaPorVencer: number
  porRevisar: number; conFaltantes: number
  suscripcionVencida: number; suscripcionPorVencer: number; suscripciones: number   // suscripción de Aruba Central (GreenLake)
  porSede: Conteo[]; porTipo: Conteo[]; porCategoria: Conteo[]; porEstado: Conteo[]
}
// estado: '' = todos menos los retirados, 'todos' = con retirados. personaId 0 = sin custodio.
// Vista previa de "Traer de Aruba Central" o "Traer de Meraki" (greenlake solo viene con Aruba)
export interface ArubaPlan {
  sincronizadoEn?: string; total: number; sinCambios: number
  greenlake?: { configurado: boolean; error?: string; dispositivos: number } | null
  actualizar: { id: number; codigo: string; nombre: string; por: string; cambios: Record<string, [string | null, string]> }[]
  noEstan: { nombre?: string; ip?: string; serial: string; modelo?: string; mac?: string; sede?: string }[]   // en Aruba, sin CI
}
export interface Filtros {
  q?: string; tipo?: string; claseId?: number | ''; sedeId?: number | ''; categoriaId?: number | ''; estado?: string
  criticidad?: string; personaId?: number | ''; operador?: string; alerta?: string   // revisar | faltan | todas
  orden?: string; dir?: '' | 'asc' | 'desc'   // vista por clase: clave del atributo por el que se ordena
}

async function req<T>(path: string, init?: RequestInit): Promise<T> {
  const res = await fetch(`${BASE}${path}`, { credentials: 'include', headers: { 'Content-Type': 'application/json' }, ...init })
  if (res.status === 401) { window.location.href = '/login'; throw new Error('Unauthorized') }
  if (!res.ok) {
    const txt = await res.text()
    let msg = txt
    try { msg = JSON.parse(txt).error ?? txt } catch { /* texto plano */ }
    throw new Error(msg || `Error ${res.status}`)
  }
  return res.status === 204 ? (undefined as T) : res.json()
}

const qs = (o: object) => new URLSearchParams(
  Object.entries(o).filter(([, v]) => v != null && v !== '').map(([k, v]) => [k, String(v)])).toString()
const cuerpo = (method: string, body: object) => ({ method, body: JSON.stringify(body) })

export const inventarioApi = {
  catalogos: () => req<Catalogos>('/catalogos'),
  resumen: () => req<Resumen>('/resumen'),
  siguienteCodigo: (categoriaId: number) => req<{ codigo: string; correlativo: number }>(`/siguiente-codigo?${qs({ categoriaId })}`),
  activos: (f: Filtros & { page: number; pageSize: number }) => req<{ total: number; page: number; pageSize: number; items: Activo[]; hosts: Record<number, string>; contenedores: Record<number, string> }>(`/activos?${qs(f)}`),
  crear: (a: ActivoInput) => req<{ id: number; codigo: string }>('/activos', cuerpo('POST', a)),
  editar: (id: number, a: ActivoInput) => req<{ id: number }>(`/activos/${id}`, cuerpo('PUT', a)),
  eliminar: (id: number) => req<void>(`/activos/${id}`, { method: 'DELETE' }),   // solo admin
  // Aruba Central → inventario: vista previa y aplicar (solo admin)
  arubaVistaPrevia: () => req<ArubaPlan>('/aruba/sincronizar'),
  arubaSincronizar: () => req<{ actualizados: number; noEstan: number }>('/aruba/sincronizar', { method: 'POST' }),
  merakiVistaPrevia: () => req<ArubaPlan>('/meraki/sincronizar'),
  merakiSincronizar: () => req<{ actualizados: number; noEstan: number }>('/meraki/sincronizar', { method: 'POST' }),
  // Si cada equipo (por serie) está en línea según Meraki o Aruba Central
  estadoNube: () => req<{ porSerie: Record<string, { fuente: string; estado?: string; enLinea: boolean; visto?: string }> }>('/nube/estado'),
  porIp: (ip: string) => req<{ id: number; codigo: string; nombre: string; estado: string }>(`/activos/por-ip?${qs({ ip })}`),
  eliminarVarios: (ids: number[]) => req<{ quitados: string[]; omitidos: { codigo: string; motivo: string }[] }>('/activos/eliminar', cuerpo('POST', { ids })),
  retirar: (id: number) => req<{ id: number; codigo: string }>(`/activos/${id}/retirar`, { method: 'POST' }),
  marcarRevisado: (id: number) => req<{ id: number; codigo: string }>(`/activos/${id}/revisado`, { method: 'POST' }),
  conteos: (f: Filtros) => req<{ total: number; porClase: { claseId: number | null; total: number }[] }>(`/activos/conteos?${qs({ ...f, claseId: undefined, orden: undefined, dir: undefined })}`),
  detalle: (id: number) => req<Detalle>(`/activos/${id}/detalle`),
  historial: (id: number) => req<CambioHistorial[]>(`/activos/${id}/historial`),
  cambiarEstado: (id: number, estado: string) => req<{ id: number }>(`/activos/${id}/estado`, cuerpo('POST', { estado })),
  reasignar: (id: number, personaId: number | null, area: string | null) => req<{ id: number }>(`/activos/${id}/custodio`, cuerpo('POST', { personaId, area })),
  tiposRelacion: () => req<TipoRelacion[]>('/relaciones/tipos'),
  opcionesActivos: () => req<Equipo[]>('/activos/opciones'),
  agregarRelacion: (id: number, tipo: string, destinoId: number | null, destinoTexto: string | null) =>
    req<unknown>(`/activos/${id}/relaciones`, cuerpo('POST', { tipo, destinoId, destinoTexto })),
  quitarRelacion: (id: number, relacionId: number) => req<void>(`/activos/${id}/relaciones/${relacionId}`, { method: 'DELETE' }),
  conciliacionPostesSos: () => req<{ postesActivos: number; coinciden: number; filas: FilaConciliacion[] }>('/conciliacion/postes-sos'),
  exportarUrl: (f: Filtros) => `${BASE}/exportar?${qs(f)}`,
  plantillaUrl: (categoriaId: number | null, claseId: number | null = null) => `${BASE}/plantilla?${qs({ categoriaId, claseId })}`,
  // No usa req: el cuerpo es un archivo y los errores traen la lista de filas
  importar: async (archivo: File, soloValidar = false) => {
    const form = new FormData()
    form.append('archivo', archivo)
    const res = await fetch(`${BASE}/importar${soloValidar ? '?soloValidar=true' : ''}`, { method: 'POST', credentials: 'include', body: form })
    if (res.status === 401) { window.location.href = '/login'; throw new Error('Unauthorized') }
    const r = await res.json().catch(() => null) as { creados?: number; validos?: number; conFaltantes?: number; error?: string; errores?: string[] } | null
    if (!r) throw new Error(`Error ${res.status}`)
    return r
  },
  hosts: () => req<Host[]>('/hosts'),
  equipos: () => req<Equipo[]>('/equipos'),
  instalados: (id: number) => req<Instalado[]>(`/activos/${id}/instalados`),
  personas: () => req<Persona[]>('/personas'),
  guardarPersona: (id: number | null, p: PersonaInput) =>
    req<{ id: number }>(id == null ? '/personas' : `/personas/${id}`, cuerpo(id == null ? 'POST' : 'PUT', p)),
  importarVias: () => req<{ creadas: number; yaEstaban: number; sinSede: string[]; omitidas: string[] }>('/zonas/importar-vias', { method: 'POST' }),
  guardarCatalogo: (catalogo: 'sedes' | 'zonas' | 'categorias' | 'areas' | 'modelos', id: number | null, body: object) =>
    req<unknown>(id == null ? `/catalogos/${catalogo}` : `/catalogos/${catalogo}/${id}`, cuerpo(id == null ? 'POST' : 'PUT', body)),
}
