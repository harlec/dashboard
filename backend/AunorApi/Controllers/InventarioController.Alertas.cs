using AunorApi.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using R = AunorApi.Services.InventarioReglas;

namespace AunorApi.Controllers;

// Alertas del inventario. Son dos y se quitan solas al corregir:
//   · Pendientes: datos que el activo debería tener y no tiene. Se recalcula cada vez que se guarda.
//   · Revision: avisos puntuales (p. ej. "de baja, pero su IP responde"). Cada uno dice qué campos lo resuelven;
//     al cambiar cualquiera de ellos se borra (RegistrarCambios). Si el dato estaba bien, "Marcar revisado" lo cierra.
public partial class InventarioController
{
    [HttpPost("activos/{id:int}/revisado")]
    public async Task<IActionResult> MarcarRevisado(int id)
    {
        var a = await db.InvActivos.FirstOrDefaultAsync(x => x.Id == id && !x.Eliminado);
        if (a is null) return NotFound();
        var notas = R.LeerRevision(a.Revision);
        if (notas.Count == 0) return Ok(new { a.Id, a.Codigo });
        a.Revision = null; a.ModificadoEn = DateTime.Now;
        RegistrarHistorial(a.Id, "edicion", new Dictionary<string, string?[]> { ["revision"] = [string.Join(" / ", notas.Select(n => n.Nota)), "revisado"] });
        await db.SaveChangesAsync();
        await audit.RegistrarAsync("INVENTARIO_MODIFICADO", $"activo:{id}", $"{a.Codigo} revisado");
        return Ok(new { a.Id, a.Codigo });
    }

    // Al cambiar qué campos pide una categoría, lo que ya no pide deja de faltar
    async Task RecalcularPendientes(InvCategoria cat)
    {
        foreach (var a in await db.InvActivos.Where(x => x.CategoriaId == cat.Id && !x.Eliminado && x.Pendientes != null).ToListAsync())
            a.Pendientes = R.Pendientes(a, cat);
    }
}
