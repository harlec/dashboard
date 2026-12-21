using System.Text.RegularExpressions;
using AunorApi.Data;
using AunorApi.Models;
using AunorApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sos = AunorApi.Services.PostesSosReglas;

namespace AunorApi.Controllers;

// Comunicaciones de campo: postes SOS (módulo CAPE), sus cámaras, postes de monitoreo y puentes, en una sola vista.
// Cada grupo trae su estado si tiene fuente de monitoreo, o "sin_monitoreo" si todavía no la tiene, más lo que dice
// el inventario de cada punto (ubicación, router y chip). Así la vista ya tiene su lugar y solo falta conectar la fuente.
//   Postes SOS → SMS y llamadas (Postes SOS)       Cámaras SOS → correo periódico de cada cámara (camaras_heartbeat)
//   Postes de monitoreo y puentes → pendiente (vendrá de otra aplicación por Gmail)
[ApiController]
[Route("api/campo")]
[Authorize]
public partial class CampoController(AppDbContext db, IConfiguration config) : ControllerBase
{
    const int CamaraOnlineMin = CamaraWorkerService.OnlineMin;   // 90 min, igual que el sistema anterior
    const int CamaraSinDatosHoras = 24;      // más que esto sin correo: la fuente no está informando

    [GeneratedRegex(@"(\d{1,4})\s*$")] private static partial Regex RxNumeroFinal();
    [GeneratedRegex(@"^\s*(pte\.?|puente)\s+", RegexOptions.IgnoreCase)] private static partial Regex RxPrefijoPuente();
    [GeneratedRegex(@"CAM-PT-([A-Za-z]{2})-", RegexOptions.IgnoreCase)] private static partial Regex RxAbrevPuente();

    record Punto(int Id, string Codigo, string Nombre, string? Zona, string Categoria);
    record Equipo(int Id, string Codigo, string Nombre, int? InstaladoEnId, string Categoria, string? Marca);
    record Linea(int InstaladoEnId, string Numero, string? Operador);

    [HttpGet("comunicaciones")]
    public async Task<IActionResult> Comunicaciones()
    {
        var ahora = DateTime.Now;

        // Inventario: puntos, y lo que tienen instalado (módulo CAPE, router) con su chip
        var vigente = db.InvActivos.AsNoTracking().Where(x => !x.Eliminado && x.Estado != InventarioReglas.Retirado);
        var puntos = await vigente.Where(x => x.Categoria.Codigo == "PSOS" || x.Categoria.Codigo == "PMON" || x.Categoria.Codigo == "PTE")
            .Select(x => new Punto(x.Id, x.Codigo, x.Nombre, x.ZonaTexto, x.Categoria.Codigo)).ToListAsync();
        var idsPuntos = puntos.Select(p => p.Id).ToList();
        var equipos = await vigente.Where(x => x.InstaladoEnId != null && idsPuntos.Contains(x.InstaladoEnId.Value) && x.NumeroLinea == null)
            .Select(x => new Equipo(x.Id, x.Codigo, x.Nombre, x.InstaladoEnId, x.Categoria.Codigo, x.Marca)).ToListAsync();
        var idsEquipos = equipos.Select(e => e.Id).ToList();
        var lineas = await vigente.Where(x => x.NumeroLinea != null && x.InstaladoEnId != null && idsEquipos.Contains(x.InstaladoEnId.Value))
            .Select(x => new Linea(x.InstaladoEnId!.Value, x.NumeroLinea!, x.Operador)).ToListAsync();

        object? Instalado(Punto p, string categoria)
        {
            var e = equipos.FirstOrDefault(x => x.InstaladoEnId == p.Id && x.Categoria == categoria);
            if (e is null) return null;
            var l = lineas.FirstOrDefault(x => x.InstaladoEnId == e.Id);
            return new { e.Id, e.Codigo, e.Nombre, e.Marca, linea = l?.Numero, operador = l?.Operador };
        }
        object Inventario(Punto p) => new
        {
            p.Id, p.Codigo, p.Nombre, zona = p.Zona,
            modulo = Instalado(p, "MSOS"), router = Instalado(p, "RTR"),
        };
        int? Numero(string nombre) => RxNumeroFinal().Match(nombre) is { Success: true } m ? int.Parse(m.Groups[1].Value) : null;
        Punto? PuntoSos(int n) => puntos.FirstOrDefault(p => p.Categoria == "PSOS" && Numero(p.Nombre) == n);

        // Postes SOS: estado de la pantalla Postes SOS
        var o = config.GetSection("PostesSos").Get<PostesSosOpciones>() ?? new();
        var postes = await db.PostesSos.AsNoTracking().Where(x => x.Activo).OrderBy(x => x.Numero).ToListAsync();
        await PostesSosController.CargarPerfiles(db, postes, o);
        var sos = postes.Select(p =>
        {
            var e = Sos.Estado(p, ahora, o);
            return new
            {
                numero = p.Numero, etiqueta = p.Numero.ToString("00"), estado = Sos.Codigo(e), probable = Sos.SinComunicacionProbable(p, ahora, o),
                minSinSms = p.UltimoSms is { } u ? (int)(ahora - u).TotalMinutes : (int?)null,
                p.Senal, p.Bateria, p.LlamadaOk, p.LlamadaDuracionSeg,
                inventario = PuntoSos(p.Numero) is { } pt ? Inventario(pt) : null,
            };
        }).ToList();

        // Cámaras por correo (Gmail): según Admin → Configuración → Cámaras (Gmail) son de los postes de monitoreo
        // (por defecto) o de los postes SOS. La hora del correo se guarda en UTC.
        var ahoraUtc = DateTime.UtcNow;
        var grupoCamaras = (await db.Configuraciones.AsNoTracking().Where(c => c.Clave == "camaras_gmail_grupo").Select(c => c.Valor).FirstOrDefaultAsync())?.Trim().ToLowerInvariant();
        var camarasDeSos = grupoCamaras == "sos";
        var heartbeats = await db.CamarasHeartbeat.AsNoTracking().OrderBy(c => c.Camara).ToListAsync();
        string EstadoCamara(int? min) => min is null || min > CamaraSinDatosHoras * 60 ? "sin_datos" : min <= CamaraOnlineMin ? "operativo" : "caido";
        int? MinCorreo(int numero) => heartbeats.FirstOrDefault(h => h.Camara == numero)?.UltimoEmail is { } f ? (int)(ahoraUtc - f).TotalMinutes : null;
        bool TieneCamara(int numero) => heartbeats.Any(h => h.Camara == numero);
        var numerosSos = postes.Select(p => p.Numero).ToHashSet();
        var camaras = heartbeats
            .Where(c => camarasDeSos && numerosSos.Contains(c.Camara))
            .Select(c =>
            {
                int? min = c.UltimoEmail is { } f ? (int)(ahoraUtc - f).TotalMinutes : null;
                var estado = min is null || min > CamaraSinDatosHoras * 60 ? "sin_datos" : min <= CamaraOnlineMin ? "operativo" : "caido";
                return new
                {
                    numero = (int)c.Camara, etiqueta = c.Camara.ToString("00"), estado, minSinCorreo = min,
                    inventario = PuntoSos(c.Camara) is { } pt ? Inventario(pt) : null,
                };
            }).ToList();
        var ultimoCorreo = heartbeats.Max(c => c.UltimoEmail);

        // Caídas reales de cada cámara en los últimos 7 días (historial camaras_caidas; sin fallas de lectura)
        var hace7d = ahoraUtc.AddDays(-7);
        var caidas7d = (await db.CamarasCaidas.AsNoTracking().Where(c => (c.Fin == null || c.Fin >= hace7d) && c.Tipo == CaidasReglas.Real)
                .GroupBy(c => new { c.Grupo, c.Camara }).Select(g => new { g.Key.Grupo, g.Key.Camara, n = g.Count() }).ToListAsync())
            .ToDictionary(x => (x.Grupo, x.Camara), x => x.n);
        int Caidas(string grupo, string camara) => caidas7d.GetValueOrDefault((grupo, camara));

        // Postes de monitoreo y puentes: del inventario, sin fuente de estado todavía
        static string EtiquetaPuente(string nombre) => nombre.StartsWith("CAM-PT-", StringComparison.OrdinalIgnoreCase) ? nombre[7..] : nombre;
        var monitoreo = puntos.Where(p => p.Categoria == "PMON").OrderBy(p => Numero(p.Nombre) ?? 999).ThenBy(p => p.Nombre)
            .Select(p =>
            {
                var n = Numero(p.Nombre);
                var conCamara = !camarasDeSos && n is { } x && TieneCamara(x);
                var min = conCamara ? MinCorreo(n!.Value) : null;
                return new
                {
                    numero = n, etiqueta = n?.ToString("00") ?? p.Nombre,
                    estado = conCamara ? EstadoCamara(min) : "sin_monitoreo", minSinCorreo = min, inventario = Inventario(p),
                    caidas7d = conCamara ? Caidas("monitoreo", n!.Value.ToString("00")) : (int?)null,
                };
            })
            .ToList();
        // Puentes: cada cámara manda "PTE_CARRIZAL_01"; se empareja con CAM-PT-CA-01 (Pte. Carrizal) por nombre del
        // puente (o su abreviatura de 2 letras, o el inicio del nombre) y el número de cámara.
        var hbPuentes = await db.CamarasPuentesHeartbeat.AsNoTracking().ToListAsync();
        CamaraPuenteHeartbeat? CorreoPuente(Punto p)
        {
            var n = Numero(p.Nombre);
            if (n is null) return null;
            var nombre = CamaraWorkerService.SoloLetras(RxPrefijoPuente().Replace((p.Zona ?? "").Split(" · ")[0], ""));
            var abrev = RxAbrevPuente().Match(p.Nombre) is { Success: true } a ? a.Groups[1].Value.ToUpperInvariant() : null;
            return hbPuentes
                .Where(h =>
                {
                    var i = h.Codigo.LastIndexOf('_');
                    if (i <= 0 || !int.TryParse(h.Codigo[(i + 1)..], out var hn) || hn != n) return false;
                    var hNombre = h.Codigo[..i];
                    return hNombre == nombre || hNombre == abrev
                        || (nombre.Length > 0 && hNombre.Length >= 4 && (nombre.StartsWith(hNombre) || hNombre.StartsWith(nombre)));
                })
                .MaxBy(h => h.UltimoEmail);
        }
        var puentes = puntos.Where(p => p.Categoria == "PTE").OrderBy(p => p.Nombre)
            .Select(p =>
            {
                var h = CorreoPuente(p);
                int? min = h?.UltimoEmail is { } f ? (int)(ahoraUtc - f).TotalMinutes : null;
                return new
                {
                    numero = (int?)null, etiqueta = EtiquetaPuente(p.Nombre), estado = h is null ? "sin_monitoreo" : EstadoCamara(min),
                    minSinCorreo = min, codigoCorreo = h is null ? null : "PTE_" + h.Codigo,
                    caidas7d = h is null ? (int?)null : Caidas("puentes", h.Codigo),
                    puente = p.Zona?.Split(" · ")[0], inventario = Inventario(p),
                };
            })
            .ToList();

        return Ok(new
        {
            ahora,
            sos,
            camaras, ultimoCorreoCamaras = ultimoCorreo, camarasDe = camarasDeSos ? "sos" : "monitoreo",
            monitoreo, puentes,
            fuentes = new
            {
                sos = "SMS y llamadas de verificación",
                camaras = camarasDeSos ? "Correo de cada cámara (Gmail)" : null,
                monitoreo = camarasDeSos ? null : "Correo de cada cámara (Gmail)",
                puentes = hbPuentes.Count > 0 ? "Correo de cada cámara (Gmail)" : null,
            },
            ultimoCorreoPuentes = hbPuentes.Max(h => h.UltimoEmail),
        });
    }
}
