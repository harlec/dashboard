// Cliente de la API de Inventario (/api/inventario). Los errores del backend traen { error } en español.
const BASE = '/api/inventario'

export interface Sede { id: number; codigo: string; nombre: string; activo: boolean }
export interface Zona { id: number; sedeId: number; codigo: string; nombre: string; activo: boolean }
export interface Modelo { id: number; marca: string; nombre: string; activo: boolean }
export interface Area { id: number; nombre: string; activo: boolean }
export interface Categoria { id: number; tipo: string; codigo: string; nombre: string; activo: boolean; campos: string[] }
export interface Catalogos {
  sedes: Sede[]; zonas: Zona[]; categorias: Categoria[]; areas: Area[]; modelos: Modelo[]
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
}
export interface Activo extends Omit<ActivoInput, 'correlativo'> {
  id: number; codigo: string; categoria: string; tipo: string; sede: string; zona: string | null; zonaTexto: string | null; posibleDuplicado: boolean; custodioArea: string | null; persona: string | null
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
  porSede: Conteo[]; porTipo: Conteo[]; porCategoria: Conteo[]; porEstado: Conteo[]
}
export interface Filtros { q?: string; tipo?: string; sedeId?: number | ''; categoriaId?: number | ''; estado?: string; personaId?: number | ''; operador?: string }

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
  eliminar: (id: number) => req<void>(`/activos/${id}`, { method: 'DELETE' }),
  exportarUrl: (f: Filtros) => `${BASE}/exportar?${qs(f)}`,
  plantillaUrl: (categoriaId: number | null) => `${BASE}/plantilla?${qs({ categoriaId })}`,
  // No usa req: el cuerpo es un archivo y los errores traen la lista de filas
  importar: async (archivo: File) => {
    const form = new FormData()
    form.append('archivo', archivo)
    const res = await fetch(`${BASE}/importar`, { method: 'POST', credentials: 'include', body: form })
    if (res.status === 401) { window.location.href = '/login'; throw new Error('Unauthorized') }
    const r = await res.json().catch(() => null) as { creados?: number; error?: string; errores?: string[] } | null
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
