import { Routes, Route, Navigate, useLocation } from 'react-router-dom'
import { AuthContext, useAuthProvider } from './hooks/useAuth'
import { useFontScale } from './hooks/useFontScale'
import { WallTopbar }      from './components/WallTopbar'
import { ScaledPage }      from './components/ScaledStage'
import { Login }           from './pages/Login'
import { Dashboard }       from './pages/Dashboard'
import { Vias }            from './pages/Vias'
import { Incidentes }      from './pages/Incidentes'
import { ReporteSLA }      from './pages/ReporteSLA'
import { AnalisisCaidas }  from './pages/AnalisisCaidas'
import { Reportes }        from './pages/Reportes'
import { ReporteDiario }   from './pages/ReporteDiario'
import { Discrepancias }   from './pages/Discrepancias'
import { Transitos }       from './pages/Transitos'
import { AdminLayout }       from './pages/admin/AdminLayout'
import { AdminDashboard }    from './pages/admin/AdminDashboard'
import { AdminEstaciones }   from './pages/admin/Estaciones'
import { AdminVias }         from './pages/admin/Vias'
import { AdminEquipos }      from './pages/admin/Equipos'
import { AdminTiposEquipo }  from './pages/admin/TiposEquipo'
import { AdminMantenimiento } from './pages/admin/Mantenimiento'
import { AdminServicios }     from './pages/admin/Servicios'
import { AdminServicioChecks } from './pages/admin/ServicioChecks'
import { AdminNvrCanales }   from './pages/admin/NvrCanales'
import { AdminRed }          from './pages/admin/RedAdmin'
// Oficios: módulo oculto por ahora (en pruebas). No se importa ni se enruta,
// pero el código sigue intacto en pages/Oficios.tsx — reactivar agregando de
// nuevo el import y la <Route path="/oficios" .../> de abajo.
import { AdminUsuarios }     from './pages/admin/Usuarios'
import { AdminConfiguracion } from './pages/admin/Configuracion'
import { NocMuro }            from './pages/NocMuro'
import { Red }                from './pages/Red'
import { OcrDashboard }       from './pages/OcrDashboard'
import { Bitacora }           from './pages/Bitacora'
import { Inventario }         from './pages/Inventario'
import { PostesSos }          from './pages/PostesSos'
import { RedesComunicaciones } from './pages/RedesComunicaciones'

function AppLayout() {
  useFontScale()
  const { pathname } = useLocation()
  const activo = pathname.startsWith('/admin') ? 'Admin' : pathname.startsWith('/red') ? 'Red' : 'Vías'
  return (
    <ScaledPage>
      <WallTopbar activo={activo} signalStatus="ok" />
      <Routes>
        <Route path="/vias"       element={<Vias />} />
        <Route path="/red"        element={<Red />} />
        <Route path="/admin"      element={<AdminLayout />}>
          <Route index              element={<AdminDashboard />} />
          <Route path="estaciones"  element={<AdminEstaciones />} />
          <Route path="vias"        element={<AdminVias />} />
          <Route path="equipos"     element={<AdminEquipos />} />
          <Route path="tipos-equipo" element={<AdminTiposEquipo />} />
          <Route path="mantenimiento" element={<AdminMantenimiento />} />
          <Route path="servicios"     element={<AdminServicios />} />
          <Route path="servicio-checks" element={<AdminServicioChecks />} />
          <Route path="nvr"         element={<AdminNvrCanales />} />
          <Route path="red"         element={<AdminRed />} />
          <Route path="usuarios"    element={<AdminUsuarios />} />
          <Route path="config"      element={<AdminConfiguracion />} />
        </Route>
        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </ScaledPage>
  )
}

export default function App() {
  const auth = useAuthProvider()

  if (auth.loading) return (
    <div className="flex items-center justify-center min-h-screen text-muted">Cargando…</div>
  )

  // Pantallas "muro" — lienzo propio escalado (1920×1080 vía ScaledStage; el
  // Dashboard/SIGMA en "/" es 1920×1360, escalado a mano) con su propio topbar,
  // sin el AppLayout/MonitorTopbar de siempre.
  const muro = (el: JSX.Element) => auth.user ? el : <Navigate to="/login" replace />
  // Bitácora: solo equipo de TI (rol "ti") y administradores. Pantalla responsive (no usa el lienzo escalado 1920).
  const soloTi = (el: JSX.Element) => !auth.user ? <Navigate to="/login" replace />
    : (auth.user.rol === 'admin' || auth.user.rol === 'ti') ? el : <Navigate to="/" replace />

  return (
    <AuthContext.Provider value={auth}>
      <Routes>
        <Route path="/login" element={
          auth.user ? <Navigate to="/" replace /> : <Login />
        } />
        <Route path="/"                 element={muro(<Dashboard />)} />
        <Route path="/muro/noc"        element={muro(<NocMuro />)} />
        <Route path="/incidentes"      element={muro(<Incidentes />)} />
        <Route path="/reporte"         element={muro(<ReporteSLA />)} />
        <Route path="/analisis-caidas" element={muro(<AnalisisCaidas />)} />
        <Route path="/reportes"        element={muro(<Reportes />)} />
        <Route path="/reporte-diario"  element={muro(<ReporteDiario />)} />
        <Route path="/discrepancias"   element={muro(<Discrepancias />)} />
        <Route path="/transitos"       element={muro(<Transitos />)} />
        <Route path="/ocr"             element={muro(<OcrDashboard />)} />
        <Route path="/postes-sos"      element={muro(<PostesSos />)} />
        <Route path="/redes"           element={muro(<RedesComunicaciones />)} />
        <Route path="/comunicaciones-campo" element={<Navigate to="/redes" replace />} />
        <Route path="/bitacora"        element={soloTi(<Bitacora />)} />
        <Route path="/inventario/:seccion?" element={soloTi(<Inventario />)} />
        <Route path="/*" element={
          auth.user ? <AppLayout /> : <Navigate to="/login" replace />
        } />
      </Routes>
    </AuthContext.Provider>
  )
}
