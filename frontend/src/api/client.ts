const BASE = '/api'

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const res = await fetch(`${BASE}${path}`, {
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    ...init,
  })
  if (res.status === 401) {
    // Solo redirigir si NO estamos ya en /login — evita el loop infinito
    if (!window.location.pathname.startsWith('/login')) {
      window.location.href = '/login'
    }
    throw new Error('Unauthorized')
  }
  if (!res.ok) throw new Error(await res.text())
  return res.json()
}

export const api = {
  login:          (u: string, p: string) =>
    request('/auth/login', { method: 'POST', body: JSON.stringify({ username: u, password: p }) }),
  logout:         () => request('/auth/logout', { method: 'POST' }),
  me:             () => request<{ id: number; username: string; nombre: string; rol: string }>('/auth/me'),
  liveDashboard:  () => request<LiveDashboard>('/dashboard/live'),
  equipoDetail:   (id: number) => request<EquipoDetail>(`/dashboard/equipo/${id}`),
  incidentes:        (p: IncidentesParams) =>
    request<IncidentesPage>(`/incidentes?${new URLSearchParams(
      Object.fromEntries(Object.entries(p).filter(([,v]) => v != null && v !== '').map(([k,v]) => [k, String(v)]))
    )}`),
  incidentesAgrupados: (p: { dias: number; estacion?: string; soloAbiertos?: boolean; page: number; pageSize: number }) =>
    request<IncidentesAgrupados>(`/incidentes/agrupados?${new URLSearchParams(
      Object.fromEntries(Object.entries(p).filter(([,v]) => v != null && v !== '').map(([k,v]) => [k, String(v)]))
    )}`),
  incidentesResumen: (dias: number) =>
    request<IncidenteResumen>(`/incidentes/resumen?dias=${dias}`),
  incidenteDetalle: (id: number) =>
    request<IncidenteDetalle>(`/incidentes/${id}/detalle`),
  etiquetarIncidentes: (ids: number[], tipo: string, motivo?: string) =>
    request(`/incidentes/etiquetar`, { method: 'PUT', body: JSON.stringify({ ids, tipo, motivo }) }),
  camaras:        () => request<CamaraStatus[]>('/camaras'),
  mantenimientos: (soloActivos = false) =>
    request<Mantenimiento[]>(`/mantenimiento?soloActivos=${soloActivos}`),
  crearMantenimiento: (p: MantenimientoRequest) =>
    request('/mantenimiento', { method: 'POST', body: JSON.stringify(p) }),
  terminarMantenimiento: (id: number) =>
    request(`/mantenimiento/${id}/terminar`, { method: 'PUT' }),
  sla:            (p: SlaParams) =>
    request<SlaEquipo[]>(`/reporte/sla?${new URLSearchParams(
      Object.fromEntries(Object.entries(p).filter(([,v]) => v != null && v !== '').map(([k,v]) => [k, String(v)]))
    )}`),
  slaPorEstacion: (p: SlaParams) =>
    request<SlaEstacion[]>(`/reporte/sla/por-estacion?${new URLSearchParams(
      Object.fromEntries(Object.entries(p).filter(([,v]) => v != null && v !== '').map(([k,v]) => [k, String(v)]))
    )}`),
  slaMotivos: (p: SlaParams) =>
    request<MotivoDowntime[]>(`/reporte/sla/motivos?${new URLSearchParams(
      Object.fromEntries(Object.entries(p).filter(([,v]) => v != null && v !== '').map(([k,v]) => [k, String(v)]))
    )}`),
  disponibilidadDiaria: (dias: number) =>
    request<DisponibilidadDiaria>(`/reporte/disponibilidad-diaria?dias=${dias}`),
  discrepanciasResumen: (periodo: string, desde?: string, hasta?: string) =>
    request<DiscrepanciasResumen>(`/discrepancias/resumen?${new URLSearchParams(
      Object.fromEntries(Object.entries({ periodo, desde, hasta }).filter(([,v]) => v != null && v !== '').map(([k,v]) => [k, String(v)]))
    )}`),
  discrepanciasDetalle: (p: DiscrepanciasParams) =>
    request<DiscrepanciasDetalle>(`/discrepancias/detalle?${new URLSearchParams(
      Object.fromEntries(Object.entries(p).filter(([,v]) => v != null && v !== '').map(([k,v]) => [k, String(v)]))
    )}`),
  discrepanciasAnalisis: () =>
    request<DiscrepanciasAnalisis>('/discrepancias/analisis'),
  discrepanciasVias: (periodo: string) =>
    request<ViaConteo[]>(`/discrepancias/vias?periodo=${periodo}`),
  arubaSwitches: () => request<ArubaEstado>('/aruba/switches'),
  transitosVias: () => request<TransitoViaCatalogo[]>('/transitos/vias'),
  transitosVia: (p: { estacion: string; via: number; periodo: string; limite?: number; desde?: string; hasta?: string; soloCobro?: boolean }) =>
    request<TransitosVia>(`/transitos/via?${new URLSearchParams(
      Object.fromEntries(Object.entries(p).filter(([,v]) => v != null && v !== '').map(([k,v]) => [k, String(v)]))
    )}`),
  servicios: () => request<ServicioLive[]>('/servicios'),
  servicioChecks: () => request<ServicioCheckLive[]>('/servicio-checks'),
  discrepanciasViaEvolucion: (p: { estacion: string; via: string; dias?: number }) =>
    request<ViaEvolucion>(`/discrepancias/via-evolucion?${new URLSearchParams(
      Object.fromEntries(Object.entries(p).filter(([,v]) => v != null && v !== '').map(([k,v]) => [k, String(v)]))
    )}`),
  discrepanciasViaPares: (p: { estacion: string; via: string; periodo?: string; top?: number; desde?: string; hasta?: string }) =>
    request<ConfusionPar[]>(`/discrepancias/via-pares?${new URLSearchParams(
      Object.fromEntries(Object.entries(p).filter(([,v]) => v != null && v !== '').map(([k,v]) => [k, String(v)]))
    )}`),

  // ── OCR Placas ──────────────────────────────────────────────
  ocrResumen: (periodo: string, soloPrepago = false) =>
    request<OcrResumen>(`/ocr/resumen?periodo=${periodo}&soloPrepago=${soloPrepago}`),
  ocrTransitosMes: () => request<TransitosMes>('/ocr/transitos-mes'),
  ocrTodasVias: (periodo: string, soloPrepago = false) =>
    request<OcrTodaVia[]>(`/ocr/todas-vias?periodo=${periodo}&soloPrepago=${soloPrepago}`),
  ocrAnalisis: (soloPrepago = false) =>
    request<OcrAnalisis>(`/ocr/analisis?soloPrepago=${soloPrepago}`),
  ocrMejoresVias: (periodo: string, soloPrepago = false) =>
    request<OcrMejorViaPeriodo[]>(`/ocr/mejores-vias?periodo=${periodo}&soloPrepago=${soloPrepago}`),
  ocrTendencias: (soloPrepago = false) =>
    request<OcrTendencias>(`/ocr/tendencias?soloPrepago=${soloPrepago}`),
  ocrDetalle: (p: OcrDetalleParams) =>
    request<OcrDetalle>(`/ocr/detalle?${new URLSearchParams(
      Object.fromEntries(Object.entries(p).filter(([,v]) => v != null && v !== '').map(([k,v]) => [k, String(v)]))
    )}`),
  ocrViaEvolucion: (p: { estacion: string; via: string; dias?: number; horas?: number; soloPrepago?: boolean }) =>
    request<OcrViaEvolucion>(`/ocr/via-evolucion?${new URLSearchParams(
      Object.fromEntries(Object.entries(p).filter(([,v]) => v != null && v !== '').map(([k,v]) => [k, String(v)]))
    )}`),

  // ── Reportes (armador) ───────────────────────────────────────
  reportesTipos: () => request<ReporteTipoInfo[]>('/reportes/tipos'),
  reportesEstimar: (p: ReporteEstimarParams) =>
    request<ReporteEstimado>(`/reportes/estimar?${new URLSearchParams(
      Object.fromEntries(Object.entries(p).filter(([,v]) => v != null && v !== '').map(([k,v]) => [k, String(v)]))
    )}`),

  // ── Red (saturación de enlaces WAN) ──────────────────────────
  redEstado:  () => request<RedEnlace[]>('/red/estado'),
  redSerie:   (linkId: number, rango: RedRango) =>
    request<RedPunto[]>(`/red/serie?linkId=${linkId}&rango=${rango}`),
  redAlertas: (dias = 30) => request<RedAlerta[]>(`/red/alertas?dias=${dias}`),
}

// ── Red ───────────────────────────────────────────────────────
export type RedRango = '1h' | '24h' | '7d'
export type RedEstadoEnlace = 'ok' | 'warn' | 'critico' | 'info' | 'sin_datos'

export interface RedEnlace {
  id: number; sitio: string; dispositivo: string; interfaz: string; zona: string | null; rol: string
  mbpsContratadoIn: number | null; mbpsContratadoOut: number | null
  umbralWarnPct: number; umbralCritPct: number; medirAlerta: boolean
  estado: RedEstadoEnlace
  ts: string | null
  inMbps: number | null; outMbps: number | null
  utilInPct: number | null; utilOutPct: number | null
  alertaSaturacion: { inicio: string; pico: number | null } | null
  alertaSinDatos: boolean
}
export interface RedPunto {
  ts: string; inMbps: number; outMbps: number; utilInPct: number | null; utilOutPct: number | null
}
export interface RedAlerta {
  id: number; linkId: number; enlace: string; interfaz: string
  tipo: 'SATURACION' | 'SIN_DATOS'; severidad: string
  inicio: string; fin: string | null; pico: number | null
}

// ── Tipos ─────────────────────────────────────────────────────
export interface KpiData {
  total: number; ups: number; downs: number
  sinDatos: number; incActivos: number; uptimePct: number
}

export interface EquipoLive {
  id: number; nombre: string; ip: string
  tipoNombre: string; icono?: string; tipoDescripcion?: string
  ultimoEstado?: string; latenciaMs?: number; ultimoPing?: string
  monitorear: boolean
  incInicio?: string; incMin?: number
}

// Switch según Aruba Central (New Central). estado: "Online"/"Offline" (Aruba no siempre usa la misma capitalización)
export interface ArubaSwitch {
  serial: string; nombre?: string; ip?: string; estado?: string; enLinea: boolean
  modelo?: string; firmware?: string; uptimeMs?: number; sitio?: string; salud?: string; vistoEn?: string
}
export interface ArubaEstado {
  configurado: boolean; sincronizadoEn?: string; error?: string; total: number
  porEquipo: { equipoId: number; equipo: string; aruba: ArubaSwitch }[]
  sinEquipo: ArubaSwitch[]
}

export interface ViaLive {
  id: number; numero: string; nombre?: string
  equipos: EquipoLive[]
}

export interface EstacionLive {
  id: number; nombre: string; codigo: string
  total: number; up: number; down: number; sin: number
  vias: ViaLive[]
  enlace?: string  // 'MPLS' | 'STARLINK' | 'SIN_CONEXION' | 'DESCONOCIDO' — actualizado por SignalR
}

export interface LiveDashboard { kpis: KpiData; estaciones: EstacionLive[] }

export interface PingHist { timestamp: string; estado: string; latenciaMs?: number; detalleEstado?: string; interpretacion?: string }
export interface EquipoDetail {
  id: number; nombre: string; ip: string; tipoNombre: string; tipoDescripcion?: string
  ultimoEstado?: string; latenciaMs?: number; ultimoPing?: string
  incInicio?: string; incMin?: number
  historial: PingHist[]
}

export type IncidenteTipo = 'Real' | 'Mantenimiento' | 'ReinicioForzado' | 'Otro'
export interface IncidenteItem {
  id: number; equipoId: number; equipoNombre: string
  estacion: string; via: string
  inicio: string; fin?: string; duracionMin?: number
  tipo: IncidenteTipo; motivo?: string
  detalleEstado?: string; causa?: string
}
export interface IncidentesPage { total: number; page: number; pageSize: number; items: IncidenteItem[] }
export interface IncidenteGrupo {
  key: string; estacion: string; via: string
  equipos: number; equiposTotal: number; viaCompleta: boolean
  items: IncidenteItem[]
}
export interface IncidentesAgrupados { totalGrupos: number; totalIncidentes: number; page: number; paginas: number; grupos: IncidenteGrupo[] }
export interface IncidentesParams {
  page?: number; pageSize?: number; soloAbiertos?: boolean
  desde?: string; hasta?: string; estacion?: string; equipoId?: number
}

export interface EstacionInc  { estacion: string; total: number }
export interface ViaInc       { via: string; estacion: string; total: number }
export interface TendenciaInc { fecha: string; total: number }
export interface HoraInc      { hora: number; total: number }
export interface CausaInc     { causa: string; total: number }
export interface RafagaInc    { minuto: string; total: number; pctDelPeriodo: number; estaciones: number }
export interface IncidenteResumen {
  total: number; activos: number
  porEstacion: EstacionInc[]
  topVias: ViaInc[]
  tendencia: TendenciaInc[]
  tendenciaAgrupada: TendenciaInc[]
  mttrMin?: number
  porHora: HoraInc[]
  porCausa: CausaInc[]
  rafagaDominante?: RafagaInc | null
  totalAgrupado: number
}

export interface EnlaceEventoWindow { inicio: string; fin?: string; enlace: string; latenciaMs?: number }
export interface IncidenteDetalle {
  incidente: IncidenteItem
  causa?: string
  pingWindow: PingHist[]
  enlaceWindow: EnlaceEventoWindow[]
  relacionados: IncidenteItem[]
}

export interface CamaraStatus { id: number; camara: number; ultimoEmail?: string; minDesdeEmail?: number; online: boolean }

// Servicios de plataforma (sin vía) — uptimePct es manual por ahora (ver Admin → Servicios);
// el monitoreo real (servicio-checks) queda para una segunda etapa.
// Chequeo de servicio (ping/TCP/HTTP) con su último resultado — alimenta los nodos de infraestructura del mapa
export interface ServicioCheckLive {
  id: number; servicioId: number; nombre: string; tipoCheck: string; host: string; puerto?: number; ubicacion?: string
  monitorear: boolean; activo: boolean
  ultimoEstado?: string; ultimaLatenciaMs?: number; ultimoCheckEn?: string
  servicio?: { id: number; nombre: string }
}
export interface ServicioLive { id: number; nombre: string; descripcion?: string; uptimePct?: number; activo: boolean }

export interface Mantenimiento {
  id: number
  estacionId?: number; estacion?: string
  viaId?: number; via?: string
  equipoId?: number; equipo?: string
  desde: string; hasta: string
  motivo: string; creadoPor: string; creadoEn: string
}
export interface MantenimientoRequest {
  estacionId?: number; viaId?: number; equipoId?: number
  hasta?: string; horas?: number; motivo: string
}

export interface SlaEquipo {
  equipoId: number; nombre: string; tipoNombre: string
  estacionId: number; estacion: string; via: string
  uptimePct: number; totalMin: number; downMin: number; motivos?: string; eventos: number
}
export interface SlaEstacion { estacionId: number; estacion: string; uptimePct: number; total: number }
export interface SlaTipo { tipo: string; uptimePct: number; total: number }
export interface MotivoDowntime { causa: string; minutos: number; pct: number }
export interface SlaParams { estacionId?: number; desde?: string; hasta?: string; incluirMantenimiento?: boolean }

export type ReporteTipo = 'incidentes' | 'sla' | 'discrepancias' | 'ocr'
export interface ReporteTipoInfo { tipo: ReporteTipo; nombre: string; descripcion: string }
export interface ReporteEstimarParams {
  tipo: ReporteTipo
  desde?: string; hasta?: string; periodo?: string
  estacion?: string; estacionId?: number
  soloActivos?: boolean; soloPrepago?: boolean; tipoError?: string
}
export interface ReporteEstimado {
  filas: number; columnas: number; columnasNombres: string[]
  bytesAprox: number; aviso?: string; pdfDisponible: boolean
}
export interface DiaDisponibilidad { fecha: string; pct: number }
export interface DisponibilidadDiaria { dias: DiaDisponibilidad[]; mtbfDias: number; caidas: number }

// ── Discrepancias DAC ─────────────────────────────────────────
export interface ViaAnalisis {
  via: string; estacion: string
  tasaSem1: number; tasaSem2: number; delta: number
  totalSem2: number; estado: 'URGENTE' | 'ALERTA' | 'OK'
}
export interface HoraAnalisis {
  hora: number; transacciones: number; discrepancias: number; tasaError: number
}
export interface DiscrepanciasAnalisis {
  prioridadMantenimiento: ViaAnalisis[]
  porHora: HoraAnalisis[]
}
export interface ConfusionPar   { desde: string; hasta: string; total: number }
export interface EstacionConteo { estacion: string; total: number; totalTransacciones: number; efectividad: number }
export interface TrendPunto     { bucket: string; estacion: string; total: number }
// pct = % a secas · pctWilson = límite inferior del intervalo de Wilson (95%): el % "confirmado"
export interface ViaConteo { via: string; estacion: string; total: number; totalTransitos: number; pct: number; pctWilson: number }
export interface DiaViaDiscrepancia { fecha: string; total: number; discrepancias: number; pct: number }
export interface ViaEvolucion { estacion: string; via: string; dias: number; diaria: DiaViaDiscrepancia[] }
export interface DiscrepanciasResumen {
  total: number
  totalTransacciones: number
  efectividad: number
  topPares: ConfusionPar[]
  porEstacion: EstacionConteo[]
  trend: TrendPunto[]
  topVias: ViaConteo[]
}
export interface DiscrepanciaItem {
  fecha: string; via: string; ticket?: number
  placaTabulada: string; placaDetectada: string
  tabulada: number; catTabulada: string
  detectada?: number; catDetectada: string
  tipoOperacion: string; unidad: string; cobrador: string
}
export interface DiscrepanciasDetalle {
  total: number; pagina: number; porPagina: number
  items: DiscrepanciaItem[]
}
export interface DiscrepanciasParams {
  periodo?: string; estacion?: string; via?: string; placa?: string; desde?: string; hasta?: string
  pagina?: number; porPagina?: number
}

// ── OCR Placas ────────────────────────────────────────────────
export interface OcrEstacion {
  estacion: string; total: number
  aciertos: number; sinDetectar: number; errores: number
  efectividad: number
}
export interface OcrTipoError { tipoError: string; total: number }
export interface OcrVia {
  estacion: string; via: string; total: number
  aciertos: number; noReconocidas: number; confusiones: number
  efectividad: number; score: number
}
export interface TransitosDia { fecha: string; total: number; ocrConPlaca: number; ocrAciertos: number }
export interface TransitosMes {
  mes: string; diasTranscurridos: number; diasMes: number
  total: number; promedioDia: number; proyeccion: number
  efectivo: number; tag: number; porPlaca: number; tarjeta: number; exento: number; otros: number
  ocrConPlaca: number; ocrAciertos: number; ocrErrores: number; ocrNoLegibles: number
  porDia: TransitosDia[]
  esperado: { fecha: string; esperado: number }[]
  diasCompletos: number
}
export interface OcrResumen {
  totalConPlaca: number; aciertos: number; sinDetectar: number; errores: number
  tasaEfectividad: number; tasaSinDetectar: number; tasaError: number
  porEstacion: OcrEstacion[]
  porTipoError: OcrTipoError[]
  porVia: OcrVia[]
}
// Mejores vías de referencia para el período elegido (score de Wilson: precisión ajustada por volumen)
// Una vía con sus dos scores de Wilson (95 %): acierto mínimo seguro y error mínimo seguro
export interface OcrTodaVia {
  estacion: string; via: string; total: number
  aciertos: number; noReconocidas: number; confusiones: number
  efectividad: number; scoreAcierto: number; scoreError: number
}
export interface OcrMejorViaPeriodo {
  estacion: string; via: string; total: number; aciertos: number; tasaError: number; score: number
}
export interface OcrConfusionCaracter {
  posicion: number; esperado: string; ocrLeyo: string; casos: number
}
export interface OcrPorHora {
  hora: number; total: number; aciertos: number; errores: number; efectividad: number
}
export interface OcrPar {
  placaCajero: string; placaOcr: string; tipoError: string; casos: number
}
export interface OcrAnalisis {
  topConfusiones: OcrConfusionCaracter[]
  porHora: OcrPorHora[]
  topPares: OcrPar[]
}
export interface OcrCelda { hora: number; total: number; tasaError: number }
export interface OcrHeatmapRow { estacion: string; via: string; total: number; tasaVia: number; horas: OcrCelda[] }
export interface OcrDiaTendencia { fecha: string; total: number; tasaRed: number; tasaMejores: number }
export interface OcrMejorViaTendencia { estacion: string; via: string; total: number; tasaVia: number; score: number; porHora: OcrCelda[] }
export interface OcrTendencias {
  heatmap: OcrHeatmapRow[]
  tendenciaDiaria: OcrDiaTendencia[]
  mejoresVias: OcrMejorViaTendencia[]
}

export interface OcrItem {
  fecha: string; estacion: string; via: string; ticket: string
  placaCajero: string; placaOcr: string; tipoError: string
}
export interface OcrDetalle { total: number; pagina: number; porPagina: number; items: OcrItem[] }
export interface OcrDetalleParams {
  periodo?: string; estacion?: string; placa?: string
  tipoError?: string; pagina?: number; porPagina?: number
  soloPrepago?: boolean
}

export interface OcrDiaVia {
  fecha: string; total: number; tasaError: number
  tasaNoDetectada: number; tasaReconocidaError: number
}
export interface OcrViaEvolucion {
  estacion: string; via: string; dias: number
  horas?: number   // > 0: la serie `diaria` viene por hora (fecha = "yyyy-MM-dd HH:00")
  diaria: OcrDiaVia[]
  porHora: OcrCelda[]
}

// ── Tránsitos por vía ──
export interface TransitoViaCatalogo { estacion: string; numero: number; nombre: string }
export interface TransitoMedioPago   { codigo: string; nombre: string; total: number }
export interface TransitoViaItem {
  numev: number; fecha: string; ticket: string; sentido: string; placa: string; placaOcr: string
  categoria: string; medio: string; tipoTransito: string; prepago: boolean; cobrador: string
}
export interface TransitosVia {
  estacion: string; viaNumero: number; via: string; total: number; porHora: number | null
  ultimoTransito: string | null; prepago: number
  porMedio: TransitoMedioPago[]
  porCategoria: { categoria: string; total: number }[]
  serie: { bucket: string; medio: string; total: number }[]
  ultimos: TransitoViaItem[]
  soloCobro: boolean
  porTipo: { tipo: string; total: number }[]
}
