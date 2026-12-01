// Tipos de registro (ITIL) de la Bitácora. Los ids coinciden con BitacoraReglas (backend).
// "Operación" no es un tipo ITIL: agrupa las tareas rutinarias para que no ensucien los otros cuatro.
import { normalizar } from './bitacoraDeteccion'

export const TIPO_INCIDENTE = 1
export const MAX_SOLUCION = 1000

export const TIPOS = [
  { id: 1, nombre: 'Incidente', ayuda: 'Algo falló o se degradó',                 color: 'light-dark(oklch(0.52 0.18 25),  oklch(0.76 0.13 25))' },
  { id: 2, nombre: 'Solicitud', ayuda: 'Piden algo que no es una falla',          color: 'light-dark(oklch(0.48 0.14 250), oklch(0.78 0.11 250))' },
  { id: 3, nombre: 'Cambio',    ayuda: 'Modificación planificada',                color: 'light-dark(oklch(0.50 0.12 75),  oklch(0.83 0.12 85))' },
  { id: 4, nombre: 'Problema',  ayuda: 'Causa raíz de fallas que se repiten',     color: 'light-dark(oklch(0.48 0.15 310), oklch(0.78 0.12 310))' },
  { id: 5, nombre: 'Operación', ayuda: 'Tarea rutinaria: revisión, respaldo…',    color: 'light-dark(oklch(0.45 0.10 175), oklch(0.80 0.09 175))' },
]

export const tipoPorId = (id: number | null) => TIPOS.find(t => t.id === id) ?? null

// Palabras o frases completas, sin tildes. Es solo una sugerencia: la persona puede cambiarla.
const CLAVES: Record<number, string[]> = {
  1: ['falla', 'fallo', 'fallando', 'error', 'caido', 'caida', 'no responde', 'no funciona', 'no enciende', 'no imprime',
      'no conecta', 'sin conexion', 'sin servicio', 'sin internet', 'lleno', 'lento', 'lentitud', 'averia', 'averiado',
      'corte', 'colgado', 'bloqueado', 'intermitencia', 'intermitente'],
  2: ['solicita', 'solicitan', 'solicitud', 'piden', 'pide', 'crear usuario', 'crear correo', 'alta de', 'baja de',
      'acceso', 'permiso', 'prestamo', 'instalar', 'instalacion', 'reseteo de clave', 'cambio de clave', 'cambio de contrasena'],
  3: ['cambio', 'actualizacion', 'actualizar', 'migracion', 'migrar', 'reemplazo', 'despliegue', 'implementacion', 'prueba'],
  4: ['causa raiz', 'recurrente', 'se repite', 'repetitivo', 'analisis', 'investigacion', 'investigar'],
  5: ['revision', 'respaldo', 'backup', 'monitoreo', 'limpieza', 'preventivo', 'inventario', 'reporte', 'capacitacion', 'reunion'],
}

// Gana la coincidencia que aparece primero en el texto; a igual posición, la frase más larga
// ("cambio de clave" es una solicitud, no un cambio).
export function detectarTipo(texto: string): number | null {
  const limpio = ` ${(normalizar(texto).match(/[a-z0-9]+/g) ?? []).join(' ')} `
  let mejor: { tipo: number; pos: number; largo: number } | null = null
  for (const [tipo, claves] of Object.entries(CLAVES)) {
    for (const c of claves) {
      const pos = limpio.indexOf(` ${c} `)
      if (pos >= 0 && (!mejor || pos < mejor.pos || (pos === mejor.pos && c.length > mejor.largo)))
        mejor = { tipo: Number(tipo), pos, largo: c.length }
    }
  }
  return mejor?.tipo ?? null
}
