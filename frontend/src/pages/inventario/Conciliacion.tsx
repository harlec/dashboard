import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { inventarioApi, type FilaConciliacion } from '../../api/inventario'

// Conciliación: el inventario contra lo que reporta el campo. Hoy, Postes SOS: el teléfono de cada poste
// activo debe ser el chip del módulo CAPE de ese mismo poste en el inventario.
const TEXTO: Record<FilaConciliacion['estado'], string> = {
  ok: 'Coincide', sin_telefono: 'Sin teléfono', sin_modulo: 'Falta el módulo', no_registrado: 'Número no registrado',
  otro_equipo: 'En otro equipo', sin_monitoreo: 'Sin monitoreo',
}
const COLUMNAS = '80px 120px 170px minmax(0,1.3fr) minmax(0,2fr)'
const enInventario = (codigo: string) => `/inventario/activos?q=${encodeURIComponent(codigo)}&estado=todos`

export function Conciliacion() {
  const [data, setData] = useState<{ postesActivos: number; coinciden: number; filas: FilaConciliacion[] } | null>(null)
  const [err, setErr] = useState('')
  const [verTodo, setVerTodo] = useState(false)
  const [version, setVersion] = useState(0)

  useEffect(() => {
    let vigente = true
    inventarioApi.conciliacionPostesSos().then(d => { if (vigente) { setData(d); setErr('') } }).catch(e => { if (vigente) setErr(e.message) })
    return () => { vigente = false }
  }, [version])

  const diferencias = data?.filas.filter(f => f.estado !== 'ok') ?? []
  const filas = verTodo ? data?.filas ?? [] : diferencias

  return (
    <div>
      <div className="flex flex-wrap items-center justify-between gap-3 mb-3">
        <div>
          <div style={{ fontSize: 17, fontWeight: 600, color: 'var(--tx)' }}>Postes SOS ↔ inventario</div>
          <div className="bit-note">El teléfono de cada poste activo (el que envía los SMS o contesta la verificación) debe ser el chip de su módulo CAPE.</div>
        </div>
        <div className="flex items-center gap-2">
          <label className="bit-note flex items-center gap-2 cursor-pointer">
            <input type="checkbox" className="accent-brand w-4 h-4" checked={verTodo} onChange={e => setVerTodo(e.target.checked)} /> Ver también los que coinciden
          </label>
          <button className="bit-btn-sec" onClick={() => setVersion(v => v + 1)}>Actualizar</button>
        </div>
      </div>
      {err && <div role="alert" className="bit-error mb-2">{err}</div>}
      {data && (
        <div role="status" className="mb-3" style={{ fontSize: 15, color: 'var(--tx)' }}>
          <b style={{ color: diferencias.length ? 'oklch(var(--c-warn))' : 'oklch(var(--c-ok))' }}>
            {diferencias.length ? `${diferencias.length} por revisar` : 'Todo coincide'}
          </b>
          <span className="bit-note"> · {data.coinciden} de {data.postesActivos} postes activos coinciden con el inventario</span>
        </div>
      )}
      {filas.length > 0 && (
        <div>
          <div style={{ display: 'grid', gridTemplateColumns: COLUMNAS, gap: 12, padding: '8px 4px', fontSize: 12, fontWeight: 600, letterSpacing: '0.07em', textTransform: 'uppercase', color: 'var(--tx-dim)', borderBottom: '1px solid var(--line)' }}>
            <div>Poste</div><div>Teléfono</div><div>Resultado</div><div>Inventario</div><div>Detalle</div>
          </div>
          {filas.map((f, i) => (
            <div key={i} style={{ display: 'grid', gridTemplateColumns: COLUMNAS, gap: 12, alignItems: 'center', padding: '9px 4px', fontSize: 14, borderBottom: '1px solid var(--line)', color: 'var(--tx)' }}>
              <div style={{ fontWeight: 600 }}>{f.poste != null ? `SOS ${String(f.poste).padStart(2, '0')}` : '—'}</div>
              <div className="inv-mono" style={{ fontSize: 13 }}>{f.telefono ?? '—'}</div>
              <div style={{ fontWeight: 600, color: f.estado === 'ok' ? 'oklch(var(--c-ok))' : 'oklch(var(--c-warn))' }}>{TEXTO[f.estado]}</div>
              <div style={{ minWidth: 0 }}>
                {f.modulo && <div><Link className="inv-link" to={enInventario(f.modulo.codigo)}>{f.modulo.codigo}</Link> <span className="bit-note">{f.modulo.nombre}</span></div>}
                {f.linea && <div><Link className="inv-link" to={enInventario(f.linea.codigo)}>{f.linea.codigo}</Link> <span className="bit-note">{f.linea.nombre}</span></div>}
              </div>
              <div className="bit-note" style={{ overflowWrap: 'anywhere' }}>{f.mensaje}</div>
            </div>
          ))}
        </div>
      )}
      {data && filas.length === 0 && <div className="bit-note py-6 text-center">Nada que revisar: todos los postes activos coinciden con su módulo en el inventario.</div>}
    </div>
  )
}
