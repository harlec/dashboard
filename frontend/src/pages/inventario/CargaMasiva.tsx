import { useState } from 'react'
import { inventarioApi, type Catalogos } from '../../api/inventario'
import { Campo, Combo, Modal } from './comun'

// Descargar la plantilla de Excel, llenarla y subirla. Si hay un error no se registra nada.
export function CargaMasiva({ cat, onClose, onCargado }: { cat: Catalogos; onClose: () => void; onCargado: (creados: number) => void }) {
  const [categoriaId, setCategoriaId] = useState(0)
  const [archivo, setArchivo] = useState<File | null>(null)
  const [err, setErr] = useState('')
  const [errores, setErrores] = useState<string[]>([])
  const [subiendo, setSubiendo] = useState(false)

  const subir = async () => {
    if (!archivo) { setErr('Elige el archivo de Excel'); return }
    setSubiendo(true); setErr(''); setErrores([])
    try {
      const r = await inventarioApi.importar(archivo)
      if (r.creados != null) onCargado(r.creados)
      else { setErr(r.error ?? 'No se pudo cargar el archivo'); setErrores(r.errores ?? []) }
    } catch (e) { setErr((e as Error).message) } finally { setSubiendo(false) }
  }

  return (
    <Modal titulo="Carga masiva" onClose={onClose} onGuardar={subir} guardando={subiendo} error={err} textoGuardar="CARGAR">
      <div className="bit-label">1. Descarga la plantilla</div>
      <div className="flex items-end gap-2 mb-4">
        <div style={{ flex: 1 }}>
          <Campo label="Campos para"><Combo value={categoriaId} onChange={v => setCategoriaId(+v)}
            opciones={[{ id: 0, texto: 'Todas las categorías' }, ...cat.categorias.filter(c => c.activo)
              .map(c => ({ id: c.id, texto: `${cat.tipos.find(t => t.id === c.tipo)?.nombre ?? c.tipo} · ${c.nombre}` }))]} /></Campo>
        </div>
        <a className="bit-btn-sec whitespace-nowrap" href={inventarioApi.plantillaUrl(categoriaId || null)} download>Descargar plantilla</a>
      </div>

      <div className="bit-label">2. Llénala y súbela</div>
      <input type="file" accept=".xlsx" aria-label="Archivo de Excel" className="bit-note"
        onChange={e => { setArchivo(e.target.files?.[0] ?? null); setErr(''); setErrores([]) }} />
      <div className="bit-note mt-2">Si una fila tiene un error, no se registra ninguna.</div>

      {errores.length > 0 && (
        <ul role="alert" className="bit-error" style={{ maxHeight: 220, overflowY: 'auto', listStyle: 'disc', paddingLeft: 20, marginTop: 12 }}>
          {errores.map(x => <li key={x}>{x}</li>)}
        </ul>
      )}
    </Modal>
  )
}
