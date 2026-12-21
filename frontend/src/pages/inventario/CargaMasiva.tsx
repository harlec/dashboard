import { useState } from 'react'
import { inventarioApi, type Catalogos } from '../../api/inventario'
import { Campo, Combo, Modal } from './comun'

// Descargar la plantilla de Excel (por clase: trae sus atributos), llenarla, validarla y subirla.
// Si hay un error no se registra nada.
export function CargaMasiva({ cat, claseInicial = 0, onClose, onCargado }: {
  cat: Catalogos; claseInicial?: number; onClose: () => void; onCargado: (creados: number) => void
}) {
  const [claseId, setClaseId] = useState(claseInicial)
  const [categoriaId, setCategoriaId] = useState(0)
  const [archivo, setArchivo] = useState<File | null>(null)
  const [err, setErr] = useState('')
  const [errores, setErrores] = useState<string[]>([])
  const [ok, setOk] = useState('')
  const [subiendo, setSubiendo] = useState(false)

  const categorias = cat.categorias.filter(c => c.activo && (!claseId || c.claseId === claseId))
  const clase = cat.clases.find(k => k.id === claseId)

  const enviar = async (soloValidar: boolean) => {
    if (!archivo) { setErr('Elige el archivo de Excel'); return }
    setSubiendo(true); setErr(''); setErrores([]); setOk('')
    try {
      const r = await inventarioApi.importar(archivo, soloValidar)
      if (r.validos != null) setOk(`Todo correcto: ${r.validos} fila(s) listas para cargar.${r.conFaltantes ? ` ${r.conFaltantes} quedarán con la alerta “Faltan datos”.` : ''}`)
      else if (r.creados != null) onCargado(r.creados)
      else { setErr(r.error ?? 'No se pudo cargar el archivo'); setErrores(r.errores ?? []) }
    } catch (e) { setErr((e as Error).message) } finally { setSubiendo(false) }
  }

  return (
    <Modal titulo="Carga masiva" onClose={onClose} onGuardar={() => enviar(false)} guardando={subiendo} error={err} textoGuardar="CARGAR">
      <div className="bit-label">1. Descarga la plantilla</div>
      <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr auto', gap: 10, alignItems: 'end', marginBottom: 6 }}>
        <Campo label="Clase"><Combo value={claseId} onChange={v => { setClaseId(+v); setCategoriaId(0) }}
          opciones={[{ id: 0, texto: 'Todas (plantilla general)' }, ...cat.clases.map(k => ({ id: k.id, texto: k.nombre }))]} /></Campo>
        <Campo label="Categoría (opcional)"><Combo value={categoriaId} onChange={v => setCategoriaId(+v)}
          opciones={[{ id: 0, texto: 'Todas las de la clase' }, ...categorias
            .map(c => ({ id: c.id, texto: `${cat.tipos.find(t => t.id === c.tipo)?.prefijo ?? c.tipo}-${c.codigo} · ${c.nombre}` }))]} /></Campo>
        <a className="bit-btn-sec whitespace-nowrap" href={inventarioApi.plantillaUrl(categoriaId || null, categoriaId ? null : claseId || null)} download>Descargar plantilla</a>
      </div>
      <div className="bit-note mb-4">{clase
        ? `Trae las columnas comunes y los atributos de ${clase.nombre} (${clase.atributos.length}), con listas desplegables donde corresponde.`
        : 'La plantilla general trae todas las columnas comunes, sin los atributos propios de cada clase.'}</div>

      <div className="bit-label">2. Llénala, valídala y súbela</div>
      <div className="flex flex-wrap items-center gap-3">
        <input type="file" accept=".xlsx" aria-label="Archivo de Excel" className="bit-note"
          onChange={e => { setArchivo(e.target.files?.[0] ?? null); setErr(''); setErrores([]); setOk('') }} />
        <button type="button" className="bit-btn-sec" disabled={subiendo || !archivo} onClick={() => enviar(true)}>Validar sin cargar</button>
      </div>
      <div className="bit-note mt-2">Si una fila tiene un error, no se registra ninguna. Validar revisa todo sin guardar nada.</div>
      {ok && <div role="status" className="mt-3" style={{ color: 'oklch(var(--c-ok))', fontWeight: 600 }}>{ok}</div>}

      {errores.length > 0 && (
        <ul role="alert" className="bit-error" style={{ maxHeight: 220, overflowY: 'auto', listStyle: 'disc', paddingLeft: 20, marginTop: 12 }}>
          {errores.map(x => <li key={x}>{x}</li>)}
        </ul>
      )}
    </Modal>
  )
}
