import { useEffect, useState, type ReactNode } from 'react'
import { createPortal } from 'react-dom'

// Dibuja un diálogo sobre la ventana visible. Dentro de ScaledPage no sirve position:fixed:
// el transform del lienzo lo centra respecto a toda la página y obliga a hacer scroll para verlo.
// Se saca al <body> y se le aplica la misma escala del lienzo con zoom (que no tiene ese efecto).
export function EnVentana({ children }: { children: ReactNode }) {
  const [escala, setEscala] = useState(() => window.innerWidth / 1920)

  useEffect(() => {
    const calcular = () => setEscala(window.innerWidth / 1920)
    window.addEventListener('resize', calcular)
    return () => window.removeEventListener('resize', calcular)
  }, [])

  return createPortal(
    <div style={{ zoom: escala, fontFamily: 'var(--app-font)', color: 'var(--tx)' }}>{children}</div>,
    document.body)
}
