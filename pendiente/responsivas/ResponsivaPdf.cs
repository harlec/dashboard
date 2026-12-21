using AunorApi.Models;
using MigraDocCore.DocumentObjectModel;
using MigraDocCore.Rendering;

namespace AunorApi.Services;

// PDF para imprimir y firmar. El texto es genérico: ajustarlo cuando se tenga el formato oficial.
public static class ResponsivaPdf
{
    const string TextoResponsiva =
        "Declaro haber recibido los equipos detallados en este documento, en buen estado salvo lo indicado en observaciones. " +
        "Me comprometo a usarlos para las labores de la empresa, cuidarlos, avisar de inmediato a Tecnología de Información " +
        "en caso de pérdida, robo o falla, y devolverlos cuando se me solicite o al terminar mi relación laboral. " +
        "Esta versión reemplaza a las anteriores.";

    const string TextoEntrega =
        "Por medio de la presente se deja constancia de la devolución a Tecnología de Información de los equipos " +
        "detallados en este documento, en el estado indicado para cada uno.";

    public static byte[] Generar(InvDocumento d, List<InvEquipoDocumento> equipos)
    {
        var esEntrega = d.Tipo == "Entrega";
        var doc = new Document();
        doc.Info.Title = d.Codigo;
        doc.DefaultPageSetup.PageFormat = PageFormat.A4;
        doc.DefaultPageSetup.LeftMargin = doc.DefaultPageSetup.RightMargin = "1.8cm";
        doc.DefaultPageSetup.TopMargin = doc.DefaultPageSetup.BottomMargin = "1.8cm";
        var normal = doc.Styles["Normal"];
        normal.Font.Name = PdfFontResolver.FontFamily;
        normal.Font.Size = 9.5;

        var s = doc.AddSection();
        var titulo = s.AddParagraph(esEntrega ? "ACTA DE ENTREGA DE EQUIPOS" : "RESPONSIVA DE EQUIPOS");
        titulo.Format.Font.Size = 15;
        titulo.Format.Font.Bold = true;
        titulo.Format.Alignment = ParagraphAlignment.Center;
        var codigo = s.AddParagraph($"{d.Codigo} · {d.Fecha:dd/MM/yyyy}");
        codigo.Format.Alignment = ParagraphAlignment.Center;
        codigo.Format.SpaceAfter = "0.7cm";

        var p = d.Persona;
        var nombre = $"{p.Nombres} {p.Apellidos}".Trim();
        foreach (var (etiqueta, valor) in new[] { ("Responsable", nombre), ("Código SAP", p.CodigoSap), ("Puesto", p.Puesto), ("Área", p.Area), ("Sede", p.Sede?.Nombre) })
        {
            if (string.IsNullOrWhiteSpace(valor)) continue;
            var linea = s.AddParagraph();
            linea.AddFormattedText($"{etiqueta}: ", TextFormat.Bold);
            linea.AddText(valor);
        }

        var texto = s.AddParagraph(esEntrega ? TextoEntrega : TextoResponsiva);
        texto.Format.Alignment = ParagraphAlignment.Justify;
        texto.Format.SpaceBefore = texto.Format.SpaceAfter = "0.5cm";

        var tabla = s.AddTable();
        tabla.Borders.Width = 0.4;
        tabla.Format.Font.Size = 8.5;
        foreach (var ancho in esEntrega ? new[] { "2.6cm", "4.6cm", "3.8cm", "6.4cm" } : new[] { "2.6cm", "6.4cm", "4.6cm", "3.8cm" })
            tabla.AddColumn(ancho);
        var cabecera = tabla.AddRow();
        cabecera.HeadingFormat = true;
        cabecera.Format.Font.Bold = true;
        cabecera.Shading.Color = new Color(0xE8, 0xF5, 0xF1);
        string[] titulos = esEntrega ? ["Código", "Equipo", "Serie / línea", "Estado en que se entrega"] : ["Código", "Equipo", "Marca y modelo", "Serie / línea"];
        for (var i = 0; i < titulos.Length; i++) cabecera.Cells[i].AddParagraph(titulos[i]);

        foreach (var e in equipos)
        {
            var fila = tabla.AddRow();
            var equipo = e.Nombre == e.Categoria ? e.Categoria : $"{e.Categoria}: {e.Nombre}";
            var marca = string.Join(" ", new[] { e.Marca, e.Modelo }.Where(x => !string.IsNullOrWhiteSpace(x)));
            var serie = string.Join(" / ", new[] { e.Serie, e.NumeroLinea }.Where(x => !string.IsNullOrWhiteSpace(x)));
            string[] celdas = esEntrega
                ? [e.Codigo, string.Join(" ", new[] { equipo, marca }.Where(x => x != "")), serie, e.Observacion ?? ""]
                : [e.Codigo, equipo, marca, serie];
            for (var i = 0; i < celdas.Length; i++) fila.Cells[i].AddParagraph(celdas[i]);
        }

        if (!string.IsNullOrWhiteSpace(d.Observaciones))
        {
            var obs = s.AddParagraph();
            obs.Format.SpaceBefore = "0.5cm";
            obs.AddFormattedText("Observaciones: ", TextFormat.Bold);
            obs.AddText(d.Observaciones);
        }

        var firmas = s.AddTable();
        firmas.AddColumn("8.7cm");
        firmas.AddColumn("8.7cm");
        var f = firmas.AddRow();
        f.TopPadding = "2.2cm";
        f.Format.Alignment = ParagraphAlignment.Center;
        f.Cells[0].AddParagraph($"_______________________________\n{(esEntrega ? "Entrega" : "Recibe")}: {nombre}");
        f.Cells[1].AddParagraph($"_______________________________\n{(esEntrega ? "Recibe" : "Entrega")}: Tecnología de Información");

        var render = new PdfDocumentRenderer(true) { Document = doc };
        render.RenderDocument();
        using var ms = new MemoryStream();
        render.PdfDocument.Save(ms, false);
        return ms.ToArray();
    }
}
