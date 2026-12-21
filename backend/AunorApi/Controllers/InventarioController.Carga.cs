using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AunorApi.Models;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using R = AunorApi.Services.InventarioReglas;

namespace AunorApi.Controllers;

// Carga masiva: se descarga una plantilla de Excel, se llena y se sube.
// Es todo o nada: si una fila tiene un error no se registra ninguna, así se puede corregir y volver a subir.
public partial class InventarioController
{
    const int MaxFilasCarga = 2000;
    const long MaxBytesCarga = 5 * 1024 * 1024;

    // Campo = id de InventarioReglas.Campos; null = la columna va en todas las plantillas
    static readonly (string Titulo, string? Campo)[] ColumnasCarga =
    [
        ("Categoría", null), ("Sede", null), ("Tipo de servidor", "virtualizacion"), ("Host físico", "virtualizacion"), ("Zona / vía", "zona"), ("Ubicación", null),
        ("Instalado en", "instaladoEn"), ("Nombre", null), ("Responsable", "responsable"), ("Área custodia", "responsable"),
        ("Estado", null), ("Criticidad", "criticidad"), ("N.º de línea", "numeroLinea"), ("Operador", "operador"), ("Plan tarifario", "plan"),
        ("Centro de costo", "centroCosto"), ("Marca", "marca"), ("Modelo", "modelo"), ("Número de serie", "serie"),
        ("Hostname", "hostname"), ("Dominio", "dominio"), ("Dirección IP", "ip"), ("MAC", "mac"), ("Código de inventario", "codigoInventario"),
        ("Fecha de compra", "fechaCompra"), ("Fin de garantía", "garantiaFin"), ("Costo", "costo"), ("Moneda", "costo"),
        ("N.º correlativo", null), ("Notas", null),
    ];

    // Compara textos sin importar tildes, mayúsculas ni espacios repetidos
    static string Clave(string? s)
    {
        var d = (s ?? "").Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark);
        return Regex.Replace(new string(d.ToArray()), @"\s+", " ").Trim().ToLowerInvariant();
    }

    static string Etiqueta(InvCategoria c) => $"{R.Prefijo(c.Tipo, c.Codigo)} · {c.Nombre}";
    static string NombreCompleto(InvPersona p) => $"{p.Apellidos} {p.Nombres}".Trim();

    [HttpGet("plantilla")]
    public async Task<IActionResult> Plantilla([FromQuery] int? categoriaId, [FromQuery] int? claseId)
    {
        var categorias = await db.InvCategorias.AsNoTracking()
            .Where(x => x.Activo && (categoriaId == null || x.Id == categoriaId) && (claseId == null || x.ClaseId == claseId))
            .OrderBy(x => x.Tipo).ThenBy(x => x.Nombre).ToListAsync();
        if (categorias.Count == 0) return Mal("La categoría no existe o está desactivada");
        // Atributos de la clase (de la elegida o de la categoría): sus columnas propias se suman y los del JSON van al final
        var claseDe = claseId ?? (categoriaId != null ? categorias[0].ClaseId : null);
        var clase = claseDe is { } k ? await db.InvClases.AsNoTracking().FirstOrDefaultAsync(x => x.Id == k) : null;
        var def = clase is null ? [] : (JsonNode.Parse(clase.AtributosDef) as JsonArray ?? []).OfType<JsonObject>().OrderBy(d => (int?)d["orden"] ?? 99).ToList();
        var deClase = def.Where(d => (string?)d["origen"] != "json")
            .Select(d => (string)d["clave"]! switch { "planTarifario" => "plan", "instalado_en" => "instaladoEn", var c => c }).ToHashSet();
        var jsonDef = def.Where(d => (string?)d["origen"] == "json").ToList();
        var areas = await db.InvAreas.AsNoTracking().Where(x => x.Activo).OrderBy(x => x.Nombre).Select(x => x.Nombre).ToListAsync();
        var sedes = await db.InvSedes.AsNoTracking().Where(x => x.Activo).OrderBy(x => x.Nombre).ToListAsync();
        var zonas = await db.InvZonas.AsNoTracking().Include(x => x.Sede).Where(x => x.Activo).OrderBy(x => x.Sede.Nombre).ThenBy(x => x.Codigo).ToListAsync();
        var personas = await db.InvPersonas.AsNoTracking().Where(x => x.Activo).OrderBy(x => x.Apellidos).ThenBy(x => x.Nombres).ToListAsync();

        var visibles = categorias.SelectMany(R.CamposDe).ToHashSet();
        var columnas = ColumnasCarga.Where(c => (categoriaId == null && claseId == null) || c.Campo is null || visibles.Contains(c.Campo) || deClase.Contains(c.Campo))
            .Select(c => c.Titulo).ToList();
        var fechasJson = jsonDef.Where(d => (string?)d["tipo"] == "fecha").Select(d => (string)d["etiqueta"]!).ToHashSet();
        columnas.InsertRange(columnas.IndexOf("N.º correlativo"), jsonDef.Select(d => (string)d["etiqueta"]!).Where(e => !columnas.Contains(e)));

        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Carga");
        var listas = wb.Worksheets.Add("Listas");

        for (var i = 0; i < columnas.Count; i++)
        {
            ws.Cell(1, i + 1).Value = columnas[i];
            // como texto, para que Excel no convierta líneas, series ni códigos en números
            if (fechasJson.Contains(columnas[i])) ws.Column(i + 1).Style.NumberFormat.Format = "dd/MM/yyyy";
            else if (columnas[i] is not ("Fecha de compra" or "Fin de garantía" or "Costo")) ws.Column(i + 1).Style.NumberFormat.Format = "@";
            else ws.Column(i + 1).Style.NumberFormat.Format = columnas[i] == "Costo" ? "#,##0.00" : "dd/MM/yyyy";
            ws.Column(i + 1).Width = columnas[i] is "Categoría" or "Responsable" or "Nombre" ? 34 : 20;
        }
        var head = ws.Range(1, 1, 1, columnas.Count);
        head.Style.Font.Bold = true; head.Style.Fill.BackgroundColor = XLColor.FromHtml("#1F4E5F"); head.Style.Font.FontColor = XLColor.White;
        ws.SheetView.FreezeRows(1);

        var col = 0;
        void Lista(string titulo, IEnumerable<string> valores)
        {
            var v = valores.ToList();
            col++;
            listas.Cell(1, col).Value = titulo;
            listas.Cell(1, col).Style.Font.Bold = true;
            for (var i = 0; i < v.Count; i++) listas.Cell(i + 2, col).Value = v[i];
            var destino = columnas.IndexOf(titulo) + 1;
            if (destino > 0 && v.Count > 0)
                ws.Range(2, destino, MaxFilasCarga + 1, destino).CreateDataValidation().List(listas.Range(2, col, v.Count + 1, col));
        }
        Lista("Categoría", categorias.Select(Etiqueta));
        Lista("Sede", sedes.Select(s => s.Nombre));
        Lista("Responsable", personas.Select(NombreCompleto));
        Lista("Estado", R.Estados.Values);
        Lista("Criticidad", R.Criticidades.Values);
        Lista("Moneda", ["PEN", "USD"]);
        Lista("Dominio", R.Dominios);
        Lista("Tipo de servidor", R.Virtualizaciones.Values);
        Lista("Área custodia", areas);
        foreach (var d in jsonDef)
        {
            if ((string?)d["tipo"] == "bool") Lista((string)d["etiqueta"]!, ["Sí", "No"]);
            else if (d["opciones"] is JsonArray ops) Lista((string)d["etiqueta"]!, ops.Select(o => (string)o!));
        }

        // Las zonas dependen de la sede: se listan como referencia, sin desplegable
        col++;
        listas.Cell(1, col).Value = "Sede de la zona"; listas.Cell(1, col + 1).Value = "Zona / vía (código)"; listas.Cell(1, col + 2).Value = "Nombre de la zona";
        listas.Range(1, col, 1, col + 2).Style.Font.Bold = true;
        for (var i = 0; i < zonas.Count; i++)
        {
            listas.Cell(i + 2, col).Value = zonas[i].Sede.Nombre;
            listas.Cell(i + 2, col + 1).Value = zonas[i].Codigo;
            listas.Cell(i + 2, col + 2).Value = zonas[i].Nombre;
        }
        // Marcas y modelos, como referencia para escribirlos igual
        col += 4;
        listas.Cell(1, col).Value = "Marca (referencia)"; listas.Cell(1, col + 1).Value = "Modelo (referencia)";
        listas.Range(1, col, 1, col + 1).Style.Font.Bold = true;
        var modelos = await db.InvModelos.AsNoTracking().Where(x => x.Activo).OrderBy(x => x.Marca).ThenBy(x => x.Nombre).ToListAsync();
        for (var i = 0; i < modelos.Count; i++) { listas.Cell(i + 2, col).Value = modelos[i].Marca; listas.Cell(i + 2, col + 1).Value = modelos[i].Nombre; }

        listas.Columns().AdjustToContents(1, 200, 10, 50);

        var ayuda = wb.Worksheets.Add("Instrucciones");
        string[] texto =
        [
            "Llena una fila por activo en la hoja Carga. No cambies los títulos.",
            "Obligatorios: Categoría y Sede. Si a un equipo le falta marca, modelo, serie, fecha de compra, garantía o costo, se carga igual y queda con la alerta “Faltan datos”.",
            clase is null ? "Plantilla general: todas las categorías." : $"Plantilla de la clase {clase.Nombre}: trae sus atributos (los del final son propios de la clase).",
            "Nombre vacío: se usa el de la categoría. Estado vacío: En uso.",
            "Ubicación: texto libre (km 440+000 · S-N, Vía 3, Sala de equipos…). Área custodia: si el responsable es un área y no una persona.",
            "Fechas en formato día/mes/año. Costo sin símbolo de moneda; en telefonía, sin IGV.",
            "N.º correlativo: solo si el equipo ya tiene número. Vacío: el sistema asigna el siguiente.",
            "El responsable debe estar registrado en Inventario → Personas.",
            "Instalado en: código o nombre de un equipo ya registrado (carga primero los postes y puentes, luego los equipos y al final las líneas).",
            "Máquinas virtuales: en Host físico pon el código o hostname del servidor ya registrado (carga primero los físicos).",
            $"Máximo {MaxFilasCarga} filas. Si una fila tiene un error, no se registra ninguna.",
        ];
        for (var i = 0; i < texto.Length; i++) ayuda.Cell(i + 1, 1).Value = texto[i];
        ayuda.Column(1).Width = 100;

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        var sufijo = categoriaId != null ? $"_{R.Prefijo(categorias[0].Tipo, categorias[0].Codigo)}" : clase != null ? $"_{clase.Clave}" : "";
        return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"plantilla_inventario{sufijo}.xlsx");
    }

    // Atributos de la clase de la categoría, tal como vienen en sus columnas (fechas de Excel → AAAA-MM-DD, Sí/No → true/false)
    static Dictionary<string, JsonElement>? AtributosDeFila(InvCategoria cat, Dictionary<int, List<JsonObject>> jsonPorClase, Func<string, IXLCell?> celda)
    {
        if (cat.ClaseId is not { } k || !jsonPorClase.TryGetValue(k, out var defs) || defs.Count == 0) return null;
        var r = new Dictionary<string, JsonElement>();
        foreach (var d in defs)
        {
            if (celda((string)d["etiqueta"]!) is not { } c) continue;
            var v = (string?)d["tipo"] switch
            {
                "fecha" when c.Value.IsDateTime => c.Value.GetDateTime().ToString("yyyy-MM-dd"),
                "fecha" when DateTime.TryParseExact(Texto(c), "d/M/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) => f.ToString("yyyy-MM-dd"),
                "bool" => Clave(Texto(c)) switch { "si" or "true" or "1" => "true", "no" or "false" or "0" => "false", var t => t },
                _ => Texto(c),
            };
            if (v != "") r[(string)d["clave"]!] = JsonSerializer.SerializeToElement(v);
        }
        return r;
    }

    static string Texto(IXLCell c) =>
        c.Value.IsNumber ? c.Value.GetNumber().ToString("0.##########", CultureInfo.InvariantCulture) : c.GetString().Trim();

    static bool Fecha(IXLCell? c, out DateTime? fecha)
    {
        fecha = null;
        if (c is null) return true;
        if (c.Value.IsDateTime) { fecha = c.Value.GetDateTime().Date; return true; }
        var t = Texto(c);
        if (t == "") return true;
        if (!DateTime.TryParseExact(t, ["d/M/yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)) return false;
        fecha = f; return true;
    }

    static bool Monto(IXLCell? c, out decimal? monto)
    {
        monto = null;
        if (c is null) return true;
        if (c.Value.IsNumber)
        {
            var n = c.Value.GetNumber();
            if (Math.Abs(n) > 9_999_999_999d) return false;
            monto = Math.Round((decimal)n, 2); return true;
        }
        var t = Texto(c);
        if (t == "") return true;
        if (Regex.IsMatch(t, @"^\d+,\d{1,2}$")) t = t.Replace(',', '.');      // coma decimal
        if (!decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out var m)) return false;
        monto = m; return true;
    }

    [HttpPost("importar")]
    [RequestSizeLimit(MaxBytesCarga)]
    public async Task<IActionResult> Importar(IFormFile? archivo, [FromQuery] bool soloValidar = false)
    {
        if (archivo is null || archivo.Length == 0) return Mal("Elige el archivo de Excel");
        if (archivo.Length > MaxBytesCarga) return Mal("El archivo supera los 5 MB");

        XLWorkbook wb;
        try { wb = new XLWorkbook(archivo.OpenReadStream()); }
        catch (Exception) { return Mal("No se pudo leer el archivo. Debe ser un Excel .xlsx"); }
        using var _ = wb;

        var ws = wb.Worksheets.FirstOrDefault(x => x.Name == "Carga") ?? wb.Worksheets.First();
        var columnas = new Dictionary<string, int>();
        foreach (var c in ws.Row(1).CellsUsed()) columnas.TryAdd(Clave(c.GetString()), c.Address.ColumnNumber);
        if (!columnas.ContainsKey(Clave("Categoría")) || !columnas.ContainsKey(Clave("Sede")))
            return Mal("Faltan las columnas Categoría y Sede. Usa la plantilla descargada");

        var filas = ws.RowsUsed().Where(f => f.RowNumber() > 1 && columnas.Values.Any(i => Texto(f.Cell(i)) != "")).Take(MaxFilasCarga + 1).ToList();
        if (filas.Count == 0) return Mal("La hoja no tiene filas para cargar");
        if (filas.Count > MaxFilasCarga) return Mal($"Se admiten hasta {MaxFilasCarga} filas por archivo");

        var categorias = await db.InvCategorias.AsNoTracking().Where(x => x.Activo).ToListAsync();
        // Atributos JSON de cada clase: se leen de la columna con su etiqueta
        var jsonPorClase = (await db.InvClases.AsNoTracking().ToListAsync()).ToDictionary(k => k.Id,
            k => (JsonNode.Parse(k.AtributosDef) as JsonArray ?? []).OfType<JsonObject>().Where(d => (string?)d["origen"] == "json").ToList());
        var sedes = await db.InvSedes.AsNoTracking().Where(x => x.Activo).ToListAsync();
        var zonas = await db.InvZonas.AsNoTracking().Where(x => x.Activo).ToListAsync();
        var personas = await db.InvPersonas.AsNoTracking().Where(x => x.Activo).ToListAsync();
        var codigos = (await db.InvActivos.AsNoTracking().Select(x => x.Codigo).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var fisicos = await db.InvActivos.AsNoTracking().Where(x => !x.Eliminado && x.Virtualizacion == "Fisico").ToListAsync();
        var equipos = await db.InvActivos.AsNoTracking().Where(x => !x.Eliminado && x.NumeroLinea == null).Select(x => new { x.Id, x.Codigo, x.Nombre }).ToListAsync();
        var errores = new List<string>();
        var nuevos = new List<(InvActivo Activo, string Prefijo, int? Correlativo, int Fila)>();
        var series = new Dictionary<(string, string), int>();
        var lineas = new Dictionary<string, int>();
        var correlativos = new Dictionary<string, int>();   // correlativo fijado a mano → fila
        var ahora = DateTime.Now;

        foreach (var fila in filas)
        {
            var n = fila.RowNumber();
            void Error(string m) => errores.Add($"Fila {n}: {m}");
            IXLCell? Celda(string titulo) => columnas.TryGetValue(Clave(titulo), out var i) ? fila.Cell(i) : null;
            string? T(string titulo) => Celda(titulo) is { } c ? Limpio(Texto(c)) : null;
            var antes = errores.Count;

            // Categoría: "HW-NB · Laptop", "HW-NB" o solo el nombre
            var textoCat = Clave(T("Categoría"));
            var cats = categorias.Where(c => Clave(Etiqueta(c)) == textoCat || Clave(R.Prefijo(c.Tipo, c.Codigo)) == textoCat).ToList();
            if (cats.Count == 0) cats = categorias.Where(c => Clave(c.Nombre) == textoCat).ToList();
            if (cats.Count != 1) Error(textoCat == "" ? "falta la categoría" : $"la categoría “{T("Categoría")}” no existe o se repite; elígela de la lista");

            var textoSede = Clave(T("Sede"));
            var sede = sedes.FirstOrDefault(s => Clave(s.Nombre) == textoSede) ?? sedes.FirstOrDefault(s => Clave(s.Codigo) == textoSede);
            if (sede is null) Error(textoSede == "" ? "falta la sede" : $"la sede “{T("Sede")}” no existe");

            int? zonaId = null;
            if (T("Zona / vía") is { } textoZona && sede is not null)
            {
                var z = zonas.FirstOrDefault(x => x.SedeId == sede.Id && Clave(x.Codigo) == Clave(textoZona))
                    ?? zonas.FirstOrDefault(x => x.SedeId == sede.Id && Clave(x.Nombre) == Clave(textoZona));
                if (z is null) Error($"la zona “{textoZona}” no pertenece a {sede.Nombre}"); else zonaId = z.Id;
            }

            int? personaId = null;
            if (T("Responsable") is { } textoPersona)
            {
                var k = Clave(textoPersona);
                var ps = personas.Where(p => Clave(NombreCompleto(p)) == k || Clave($"{p.Nombres} {p.Apellidos}") == k
                    || Clave(p.CodigoSap) == k || Clave(p.Correo) == k).ToList();
                if (ps.Count == 1) personaId = ps[0].Id;
                else Error(ps.Count == 0 ? $"“{textoPersona}” no está en Personas" : $"hay varias personas que coinciden con “{textoPersona}”; usa su código SAP o correo");
            }

            string? Opcion(string titulo, IReadOnlyDictionary<string, string> opciones)
            {
                if (T(titulo) is not { } v) return null;
                var o = opciones.FirstOrDefault(x => Clave(x.Value) == Clave(v) || Clave(x.Key) == Clave(v)).Key;
                if (o is null) Error($"{titulo.ToLowerInvariant()} “{v}” no es válido");
                return o;
            }
            var estado = Opcion("Estado", R.Estados);
            var virtualizacion = Opcion("Tipo de servidor", R.Virtualizaciones);
            int? hostId = null;
            if (T("Host físico") is { } textoHost)
            {
                var hs = fisicos.Where(h => Clave(h.Codigo) == Clave(textoHost) || Clave(h.Hostname) == Clave(textoHost)).ToList();
                if (hs.Count != 1) Error($"el host “{textoHost}” no es un servidor físico registrado (usa su código)");
                else if (!R.EsVirtual(virtualizacion)) Error("solo una máquina virtual lleva host físico");
                else hostId = hs[0].Id;
            }
            var criticidad = Opcion("Criticidad", R.Criticidades);
            int? instaladoEn = null;
            if (T("Instalado en") is { } textoEquipo)
            {
                var k = Clave(textoEquipo);
                var es = equipos.Where(e => Clave(e.Codigo) == k || Clave(e.Nombre) == k).ToList();
                if (es.Count == 1) instaladoEn = es[0].Id;
                else Error(es.Count == 0 ? $"“{textoEquipo}” no está registrado" : $"hay varios equipos llamados “{textoEquipo}”; usa el código");
            }

            if (!Fecha(Celda("Fecha de compra"), out var compra)) Error("la fecha de compra no es válida (día/mes/año)");
            if (!Fecha(Celda("Fin de garantía"), out var garantia)) Error("el fin de garantía no es válido (día/mes/año)");
            if (!Monto(Celda("Costo"), out var costo)) Error("el costo no es un número válido");

            int? correlativo = null;
            if (T("N.º correlativo") is { } textoNum)
            {
                if (int.TryParse(textoNum, out var num) && num >= 1 && num <= R.MaxCorrelativo) correlativo = num;
                else Error($"el correlativo debe ser un número entre 1 y {R.MaxCorrelativo}");
            }

            if (errores.Count > antes) continue;
            var cat = cats[0];
            var moneda = T("Moneda")?.ToUpperInvariant() ?? (R.CamposDe(cat).Contains("plan") ? "PEN" : "USD");
            var r = new InvActivoRequest(T("Nombre"), cat.Id, sede!.Id, zonaId, personaId, estado, criticidad,
                T("Marca"), T("Modelo"), T("Número de serie"), T("Hostname"), T("Dirección IP"), T("MAC"), T("Código de inventario"),
                compra, garantia, T("Notas"), correlativo, costo, moneda, T("Centro de costo"), T("N.º de línea"), T("Plan tarifario"),
                T("Dominio"), virtualizacion, hostId, instaladoEn, T("Operador"),
                AtributosDeFila(cat, jsonPorClase, Celda), T("Ubicación"), T("Área custodia"));

            // Las mismas reglas que al registrar uno por uno, más los repetidos dentro del archivo
            if (await Validar(r) is { } invalido) { Error(invalido); continue; }
            if (await SerieRepetida(r, null) is { } serieUsada) Error(serieUsada);
            if (await LineaRepetida(r, null) is { } lineaUsada) Error(lineaUsada);
            if (Limpio(r.Serie) is { } serie && !series.TryAdd((Clave(r.Marca), Clave(serie)), n))
                Error($"el número de serie {serie} se repite en la fila {series[(Clave(r.Marca), Clave(serie))]}");
            if (Limpio(r.NumeroLinea) is { } linea && !lineas.TryAdd(linea, n)) Error($"la línea {linea} se repite en la fila {lineas[linea]}");

            var prefijo = R.Prefijo(cat.Tipo, cat.Codigo);
            if (correlativo is { } fijo)
            {
                var codigo = R.Armar(prefijo, fijo);
                if (codigos.Contains(codigo)) Error($"el código {codigo} ya existe");
                else if (!correlativos.TryAdd(codigo, n)) Error($"el código {codigo} se repite en la fila {correlativos[codigo]}");
            }
            if (errores.Count > antes) continue;

            var activo = new InvActivo { CategoriaId = cat.Id, SedeId = sede.Id, ZonaId = zonaId, CreadoPorUsuarioId = UsuarioId, CreadoEn = ahora, ModificadoEn = ahora };
            Copiar(activo, r);
            if (R.CamposDe(cat).Contains("virtualizacion")) activo.Virtualizacion ??= "Fisico";
            if (activo.Nombre == "") activo.Nombre = cat.Nombre;
            if (await AplicarAtributos(activo, r.Atributos) is { } malAtributo) { Error(malAtributo); continue; }
            activo.Pendientes = R.Pendientes(activo, cat);
            nuevos.Add((activo, prefijo, correlativo, n));
        }

        if (errores.Count > 0)
            return BadRequest(new { error = $"No se cargó nada: hay {errores.Count} error(es). Corrígelos y vuelve a subir el archivo", errores = errores.Take(100) });

        if (soloValidar) return Ok(new { validos = nuevos.Count, conFaltantes = nuevos.Count(x => x.Activo.Pendientes != null), soloValidar = true });

        // Primero los números fijados a mano, para que los automáticos sigan después de ellos
        foreach (var x in nuevos.Where(x => x.Correlativo is not null))
        {
            x.Activo.Codigo = R.Armar(x.Prefijo, x.Correlativo!.Value);
            codigos.Add(x.Activo.Codigo);
        }
        var siguiente = new Dictionary<string, int>();
        foreach (var x in nuevos.Where(x => x.Correlativo is null))
        {
            var num = siguiente.TryGetValue(x.Prefijo, out var s) ? s : R.Siguiente(x.Prefijo, codigos);
            x.Activo.Codigo = R.Armar(x.Prefijo, num);
            siguiente[x.Prefijo] = num + 1;
        }

        db.InvActivos.AddRange(nuevos.Select(x => x.Activo));
        try { await db.SaveChangesAsync(); }       // una sola transacción
        catch (DbUpdateException) { return Mal("No se pudo guardar: alguien registró activos al mismo tiempo. Vuelve a subir el archivo"); }
        foreach (var x in nuevos)
        {
            RegistrarHistorial(x.Activo.Id, "alta", new Dictionary<string, string?[]> { ["origen"] = [null, "carga masiva"] });
            await MarcarDuplicados(x.Activo.Id, x.Activo.NumeroLinea, x.Activo.Serie);
        }
        await db.SaveChangesAsync();
        await audit.RegistrarAsync("INVENTARIO_CARGA_MASIVA", null, $"{nuevos.Count} activos desde {Path.GetFileName(archivo.FileName)}");
        return Ok(new { creados = nuevos.Count, conFaltantes = nuevos.Count(x => x.Activo.Pendientes != null) });
    }
}
