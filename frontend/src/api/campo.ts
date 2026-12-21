// Comunicaciones de campo (/api/campo): postes SOS, sus cámaras, postes de monitoreo y puentes
export interface InstaladoCampo { id: number; codigo: string; nombre: string; marca: string | null; linea: string | null; operador: string | null }
export interface InventarioPunto { id: number; codigo: string; nombre: string; zona: string | null; modulo: InstaladoCampo | null; router: InstaladoCampo | null }
interface Base { numero: number | null; etiqueta: string; inventario: InventarioPunto | null }
export type EstadoSos = 'ACTIVO' | 'ACTIVO_SIN_SMS' | 'SIN_COMUNICACION' | 'NO_CONFIRMADO' | 'VERIFICANDO' | 'VIVO_SIN_SMS'
export interface SosCampo extends Base {
  estado: EstadoSos; probable: boolean; minSinSms: number | null; senal: number | null; bateria: number | null
  llamadaOk: boolean | null; llamadaDuracionSeg: number | null
}
export interface CamaraCampo extends Base { estado: 'operativo' | 'caido' | 'sin_datos'; minSinCorreo: number | null }
export interface PuntoCampo extends Base {
  estado: 'operativo' | 'caido' | 'sin_datos' | 'sin_monitoreo'; minSinCorreo?: number | null; puente?: string | null
  codigoCorreo?: string | null   // puentes: código que manda la cámara por correo (ej. PTE_CARRIZAL_01)
  caidas7d?: number | null       // caídas (más de 90 min sin correo) en los últimos 7 días
}
export interface ComunicacionesCampo {
  ahora: string
  sos: SosCampo[]; camaras: CamaraCampo[]; ultimoCorreoCamaras: string | null
  camarasDe: 'monitoreo' | 'sos'   // a qué postes pertenecen las cámaras por correo (Admin → Cámaras (Gmail))
  monitoreo: PuntoCampo[]; puentes: PuntoCampo[]
  fuentes: { sos: string; camaras: string; monitoreo: string | null; puentes: string | null }
  ultimoCorreoPuentes?: string | null
}

export async function comunicacionesCampo(): Promise<ComunicacionesCampo> {
  const res = await fetch('/api/campo/comunicaciones', { credentials: 'include' })
  if (res.status === 401) { window.location.href = '/login'; throw new Error('Unauthorized') }
  if (!res.ok) throw new Error(`Error ${res.status}`)
  return res.json()
}
