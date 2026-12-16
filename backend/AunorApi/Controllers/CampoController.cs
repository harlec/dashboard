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
                };
            })
            .ToList();
        var puentes = puntos.Where(p => p.Categoria == "PTE").OrderBy(p => p.Nombre)
            .Select(p => new
            {
                numero = (int?)null, etiqueta = EtiquetaPuente(p.Nombre), estado = "sin_monitoreo",
                puente = p.Zona?.Split(" · ")[0], inventario = Inventario(p),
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
                puentes = (string?)null,
            },
        });
    }
}
