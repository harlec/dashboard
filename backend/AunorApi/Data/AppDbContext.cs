using AunorApi.Models;
using Microsoft.EntityFrameworkCore;

namespace AunorApi.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Estacion>        Estaciones        { get; set; }
    public DbSet<Via>             Vias              { get; set; }
    public DbSet<TipoEquipo>      TiposEquipo       { get; set; }
    public DbSet<Equipo>          Equipos           { get; set; }
    public DbSet<PingLog>         PingLogs          { get; set; }
    public DbSet<Incidente>       Incidentes        { get; set; }
    public DbSet<CamaraHeartbeat> CamarasHeartbeat  { get; set; }
    public DbSet<CamaraPuenteHeartbeat> CamarasPuentesHeartbeat { get; set; }
    public DbSet<CamaraCaida>     CamarasCaidas     { get; set; }
    public DbSet<CamaraCorreo>    CamarasCorreos    { get; set; }
    public DbSet<Usuario>         Usuarios          { get; set; }
    public DbSet<Configuracion>   Configuraciones   { get; set; }
    public DbSet<Mantenimiento>   Mantenimientos    { get; set; }
    public DbSet<IncidenteGrupo>  IncidenteGrupos   { get; set; }
    public DbSet<EnlaceEvento>    EnlaceEventos     { get; set; }
    public DbSet<Servicio>          Servicios          { get; set; }
    public DbSet<ServicioCheck>     ServicioChecks     { get; set; }
    public DbSet<ServicioCheckLog>  ServicioCheckLogs  { get; set; }
    public DbSet<ServicioIncidente> ServicioIncidentes { get; set; }
    public DbSet<NvrPeaje>          NvrPeajes          { get; set; }
    public DbSet<NvrCanal>          NvrCanales         { get; set; }
    public DbSet<AuditLog>          AuditLogs          { get; set; }
    public DbSet<BitSede>           BitSedes           { get; set; }
    public DbSet<BitCategoria>      BitCategorias      { get; set; }
    public DbSet<BitProveedor>      BitProveedores     { get; set; }
    public DbSet<BitPersonal>       BitPersonas        { get; set; }
    public DbSet<BitPalabraClave>   BitPalabrasClave   { get; set; }
    public DbSet<BitRegistro>       BitRegistros       { get; set; }
    public DbSet<BitRegistroSede>   BitRegistroSedes   { get; set; }
    public DbSet<BitComentario>     BitComentarios     { get; set; }
    public DbSet<InvSede>           InvSedes           { get; set; }
    public DbSet<InvZona>           InvZonas           { get; set; }
    public DbSet<InvCategoria>      InvCategorias      { get; set; }
    public DbSet<InvPersona>        InvPersonas        { get; set; }
    public DbSet<InvArea>           InvAreas           { get; set; }
    public DbSet<InvModelo>           InvModelos           { get; set; }
    public DbSet<InvActivo>         InvActivos         { get; set; }
    public DbSet<InvClase>          InvClases          { get; set; }
    public DbSet<InvRelacionTipo>   InvRelacionTipos   { get; set; }
    public DbSet<InvRelacion>       InvRelaciones      { get; set; }
    public DbSet<InvHistorial>      InvHistorial       { get; set; }
    public DbSet<PosteSos>          PostesSos          { get; set; }
    public DbSet<PosteSosLlamada>   PostesSosLlamadas  { get; set; }
    public DbSet<PosteSosSms>       PostesSosSms       { get; set; }
    public DbSet<PosteSosCaida>     PostesSosCaidas    { get; set; }
    public DbSet<NetDevice>         NetDevices         { get; set; }
    public DbSet<NetLink>           NetLinks           { get; set; }
    public DbSet<NetSample>         NetSamples         { get; set; }
    public DbSet<NetSampleHora>     NetSamplesHora     { get; set; }
    public DbSet<NetAlert>          NetAlerts          { get; set; }

    // JSON_VALUE de SQL Server: ordenar o filtrar por un atributo guardado en InvActivo.Atributos
    public static string? JsonValue(string? json, string ruta) => throw new NotSupportedException("Solo en consultas");

    protected override void OnModelCreating(ModelBuilder m)
    {
        m.HasDbFunction(typeof(AppDbContext).GetMethod(nameof(JsonValue))!).HasName("JSON_VALUE").IsBuiltIn();
        m.Entity<Estacion>(e => { e.ToTable("estaciones"); e.HasKey(x => x.Id); e.Property(x => x.Id).HasColumnName("id"); e.Property(x => x.Nombre).HasColumnName("nombre"); e.Property(x => x.Codigo).HasColumnName("codigo"); e.Property(x => x.Descripcion).HasColumnName("descripcion"); e.Property(x => x.Activo).HasColumnName("activo"); e.Property(x => x.CreadoEn).HasColumnName("creado_en"); });

        m.Entity<Via>(e => { e.ToTable("vias"); e.HasKey(x => x.Id); e.Property(x => x.Id).HasColumnName("id"); e.Property(x => x.EstacionId).HasColumnName("estacion_id"); e.Property(x => x.Numero).HasColumnName("numero"); e.Property(x => x.Nombre).HasColumnName("nombre"); e.Property(x => x.Activo).HasColumnName("activo"); e.Property(x => x.CreadoEn).HasColumnName("creado_en"); e.HasOne(x => x.Estacion).WithMany(x => x.Vias).HasForeignKey(x => x.EstacionId); });

        m.Entity<TipoEquipo>(e => { e.ToTable("tipos_equipo"); e.HasKey(x => x.Id); e.Property(x => x.Id).HasColumnName("id"); e.Property(x => x.Nombre).HasColumnName("nombre"); e.Property(x => x.Icono).HasColumnName("icono"); e.Property(x => x.Descripcion).HasColumnName("descripcion"); e.Property(x => x.Activo).HasColumnName("activo"); e.Property(x => x.CreadoEn).HasColumnName("creado_en"); });

        m.Entity<Equipo>(e => {
            e.ToTable("equipos");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.ViaId).HasColumnName("via_id");
            e.Property(x => x.TipoEquipoId).HasColumnName("tipo_equipo_id");
            e.Property(x => x.Nombre).HasColumnName("nombre");
            e.Property(x => x.Ip).HasColumnName("ip");
            e.Property(x => x.Descripcion).HasColumnName("descripcion");
            e.Property(x => x.CheckPort).HasColumnName("check_port");
            e.Property(x => x.Monitorear).HasColumnName("monitorear");
            e.Property(x => x.EsCritico).HasColumnName("es_critico");
            e.Property(x => x.UltimaLatenciaMs).HasColumnName("ultima_latencia_ms");
            e.Property(x => x.UltimoPingEn).HasColumnName("ultimo_ping_en");
            e.Property(x => x.AgenteInstalado).HasColumnName("agente_instalado");
            e.Property(x => x.Activo).HasColumnName("activo");
            e.Property(x => x.CreadoEn).HasColumnName("creado_en");
            e.HasOne(x => x.Via).WithMany(x => x.Equipos).HasForeignKey(x => x.ViaId);
            e.HasOne(x => x.TipoEquipo).WithMany(x => x.Equipos).HasForeignKey(x => x.TipoEquipoId);
        });

        m.Entity<PingLog>(e => {
            e.ToTable("ping_log");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.EquipoId).HasColumnName("equipo_id");
            e.Property(x => x.Timestamp).HasColumnName("timestamp");
            e.Property(x => x.Estado).HasColumnName("estado");
            e.Property(x => x.LatenciaMs).HasColumnName("latencia_ms");
            e.Property(x => x.DetalleEstado).HasColumnName("detalle_estado");
            e.HasOne(x => x.Equipo).WithMany(x => x.PingLogs).HasForeignKey(x => x.EquipoId);
        });

        m.Entity<Incidente>(e => {
            e.ToTable("incidentes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.EquipoId).HasColumnName("equipo_id");
            e.Property(x => x.Inicio).HasColumnName("inicio");
            e.Property(x => x.Fin).HasColumnName("fin");
            e.Property(x => x.DuracionMin).HasColumnName("duracion_min");
            e.Property(x => x.Tipo).HasColumnName("tipo");
            e.Property(x => x.Motivo).HasColumnName("motivo");
            e.Property(x => x.DetalleEstado).HasColumnName("detalle_estado");
            e.HasOne(x => x.Equipo).WithMany(x => x.Incidentes).HasForeignKey(x => x.EquipoId);
        });

        m.Entity<CamaraHeartbeat>(e => {
            e.ToTable("camaras_heartbeat");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Camara).HasColumnName("camara");
            e.Property(x => x.UltimoEmail).HasColumnName("ultimo_email");
            e.Property(x => x.Asunto).HasColumnName("asunto");
            e.Property(x => x.Remitente).HasColumnName("remitente");
            e.Property(x => x.Creado).HasColumnName("creado");
            e.Property(x => x.Actualizado).HasColumnName("actualizado");
        });

        m.Entity<CamaraPuenteHeartbeat>(e => {
            e.ToTable("camaras_puentes_heartbeat");
            e.HasKey(x => x.Codigo);
            e.Property(x => x.Codigo).HasColumnName("codigo").HasMaxLength(60);
            e.Property(x => x.UltimoEmail).HasColumnName("ultimo_email");
            e.Property(x => x.Asunto).HasColumnName("asunto").HasMaxLength(255);
            e.Property(x => x.Remitente).HasColumnName("remitente").HasMaxLength(150);
            e.Property(x => x.Actualizado).HasColumnName("actualizado");
        });

        m.Entity<CamaraCaida>(e => {
            e.ToTable("camaras_caidas");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Grupo).HasColumnName("grupo").HasMaxLength(20);
            e.Property(x => x.Camara).HasColumnName("camara").HasMaxLength(60);
            e.Property(x => x.Inicio).HasColumnName("inicio");
            e.Property(x => x.Fin).HasColumnName("fin");
            e.Property(x => x.Tipo).HasColumnName("tipo").HasMaxLength(20);
            e.Property(x => x.Motivo).HasColumnName("motivo").HasMaxLength(500);
            e.Property(x => x.Creado).HasColumnName("creado");
            e.HasIndex(x => new { x.Grupo, x.Camara, x.Inicio }).IsUnique();
        });

        m.Entity<CamaraCorreo>(e => {
            e.ToTable("camaras_correos");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Grupo).HasColumnName("grupo").HasMaxLength(20);
            e.Property(x => x.Camara).HasColumnName("camara").HasMaxLength(60);
            e.Property(x => x.Fecha).HasColumnName("fecha");
            e.HasIndex(x => new { x.Grupo, x.Camara, x.Fecha }).IsUnique();
        });

        m.Entity<Usuario>(e => {
            e.ToTable("usuarios");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Username).HasColumnName("username");
            e.Property(x => x.Password).HasColumnName("password");
            e.Property(x => x.Nombre).HasColumnName("nombre");
            e.Property(x => x.Rol).HasColumnName("rol");
            e.Property(x => x.Activo).HasColumnName("activo");
            e.Property(x => x.CreadoEn).HasColumnName("creado_en");
            e.Property(x => x.IntentosFallidos).HasColumnName("intentos_fallidos");
            e.Property(x => x.BloqueadoHasta).HasColumnName("bloqueado_hasta");
        });

        // ── Bitácora (tablas Bit*, columnas PascalCase = nombre de la propiedad) ──
        m.Entity<BitSede>(e => { e.ToTable("BitSede"); e.Property(x => x.Codigo).HasMaxLength(10); e.Property(x => x.Nombre).HasMaxLength(100); e.Property(x => x.Tipo).HasMaxLength(20); });
        m.Entity<BitCategoria>(e => { e.ToTable("BitCategoria"); e.Property(x => x.Nombre).HasMaxLength(100); e.Property(x => x.Segmento).HasMaxLength(30); });
        m.Entity<BitProveedor>(e => { e.ToTable("BitProveedor"); e.Property(x => x.Nombre).HasMaxLength(100); });
        m.Entity<BitPersonal>(e => { e.ToTable("BitPersonal"); e.Property(x => x.Nombre).HasMaxLength(100); e.Property(x => x.SedeBase).HasMaxLength(50); });
        m.Entity<BitPalabraClave>(e => { e.ToTable("BitPalabraClave"); e.Property(x => x.Palabra).HasMaxLength(60); });
        m.Entity<BitRegistro>(e => {
            e.ToTable("BitRegistro");
            e.Property(x => x.Descripcion).HasMaxLength(500);
            e.Property(x => x.Solucion).HasMaxLength(1000);
            e.Property(x => x.Solicitante).HasMaxLength(100);
            e.Property(x => x.EquipoRef).HasMaxLength(100);
            e.HasOne(x => x.Categoria).WithMany().HasForeignKey(x => x.CategoriaId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Responsable).WithMany().HasForeignKey(x => x.ResponsableId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Proveedor).WithMany().HasForeignKey(x => x.ProveedorId).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => x.FechaActividad).IsDescending().HasDatabaseName("IX_BitRegistro_Fecha");
            e.HasIndex(x => x.CategoriaId).HasDatabaseName("IX_BitRegistro_Categoria");
        });
        m.Entity<BitRegistroSede>(e => {
            e.ToTable("BitRegistroSede");
            e.HasKey(x => new { x.RegistroId, x.SedeId });
            e.HasOne(x => x.Registro).WithMany(r => r.Sedes).HasForeignKey(x => x.RegistroId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Sede).WithMany().HasForeignKey(x => x.SedeId).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => x.SedeId).HasDatabaseName("IX_BitRegistroSede_Sede");
        });
        m.Entity<BitComentario>(e => { e.ToTable("BitComentario"); e.Property(x => x.Texto).HasMaxLength(1000); });

        // ── Postes SOS (sqlserver/migration_postes_sos.sql) ──
        m.Entity<PosteSos>(e => {
            e.ToTable("PosteSos"); e.HasKey(x => x.Numero); e.Property(x => x.Numero).ValueGeneratedNever();
            e.Property(x => x.TelefonoSms).HasMaxLength(20); e.Property(x => x.NumeroLlamada).HasMaxLength(20);
            e.Property(x => x.Bateria).HasPrecision(4, 1);
            e.Property(x => x.BatMax).HasPrecision(4, 1); e.Property(x => x.BatMin).HasPrecision(4, 1);
        });
        m.Entity<PosteSosSms>(e => {
            e.ToTable("PosteSosSms"); e.Property(x => x.Telefono).HasMaxLength(20);
            e.Property(x => x.Bateria).HasPrecision(4, 1); e.Property(x => x.BatMin).HasPrecision(4, 1); e.Property(x => x.BatMax).HasPrecision(4, 1);
            e.HasOne<PosteSos>().WithMany().HasForeignKey(x => x.PosteNumero).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.PosteNumero, x.Fecha });
        });
        m.Entity<PosteSosLlamada>(e => {
            e.ToTable("PosteSosLlamada");
            e.HasOne<PosteSos>().WithMany().HasForeignKey(x => x.PosteNumero).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.PosteNumero, x.Fecha });
        });
        m.Entity<PosteSosCaida>(e => {
            e.ToTable("PosteSosCaida");
            e.Property(x => x.Tipo).HasMaxLength(20); e.Property(x => x.Motivo).HasMaxLength(500);
            e.Property(x => x.BateriaInicio).HasPrecision(4, 1); e.Property(x => x.BateriaFin).HasPrecision(4, 1);
            e.Property(x => x.BatMinFin).HasPrecision(4, 1);
            e.HasOne<PosteSos>().WithMany().HasForeignKey(x => x.PosteNumero).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.PosteNumero, x.Inicio }).IsUnique();
        });

        // ── Inventario de activos (sqlserver/migration_inventario.sql) ──
        m.Entity<InvSede>(e => { e.ToTable("InvSede"); e.Property(x => x.Codigo).HasMaxLength(4); e.Property(x => x.Nombre).HasMaxLength(100); e.HasIndex(x => x.Codigo).IsUnique(); });
        m.Entity<InvZona>(e => {
            e.ToTable("InvZona"); e.Property(x => x.Codigo).HasMaxLength(4); e.Property(x => x.Nombre).HasMaxLength(100);
            e.HasOne(x => x.Sede).WithMany().HasForeignKey(x => x.SedeId).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => new { x.SedeId, x.Codigo }).IsUnique();
        });
        m.Entity<InvCategoria>(e => {
            e.ToTable("InvCategoria"); e.Property(x => x.Tipo).HasMaxLength(20); e.Property(x => x.Codigo).HasMaxLength(4); e.Property(x => x.Nombre).HasMaxLength(100);
            e.HasIndex(x => new { x.Tipo, x.Codigo }).IsUnique();
            e.Property(x => x.Campos).HasMaxLength(400);
            e.HasOne<InvClase>().WithMany().HasForeignKey(x => x.ClaseId).OnDelete(DeleteBehavior.NoAction);
        });
        m.Entity<InvClase>(e => {
            e.ToTable("InvClase"); e.Property(x => x.Clave).HasMaxLength(20); e.Property(x => x.Nombre).HasMaxLength(80);
            e.HasIndex(x => x.Clave).IsUnique();
        });
        m.Entity<InvRelacionTipo>(e => {
            e.ToTable("InvRelacionTipo"); e.Property(x => x.Clave).HasMaxLength(30);
            e.Property(x => x.Directo).HasMaxLength(60); e.Property(x => x.Inverso).HasMaxLength(60);
            e.HasIndex(x => x.Clave).IsUnique();
        });
        m.Entity<InvRelacion>(e => {
            e.ToTable("InvRelacion"); e.Property(x => x.DestinoTexto).HasMaxLength(150);
            e.HasOne<InvActivo>().WithMany().HasForeignKey(x => x.OrigenId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<InvActivo>().WithMany().HasForeignKey(x => x.DestinoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Tipo).WithMany().HasForeignKey(x => x.TipoId).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => x.OrigenId); e.HasIndex(x => x.DestinoId);
        });
        m.Entity<InvHistorial>(e => {
            e.ToTable("InvHistorial"); e.Property(x => x.Usuario).HasMaxLength(80); e.Property(x => x.Accion).HasMaxLength(30);
            e.HasOne<InvActivo>().WithMany().HasForeignKey(x => x.ActivoId).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => new { x.ActivoId, x.Fecha });
        });
        m.Entity<InvArea>(e => { e.ToTable("InvArea"); e.Property(x => x.Nombre).HasMaxLength(100); e.HasIndex(x => x.Nombre).IsUnique(); });
        m.Entity<InvModelo>(e => { e.ToTable("InvModelo"); e.Property(x => x.Marca).HasMaxLength(100); e.Property(x => x.Nombre).HasMaxLength(100); e.HasIndex(x => new { x.Marca, x.Nombre }).IsUnique(); });
        m.Entity<InvPersona>(e => {
            e.ToTable("InvPersona");
            e.Property(x => x.Integrantes).HasMaxLength(2000);
            foreach (var p in new[] { nameof(InvPersona.Apellidos), nameof(InvPersona.Nombres), nameof(InvPersona.CodigoSap), nameof(InvPersona.Area), nameof(InvPersona.Puesto), nameof(InvPersona.Correo) })
                e.Property(p).HasMaxLength(100);
            e.HasOne(x => x.Sede).WithMany().HasForeignKey(x => x.SedeId).OnDelete(DeleteBehavior.NoAction);
        });
        m.Entity<InvActivo>(e => {
            e.ToTable("InvActivo");
            e.Property(x => x.Codigo).HasMaxLength(30); e.Property(x => x.Nombre).HasMaxLength(150);
            e.Property(x => x.Estado).HasMaxLength(20); e.Property(x => x.Criticidad).HasMaxLength(10);
            e.Property(x => x.Costo).HasPrecision(12, 2); e.Property(x => x.Moneda).HasMaxLength(3);
            foreach (var p in new[] { nameof(InvActivo.Marca), nameof(InvActivo.Modelo), nameof(InvActivo.Serie), nameof(InvActivo.Hostname), nameof(InvActivo.CodigoInventario) })
                e.Property(p).HasMaxLength(100);
            e.Property(x => x.Dominio).HasMaxLength(100); e.Property(x => x.Virtualizacion).HasMaxLength(10);
            e.Property(x => x.CentroCosto).HasMaxLength(50); e.Property(x => x.NumeroLinea).HasMaxLength(20); e.Property(x => x.PlanTarifario).HasMaxLength(100); e.Property(x => x.Operador).HasMaxLength(50);
            e.Property(x => x.ZonaTexto).HasMaxLength(120); e.Property(x => x.CustodioArea).HasMaxLength(80);
            e.Property(x => x.Ip).HasMaxLength(45); e.Property(x => x.Mac).HasMaxLength(45); e.Property(x => x.Notas).HasMaxLength(1000);
            e.HasOne(x => x.Categoria).WithMany().HasForeignKey(x => x.CategoriaId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Sede).WithMany().HasForeignKey(x => x.SedeId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Zona).WithMany().HasForeignKey(x => x.ZonaId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Persona).WithMany().HasForeignKey(x => x.PersonaId).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => x.Codigo).IsUnique();
        });

        m.Entity<AuditLog>(e => {
            e.ToTable("audit_log");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Fecha).HasColumnName("fecha");
            e.Property(x => x.Usuario).HasColumnName("usuario");
            e.Property(x => x.Ip).HasColumnName("ip");
            e.Property(x => x.Accion).HasColumnName("accion");
            e.Property(x => x.Entidad).HasColumnName("entidad");
            e.Property(x => x.Detalle).HasColumnName("detalle");
        });

        m.Entity<Configuracion>(e => {
            e.ToTable("configuracion");
            e.HasKey(x => x.Clave);
            e.Property(x => x.Clave).HasColumnName("clave");
            e.Property(x => x.Valor).HasColumnName("valor");
        });

        m.Entity<IncidenteGrupo>(e => {
            e.ToTable("incidente_grupos");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Tipo).HasColumnName("tipo");
            e.Property(x => x.EstacionId).HasColumnName("estacion_id");
            e.Property(x => x.ViaId).HasColumnName("via_id");
            e.Property(x => x.Inicio).HasColumnName("inicio");
            e.Property(x => x.Fin).HasColumnName("fin");
            e.Property(x => x.TelegramChatId).HasColumnName("telegram_chat_id");
            e.Property(x => x.TelegramMessageId).HasColumnName("telegram_message_id");
            e.Property(x => x.EquiposAfectados).HasColumnName("equipos_afectados");
            e.Property(x => x.EquiposTotal).HasColumnName("equipos_total");
        });

        m.Entity<EnlaceEvento>(e => {
            e.ToTable("enlace_eventos");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.EquipoId).HasColumnName("equipo_id");
            e.Property(x => x.Inicio).HasColumnName("inicio");
            e.Property(x => x.Fin).HasColumnName("fin");
            e.Property(x => x.DuracionMin).HasColumnName("duracion_min");
            e.Property(x => x.Enlace).HasColumnName("enlace");
            e.Property(x => x.LatenciaMs).HasColumnName("latencia_ms");
            e.Property(x => x.Ttl).HasColumnName("ttl");
            e.HasOne(x => x.Equipo).WithMany().HasForeignKey(x => x.EquipoId);
        });

        m.Entity<Servicio>(e => {
            e.ToTable("servicios");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Nombre).HasColumnName("nombre");
            e.Property(x => x.Descripcion).HasColumnName("descripcion");
            e.Property(x => x.UptimePct).HasColumnName("uptime_pct");
            e.Property(x => x.Activo).HasColumnName("activo");
            e.Property(x => x.CreadoEn).HasColumnName("creado_en");
        });

        m.Entity<ServicioCheck>(e => {
            e.ToTable("servicio_checks");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.ServicioId).HasColumnName("servicio_id");
            e.Property(x => x.Nombre).HasColumnName("nombre");
            e.Property(x => x.TipoCheck).HasColumnName("tipo_check");
            e.Property(x => x.Host).HasColumnName("host");
            e.Property(x => x.Puerto).HasColumnName("puerto");
            e.Property(x => x.Ubicacion).HasColumnName("ubicacion");
            e.Property(x => x.Monitorear).HasColumnName("monitorear");
            e.Property(x => x.Activo).HasColumnName("activo");
            e.Property(x => x.CreadoEn).HasColumnName("creado_en");
            e.Property(x => x.UltimoEstado).HasColumnName("ultimo_estado");
            e.Property(x => x.UltimaLatenciaMs).HasColumnName("ultima_latencia_ms");
            e.Property(x => x.UltimoCheckEn).HasColumnName("ultimo_check_en");
            e.HasOne(x => x.Servicio).WithMany(x => x.Checks).HasForeignKey(x => x.ServicioId);
        });

        m.Entity<ServicioCheckLog>(e => {
            e.ToTable("servicio_check_logs");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.ServicioCheckId).HasColumnName("servicio_check_id");
            e.Property(x => x.Timestamp).HasColumnName("timestamp");
            e.Property(x => x.Estado).HasColumnName("estado");
            e.Property(x => x.LatenciaMs).HasColumnName("latencia_ms");
            e.Property(x => x.Detalle).HasColumnName("detalle");
            e.HasOne(x => x.ServicioCheck).WithMany().HasForeignKey(x => x.ServicioCheckId);
        });

        m.Entity<ServicioIncidente>(e => {
            e.ToTable("servicio_incidentes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.ServicioCheckId).HasColumnName("servicio_check_id");
            e.Property(x => x.Inicio).HasColumnName("inicio");
            e.Property(x => x.Fin).HasColumnName("fin");
            e.Property(x => x.DuracionMin).HasColumnName("duracion_min");
            e.Property(x => x.DetalleEstado).HasColumnName("detalle_estado");
            e.HasOne(x => x.ServicioCheck).WithMany().HasForeignKey(x => x.ServicioCheckId);
        });

        m.Entity<NvrPeaje>(e => {
            e.ToTable("nvr_peaje");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.CoestTransito).HasColumnName("coest_transito");
            e.Property(x => x.Peaje).HasColumnName("peaje");
            e.Property(x => x.Ip).HasColumnName("ip");
            e.Property(x => x.PuertoHttp).HasColumnName("puerto_http");
            e.Property(x => x.Usuario).HasColumnName("usuario");
            e.Property(x => x.PasswordRef).HasColumnName("password_ref");
            e.Property(x => x.RetencionDias).HasColumnName("retencion_dias");
            e.Property(x => x.Activo).HasColumnName("activo");
            e.Property(x => x.CreadoEn).HasColumnName("creado_en");
        });

        m.Entity<NvrCanal>(e => {
            e.ToTable("nvr_canal");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.NvrPeajeId).HasColumnName("nvr_peaje_id");
            e.Property(x => x.Canal).HasColumnName("canal");
            e.Property(x => x.Tipo).HasColumnName("tipo");
            e.Property(x => x.ViaNumero).HasColumnName("via_numero");
            e.Property(x => x.Sentido).HasColumnName("sentido");
            e.Property(x => x.Nombre).HasColumnName("nombre");
            e.Property(x => x.Activo).HasColumnName("activo");
            e.HasOne(x => x.NvrPeaje).WithMany(x => x.Canales).HasForeignKey(x => x.NvrPeajeId);
        });

        m.Entity<Mantenimiento>(e => {
            e.ToTable("mantenimientos");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.EstacionId).HasColumnName("estacion_id");
            e.Property(x => x.ViaId).HasColumnName("via_id");
            e.Property(x => x.EquipoId).HasColumnName("equipo_id");
            e.Property(x => x.Desde).HasColumnName("desde");
            e.Property(x => x.Hasta).HasColumnName("hasta");
            e.Property(x => x.Motivo).HasColumnName("motivo");
            e.Property(x => x.CreadoPor).HasColumnName("creado_por");
            e.Property(x => x.CreadoEn).HasColumnName("creado_en");
        });

        m.Entity<NetDevice>(e => {
            e.ToTable("net_device");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Nombre).HasColumnName("nombre");
            e.Property(x => x.Sitio).HasColumnName("sitio");
            e.Property(x => x.Marca).HasColumnName("marca");
            e.Property(x => x.IpMgmt).HasColumnName("ip_mgmt");
            e.Property(x => x.RolHa).HasColumnName("rol_ha");
            e.Property(x => x.GrupoHa).HasColumnName("grupo_ha");
            e.Property(x => x.SecretRef).HasColumnName("secret_ref");
            e.Property(x => x.ApiKeyEnc).HasColumnName("api_key_enc");
            e.Property(x => x.CertSha256).HasColumnName("cert_sha256");
            e.Property(x => x.Activo).HasColumnName("activo");
        });

        m.Entity<NetLink>(e => {
            e.ToTable("net_link");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.DeviceId).HasColumnName("device_id");
            e.Property(x => x.Interfaz).HasColumnName("interfaz");
            e.Property(x => x.Zona).HasColumnName("zona");
            e.Property(x => x.Rol).HasColumnName("rol");
            e.Property(x => x.MbpsContratadoIn).HasColumnName("mbps_contratado_in");
            e.Property(x => x.MbpsContratadoOut).HasColumnName("mbps_contratado_out");
            e.Property(x => x.UmbralWarnPct).HasColumnName("umbral_warn_pct");
            e.Property(x => x.UmbralCritPct).HasColumnName("umbral_crit_pct");
            e.Property(x => x.MedirAlerta).HasColumnName("medir_alerta");
            e.HasOne(x => x.Device).WithMany().HasForeignKey(x => x.DeviceId);
        });

        m.Entity<NetSample>(e => {
            e.ToTable("net_sample");
            e.HasKey(x => new { x.LinkId, x.TsUtc });
            e.Property(x => x.LinkId).HasColumnName("link_id");
            e.Property(x => x.TsUtc).HasColumnName("ts_utc");
            e.Property(x => x.InBps).HasColumnName("in_bps");
            e.Property(x => x.OutBps).HasColumnName("out_bps");
            e.Property(x => x.UtilInPct).HasColumnName("util_in_pct");
            e.Property(x => x.UtilOutPct).HasColumnName("util_out_pct");
        });

        m.Entity<NetSampleHora>(e => {
            e.ToTable("net_sample_hora");
            e.HasKey(x => new { x.LinkId, x.HoraUtc });
            e.Property(x => x.LinkId).HasColumnName("link_id");
            e.Property(x => x.HoraUtc).HasColumnName("hora_utc");
            e.Property(x => x.InBpsAvg).HasColumnName("in_bps_avg");
            e.Property(x => x.OutBpsAvg).HasColumnName("out_bps_avg");
            e.Property(x => x.InBpsMax).HasColumnName("in_bps_max");
            e.Property(x => x.OutBpsMax).HasColumnName("out_bps_max");
            e.Property(x => x.UtilMaxPct).HasColumnName("util_max_pct");
        });

        m.Entity<NetAlert>(e => {
            e.ToTable("net_alert");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.LinkId).HasColumnName("link_id");
            e.Property(x => x.Tipo).HasColumnName("tipo");
            e.Property(x => x.Severidad).HasColumnName("severidad");
            e.Property(x => x.InicioUtc).HasColumnName("inicio_utc");
            e.Property(x => x.FinUtc).HasColumnName("fin_utc");
            e.Property(x => x.ValorMaxPct).HasColumnName("valor_max_pct");
            e.HasOne(x => x.Link).WithMany().HasForeignKey(x => x.LinkId);
        });
    }
}

public interface IConnectionStringProvider { string ConnectionString { get; } }
public class ConnectionStringProvider(string cs) : IConnectionStringProvider { public string ConnectionString => cs; }
