# Responsivas de inventario (en pausa)

Trabajo a medias, sacado del proyecto el 2026-12-21 para poder compilar y desplegar.
Para retomarlo, devolver los archivos a su lugar:

- `InventarioController.Responsivas.cs` → `backend/AunorApi/Controllers/`
- `ResponsivaPdf.cs` → `backend/AunorApi/Services/`

Falta antes de que compile:
- Modelos `InvAsignacion` (historial de responsables), `InvDocumento` (responsiva / acta de entrega, con `CodigoDe`,
  `Cerrada`, `Version`...) y el record `InvEquipoDocumento`.
- Propiedad `EnResponsiva` en `InvActivo` (bool?) e `InvCategoria` (bool).
- `DbSet` `InvAsignaciones` e `InvDocumentos` y su mapeo en `AppDbContext`.
- La pantalla en el frontend (no hay nada todavía).
- Correr `sqlserver/migration_inventario_responsivas.sql` en el servidor (no está aplicada).
