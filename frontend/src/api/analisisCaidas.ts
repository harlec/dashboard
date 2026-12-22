// Cliente de /api/analisis-caidas (pantalla "Análisis de caídas"). Fechas en hora de Lima, sin zona.
const BASE = '/api/analisis-caidas'

export interface ResumenSistema {
  sistema: string; equipos: number; desde: string; caidas: number; equiposAfectados: number; enCurso: number
  horasCaidas: number; disponibilidadPct: number | null; mttrMin: number | null; mtbfHoras: number | null
}
export interface DiaCaidas { fecha: string; horas: Record<string, number> }     // sistema sin datos ese día: no viene
export interface Reincidente {
  sistema: string; equipo: string; ubicacion: string | null; caidas: number; horasCaidas: number
  disponibilidadPct: number | null; mttrMin: number | null; ultima: string; enCurso: boolean
}
export interface Simultanea { inicio: string; equipos: number; sistemas: string[]; nombres: string[] }
export interface CaidaDetalle {
  sistema: string; equipo: string; ubicacion: string | null; inicio: string; fin: string | null; duracionMin: number
  tipo: string; motivo: string | null; fuente: 'sos' | 'camara' | 'incidente'; id: number
}
export interface AnalisisCaidas {
  desde: string; hasta: string; sistemas: string[]; tiposElegidos: string[]; tipos: Record<string, number>
  resumen: ResumenSistema[]; porHoraDia: number[][]; porDia: DiaCaidas[]
  reincidentes: Reincidente[]; simultaneas: Simultanea[]; detalle: CaidaDetalle[]
}
export interface FiltroCaidas { desde: string; hasta: string; sistemas: string[]; tipos: string[] }

const query = (f: FiltroCaidas) => new URLSearchParams({
  desde: f.desde, hasta: f.hasta, ...(f.sistemas.length ? { sistemas: f.sistemas.join(',') } : {}), tipos: f.tipos.join(','),
}).toString()

async function req<T>(url: string, init?: RequestInit): Promise<T> {
  const res = await fetch(url, { credentials: 'include', headers: { 'Content-Type': 'application/json' }, ...init })
  if (res.status === 401) { window.location.href = '/login'; throw new Error('Unauthorized') }
  if (!res.ok) {
    const txt = await res.text()
    let msg = txt
    try { msg = JSON.parse(txt).error ?? txt } catch { /* texto plano */ }
    throw new Error(msg || `Error ${res.status}`)
  }
  return res.json()
}

export const analisisCaidasApi = {
  obtener: (f: FiltroCaidas) => req<AnalisisCaidas>(`${BASE}?${query(f)}`),
  csvUrl: (f: FiltroCaidas) => `${BASE}/csv?${query(f)}`,
  // Corrección manual del tipo (solo postes SOS y cámaras tienen historial propio editable)
  marcar: (c: CaidaDetalle, tipo: string, motivo: string | null) =>
    req(`${c.fuente === 'sos' ? '/api/postes-sos' : '/api/camaras'}/caidas/${c.id}`, { method: 'PUT', body: JSON.stringify({ tipo, motivo }) }),
}
