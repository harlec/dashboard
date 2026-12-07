import { useCallback, useEffect, useState } from 'react'
import { postesSosApi, type PosteSos } from '../../api/postesSos'

// Admin → Configuración → Postes SOS: qué postes están en servicio. Un poste deshabilitado no se muestra en
// Operación → Postes SOS ni se le llama; conserva su teléfono e historial.
export function PostesSosConfig() {
  const [postes, setPostes] = useState<PosteSos[] | null>(null)
  const [guardando, setGuardando] = useState<number | null>(null)
  const [err, setErr] = useState('')

  const cargar = useCallback(() => postesSosApi.listar().then(d => setPostes(d.postes)).catch(e => setErr(e.message)), [])
  useEffect(() => { cargar() }, [cargar])

  const alternar = async (p: PosteSos) => {
    setGuardando(p.numero); setErr('')
    try {
      // telefonoSms null = el backend conserva el que tiene; numeroLlamada se reenvía porque null lo borraría
      await postesSosApi.editar(p.numero, { telefonoSms: null, numeroLlamada: p.numeroLlamada, activo: !p.activo })
      await cargar()
    } catch (e) { setErr((e as Error).message) } finally { setGuardando(null) }
  }

  const habilitados = postes?.filter(p => p.activo).length ?? 0

  return (
    <div className="bg-surface rounded-xl p-4 border border-border" style={{ gridColumn: '1 / -1' }}>
      <div className="font-bold text-sm text-[color:var(--tx)] mb-0.5">Postes en servicio</div>
      <div className="text-xs text-muted mb-3">
        Clic para habilitar o deshabilitar; se guarda al instante. Los deshabilitados no se muestran en Operación → Postes SOS ni se les llama.
        {postes && ` Habilitados: ${habilitados} de ${postes.length}.`}
      </div>
      {err && <div role="alert" className="text-xs mb-2 text-red-500">{err}</div>}
      {!postes && !err && <div className="text-xs text-muted">Cargando…</div>}
      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(64px, 1fr))', gap: 8 }}>
        {postes?.map(p => (
          <button key={p.numero} type="button" onClick={() => alternar(p)} disabled={guardando !== null} aria-pressed={p.activo}
            title={p.activo ? `Poste ${p.numero}: habilitado` : `Poste ${p.numero}: deshabilitado`}
            className={`py-2 rounded-lg text-base font-bold transition-all hover:brightness-110 disabled:opacity-60 ${p.activo ? 'bg-brand text-white' : 'bg-surface-3 text-muted line-through'}`}>
            {p.numero}
          </button>
        ))}
      </div>
    </div>
  )
}
