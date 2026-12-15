using System.Text.RegularExpressions;
using AunorApi.Models;
using AunorApi.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using R = AunorApi.Services.InventarioReglas;
using Sos = AunorApi.Services.PostesSosReglas;

namespace AunorApi.Controllers;

// Cruce del inventario con el módulo Postes SOS. El vínculo real es el teléfono: el chip del módulo CAPE
// es el número que envía los SMS y al que se llama para verificar. Si no hay coincidencia por teléfono,
// se usa el número del poste que lleva el nombre del módulo ("Módulo CAPE SOS 07").
public partial class InventarioController
{
    const string CatModuloSos = "MSOS", CatPosteSos = "PSOS";

    [GeneratedRegex(@"SOS\s*0*(\d{1,4})\b", RegexOptions.IgnoreCase)] private static partial Regex RxNumeroSos();
    static int? NumeroSos(string nombre) => RxNumeroSos().Match(nombre) is { Success: true } m ? int.Parse(m.Groups[1].Value) : null;

    PostesSosOpciones OpcionesSos => config.GetSection("PostesSos").Get<PostesSosOpciones>() ?? new();

    static string TextoEstado(PosteEstado e) => e switch
    {
        PosteEstado.Activo => "Operativo (por SMS)",
        PosteEstado.ActivoSinSms => "Responde llamada",
        PosteEstado.SinComunicacion => "Sin comunicación",
        PosteEstado.NoConfirmado => "No confirmado (posible buzón)",
        PosteEstado.VivoSinSms => "Vivo sin SMS (revisar chip o módulo)",
        _ => "Por verificar",
    };

    // Monitoreo en vivo para un poste SOS, su módulo CAPE o el chip del módulo; null para cualquier otro activo
    async Task<object?> Monitoreo(InvActivo a)
    {
        InvActivo? modulo = null;
        if (a.Categoria.Codigo == CatModuloSos) modulo = a;
        else if (a.Categoria.Codigo == CatPosteSos)
            modulo = await db.InvActivos.AsNoTracking().FirstOrDefaultAsync(x => !x.Eliminado && x.InstaladoEnId == a.Id && x.Categoria.Codigo == CatModuloSos);
        else if (a.NumeroLinea != null && a.InstaladoEnId is { } padre)
            modulo = await db.InvActivos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == padre && !x.Eliminado && x.Categoria.Codigo == CatModuloSos);
        if (modulo is null) return null;

        var telInventario = a.NumeroLinea != null && a.InstaladoEnId == modulo.Id ? a.NumeroLinea
            : await db.InvActivos.AsNoTracking().Where(x => !x.Eliminado && x.Estado != R.Retirado && x.InstaladoEnId == modulo.Id && x.NumeroLinea != null)
                .Select(x => x.NumeroLinea).FirstOrDefaultAsync();
        var postes = await db.PostesSos.AsNoTracking().ToListAsync();
        var porTelefono = telInventario is null ? null : postes.FirstOrDefault(p => Sos.NumeroParaLlamar(p) == Sos.Ultimos9(telInventario));
        var p = porTelefono ?? (NumeroSos(modulo.Nombre) is { } n ? postes.FirstOrDefault(x => x.Numero == n) : null);
        if (p is null) return new { poste = (int?)null, aviso = "Este módulo no figura en Postes SOS" };

        var o = OpcionesSos; var ahora = DateTime.Now;
        await PostesSosController.CargarPerfiles(db, [p], o);
        var estado = Sos.Estado(p, ahora, o);
        var telPoste = Sos.NumeroParaLlamar(p);
        return new
        {
            poste = (int?)p.Numero, p.Activo,
            estado = Sos.Codigo(estado), estadoTexto = p.Activo ? TextoEstado(estado) : "Dado de baja en Postes SOS",
            p.UltimoSms, minSinSms = p.UltimoSms is { } u ? (int)(ahora - u).TotalMinutes : (int?)null,
            p.Senal, p.Bateria, p.BatMin, p.BatMax,
            p.LlamadaFecha, p.LlamadaOk, p.LlamadaDuracionSeg,
            telefonoPoste = telPoste, telefonoInventario = telInventario,
            aviso = telPoste is null ? "Postes SOS no tiene teléfono para este poste"
                  : telInventario is null ? "El módulo no tiene chip registrado en el inventario"
                  : telPoste != Sos.Ultimos9(telInventario) ? $"El teléfono de Postes SOS ({telPoste}) no es el chip del módulo en el inventario ({telInventario})"
                  : null,
        };
    }

    // Conciliación: cada poste activo de Postes SOS contra el chip del módulo CAPE de su mismo número en el inventario
    [HttpGet("conciliacion/postes-sos")]
    public async Task<IActionResult> ConciliacionPostesSos()
    {
        var postes = await db.PostesSos.AsNoTracking().Where(x => x.Activo).OrderBy(x => x.Numero).ToListAsync();
        var modulos = await db.InvActivos.AsNoTracking().Where(x => !x.Eliminado && x.Estado != R.Retirado && x.Categoria.Codigo == CatModuloSos)
            .Select(x => new { x.Id, x.Codigo, x.Nombre }).ToListAsync();
        var lineas = await db.InvActivos.AsNoTracking().Where(x => !x.Eliminado && x.Estado != R.Retirado && x.NumeroLinea != null)
            .Select(x => new { x.Id, x.Codigo, x.Nombre, x.NumeroLinea, x.InstaladoEnId }).ToListAsync();
        var equipos = await db.InvActivos.AsNoTracking().Where(x => !x.Eliminado)
            .Select(x => new { x.Id, x.Codigo, x.Nombre }).ToDictionaryAsync(x => x.Id);
        var moduloDe = modulos.Where(m => NumeroSos(m.Nombre) != null).GroupBy(m => NumeroSos(m.Nombre)!.Value).ToDictionary(g => g.Key, g => g.First());

        var filas = new List<object>();
        var coinciden = 0;
        var telefonosPostes = new HashSet<string>();
        foreach (var p in postes)
        {
            var tel = Sos.NumeroParaLlamar(p);
            if (tel != null) telefonosPostes.Add(tel);
            moduloDe.TryGetValue(p.Numero, out var modulo);
            var linea = tel is null ? null : lineas.FirstOrDefault(l => Sos.Ultimos9(l.NumeroLinea) == tel);
            var donde = linea?.InstaladoEnId is { } e && equipos.TryGetValue(e, out var eq) ? eq : null;
            var (estado, mensaje) =
                tel is null ? ("sin_telefono", "Postes SOS no tiene teléfono para este poste") :
                modulo is null ? ("sin_modulo", $"El inventario no tiene el módulo CAPE del poste {p.Numero}") :
                linea is null ? ("no_registrado", $"El número {tel} no está en el inventario") :
                donde?.Id != modulo.Id ? ("otro_equipo", $"El número {tel} está instalado en {donde?.Nombre ?? "ningún equipo"}, no en {modulo.Nombre}") :
                ("ok", "Coincide");
            if (estado == "ok") coinciden++;
            filas.Add(new
            {
                poste = p.Numero, telefono = tel, estado, mensaje,
                linea = linea is null ? null : new { linea.Id, linea.Codigo, linea.Nombre },
                modulo = modulo is null ? null : new { modulo.Id, modulo.Codigo, modulo.Nombre },
            });
        }
        // Módulos del inventario cuyo chip no figura en ningún poste activo
        foreach (var m in modulos.OrderBy(m => m.Nombre))
        {
            var chip = lineas.FirstOrDefault(l => l.InstaladoEnId == m.Id);
            if (chip != null && telefonosPostes.Contains(Sos.Ultimos9(chip.NumeroLinea) ?? "")) continue;
            if (NumeroSos(m.Nombre) is { } n && postes.Any(p => p.Numero == n)) continue;   // ya se reporta en su poste
            filas.Add(new
            {
                poste = NumeroSos(m.Nombre), telefono = chip?.NumeroLinea, estado = "sin_monitoreo",
                mensaje = "Módulo del inventario que no está activo en Postes SOS",
                linea = chip is null ? null : new { chip.Id, chip.Codigo, chip.Nombre },
                modulo = new { m.Id, m.Codigo, m.Nombre },
            });
        }
        return Ok(new { postesActivos = postes.Count, coinciden, filas });
    }
}
