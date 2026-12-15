// Cliente de la API de Postes SOS (/api/postes-sos). Los errores del backend traen { error } en español.
const BASE = '/api/postes-sos'

export type EstadoPoste = 'ACTIVO' | 'ACTIVO_SIN_SMS' | 'SIN_COMUNICACION' | 'NO_CONFIRMADO' | 'VERIFICANDO' | 'VIVO_SIN_SMS'

export interface PosteSos {
  numero: number; activo: boolean; estado: EstadoPoste; probable: boolean
  ultimoSms: string | null; minSinSms: number | null; senal: number | null; bateria: number | null
  llamadaFecha: string | null; llamadaOk: boolean | null; llamadaDuracionSeg: number | null; llamadaIntentos: number; minDesdeLlamada: number | null
  sinTelefono: boolean
  perfil: 'rapido' | 'lento' | null        // cómo contesta normalmente: ≤ 7 s o 8–9 s (como el buzón)
  telefonoSms: string | null; numeroLlamada: string | null      // solo los ve admin/ti
}
export interface ResumenPostes { activo: number; activoSinSms: number; sinComunicacion: number; noConfirmado: number; verificando: number; vivoSinSms: number; inactivos: number }
export interface ListadoPostes { ahora: string; umbralSinSmsMin: number; resumen: ResumenPostes; postes: PosteSos[] }
export interface LlamadaPoste { fecha: string; duracionSeg: number; ok: boolean; posibleBuzon: boolean }
export interface DetallePoste { poste: PosteSos; ultimoSmsTexto: string | null; llamadas: LlamadaPoste[] }
export interface PosteInput { numero?: number; telefonoSms: string | null; numeroLlamada: string | null; activo: boolean }

async function req<T>(path: string, init?: RequestInit): Promise<T> {
  const res = await fetch(`${BASE}${path}`, { credentials: 'include', headers: { 'Content-Type': 'application/json' }, ...init })
  if (res.status === 401) { window.location.href = '/login'; throw new Error('Unauthorized') }
  if (!res.ok) {
    const txt = await res.text()
    let msg = txt
    try { msg = JSON.parse(txt).error ?? txt } catch { /* texto plano */ }
    throw new Error(msg || `Error ${res.status}`)
  }
  return res.json()
}

export const postesSosApi = {
  listar: () => req<ListadoPostes>(''),
  detalle: (numero: number) => req<DetallePoste>(`/${numero}`),
  crear: (p: PosteInput) => req<{ numero: number }>('', { method: 'POST', body: JSON.stringify(p) }),
  editar: (numero: number, p: PosteInput) => req<{ numero: number }>(`/${numero}`, { method: 'PUT', body: JSON.stringify(p) }),
}
