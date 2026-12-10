using Microsoft.EntityFrameworkCore;
using proy_back_Qbd.Exceptions;
using proy_back_Qbd.Services.Interfaces;
using Proy_back_QBD.Data;
using Proy_back_QBD.Dto.ListaPrecios;
using Proy_back_QBD.Models;

namespace proy_back_Qbd.Services
{
    /// <summary>
    /// Lista de precios (Excel PREC. AV) en una sola tabla.
    /// Cada producto tiene 4 listas, cada una con su código y su precio:
    /// S (precio P), A (MED), B (TERC) y C (PUB).
    /// Precios POR SEDE: cada sede puede tener su propio precio (lista_precios_av_sede); mientras no lo tenga,
    /// usa el precio general del producto. Los datos del producto son los mismos en todas las sedes.
    /// Productos POR SEDE: CENTRAL ve todos; cada otra sede ve solo los que se le enviaron
    /// (lista_precios_av_disponible), p. ej. con la columna ENVIAR A SEDES del Excel.
    /// </summary>
    public class ListaPrecioService : IListaPrecioService
    {
        private readonly ApiContext _context;

        public ListaPrecioService(ApiContext context)
        {
            _context = context;
        }

        public async Task<List<ListaPrecio>> Listar(string? search, string? especialidad, int? take, string? categoria, int? sedeId = null)
        {
            var query = _context.ListaPrecios.AsNoTracking().Where(p => p.Activo);
            var soloEnviados = await PreciosPorSede.SoloProductosEnviados(_context, sedeId);
            if (soloEnviados)
            {
                query = query.Where(p => _context.ListaPreciosDisponible.Any(d => d.ListaPrecioId == p.Id && d.SedeId == sedeId));
            }

            if (!string.IsNullOrWhiteSpace(categoria))
            {
                var cat = categoria.Trim().ToUpper();
                query = query.Where(p => p.Categoria == cat);
            }

            if (!string.IsNullOrWhiteSpace(especialidad))
            {
                var esp = especialidad.Trim().ToUpper();
                query = query.Where(p => p.Especialidad1 == esp || p.Especialidad2 == esp || p.Especialidad3 == esp);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToUpper();
                query = query.Where(p =>
                    p.Producto.ToUpper().Contains(term) ||
                    (p.Ifas != null && p.Ifas.ToUpper().Contains(term)) ||
                    (p.Indicaciones != null && p.Indicaciones.ToUpper().Contains(term)) ||
                    (p.FormaFarmaceutica != null && p.FormaFarmaceutica.ToUpper().Contains(term)) ||
                    (p.Enfermedades != null && p.Enfermedades.ToUpper().Contains(term)) ||
                    (p.CodigoS != null && p.CodigoS.Contains(term)) ||
                    (p.CodigoA != null && p.CodigoA.Contains(term)) ||
                    (p.CodigoB != null && p.CodigoB.Contains(term)) ||
                    (p.CodigoC != null && p.CodigoC.Contains(term)));
            }

            query = query.OrderBy(p => p.Producto);
            if (take.HasValue && take.Value > 0)
            {
                query = query.Take(take.Value);
            }

            var lista = await query.ToListAsync();
            await PreciosPorSede.Aplicar(_context, lista, sedeId);
            if (!soloEnviados) await CompletarSedes(lista);
            return lista;
        }

        /// <summary>Para CENTRAL: a qué otras sedes se envió cada producto.</summary>
        private async Task CompletarSedes(List<ListaPrecio> lista)
        {
            if (lista.Count == 0) return;
            var nombres = await _context.Sedes.AsNoTracking().ToDictionaryAsync(x => x.Id, x => (x.Nombre ?? "").Trim().ToUpper());
            var envios = await _context.ListaPreciosDisponible.AsNoTracking()
                .Select(d => new { d.ListaPrecioId, d.SedeId })
                .ToListAsync();
            var porProducto = envios
                .GroupBy(d => d.ListaPrecioId)
                .ToDictionary(g => g.Key, g => g.Select(d => nombres.TryGetValue(d.SedeId, out var n) ? n : $"SEDE {d.SedeId}")
                    .OrderBy(n => n).ToList());
            foreach (var p in lista)
            {
                p.Sedes = porProducto.TryGetValue(p.Id, out var sedes) ? sedes : new List<string>();
            }
        }

        public async Task<List<EspecialidadConteoRes>> Especialidades()
        {
            var filas = await _context.ListaPrecios.AsNoTracking()
                .Where(p => p.Activo)
                .Select(p => new { p.Especialidad1, p.Especialidad2, p.Especialidad3 })
                .ToListAsync();

            return filas
                .SelectMany(f => new[] { f.Especialidad1, f.Especialidad2, f.Especialidad3 })
                .Where(e => !string.IsNullOrWhiteSpace(e))
                .GroupBy(e => e!)
                .Select(g => new EspecialidadConteoRes(g.Key, g.Count()))
                .OrderByDescending(x => x.Total)
                .ToList();
        }

        /// <summary>Crea el producto. Si se crea desde una sede que no es CENTRAL, queda disponible en esa sede.</summary>
        public async Task<ListaPrecio> Crear(ListaPrecioReq request, int? sedeId = null)
        {
            Validar(request);

            var nuevo = new ListaPrecio { FechaIngreso = DateTime.Now, Activo = true };
            Aplicar(nuevo, request);
            _context.ListaPrecios.Add(nuevo);
            await _context.SaveChangesAsync();
            if (await PreciosPorSede.SoloProductosEnviados(_context, sedeId))
            {
                _context.ListaPreciosDisponible.Add(new ListaPrecioDisponible { ListaPrecioId = nuevo.Id, SedeId = sedeId!.Value });
                await _context.SaveChangesAsync();
            }
            return nuevo;
        }

        /// <summary>
        /// Con <paramref name="sedeId"/>, los precios se guardan solo para esa sede (el resto de datos vale para todas).
        /// Sin sede, o con <paramref name="todasLasSedes"/>, se cambia el precio general y las sedes dejan de tener precio propio.
        /// </summary>
        public async Task<ListaPrecio> Actualizar(int id, ListaPrecioReq request, int? sedeId = null, bool todasLasSedes = false)
        {
            Validar(request);
            var porSede = sedeId is > 0 && !todasLasSedes;
            if (porSede) await ValidarSede(sedeId!.Value);

            var item = await BuscarActivo(id);
            var general = (item.PrecioS, item.PrecioA, item.PrecioB, item.PrecioC);
            Aplicar(item, request);
            if (porSede)
            {
                (item.PrecioS, item.PrecioA, item.PrecioB, item.PrecioC) = general;
                var propio = await _context.ListaPreciosSede
                    .FirstOrDefaultAsync(x => x.ListaPrecioId == id && x.SedeId == sedeId);
                GuardarPrecioSede(item, sedeId!.Value, propio, request);
            }
            else if (todasLasSedes)
            {
                _context.ListaPreciosSede.RemoveRange(_context.ListaPreciosSede.Where(x => x.ListaPrecioId == id));
            }
            item.FechaModificacion = DateTime.Now;
            await _context.SaveChangesAsync();

            var res = await _context.ListaPrecios.AsNoTracking().FirstAsync(p => p.Id == id);
            await PreciosPorSede.Aplicar(_context, new[] { res }, sedeId);
            return res;
        }

        /// <summary>Se desactiva, no se borra.</summary>
        public async Task Eliminar(int id)
        {
            var item = await BuscarActivo(id);
            item.Activo = false;
            item.FechaModificacion = DateTime.Now;
            await _context.SaveChangesAsync();
        }

        /// <summary>
        /// Cada fila se busca por Id; si no tiene Id, por el código de la lista A. Si no existe, se crea.
        /// Con SedeId, los precios de los productos existentes se guardan solo para esa sede
        /// (los productos nuevos toman esos precios como precio general).
        /// </summary>
        public async Task<ListaPrecioImportRes> Importar(ListaPrecioImportReq request)
        {
            if (request?.Filas == null || request.Filas.Count == 0)
                throw new BadRequestException("El archivo no tiene filas.");

            int? sedeId = request.SedeId is > 0 && !request.TodasLasSedes ? request.SedeId : null;
            if (sedeId.HasValue) await ValidarSede(sedeId.Value);
            var propios = sedeId.HasValue
                ? await _context.ListaPreciosSede.Where(x => x.SedeId == sedeId).ToDictionaryAsync(x => x.ListaPrecioId)
                : new Dictionary<int, ListaPrecioSede>();
            var quitarPropios = new HashSet<int>();

            // Envío a sedes (columna ENVIAR A SEDES). Un producto creado desde una sede que no es CENTRAL queda en esa sede.
            var sedes = await _context.Sedes.AsNoTracking().ToListAsync();
            var sedeOrigen = request.SedeId is > 0 ? sedes.FirstOrDefault(x => x.Id == request.SedeId) : null;
            int? sedeOrigenNoCentral = sedeOrigen != null && !PreciosPorSede.EsCentral(sedeOrigen) ? sedeOrigen.Id : null;
            var envios = new List<(ListaPrecio Item, int SedeId)>();
            var quitas = new List<(ListaPrecio Item, int SedeId)>();

            var existentes = await _context.ListaPrecios.Where(p => p.Activo).ToListAsync();
            var porId = existentes.ToDictionary(p => p.Id);
            var porCodigoA = existentes.Where(p => Codigo(p.CodigoA) != null)
                .GroupBy(p => Codigo(p.CodigoA)!)
                .ToDictionary(g => g.Key, g => g.First());
            // Sin ID ni código: se busca por nombre (solo si el nombre es único en la lista).
            var porNombre = existentes.Where(p => NombreClave(p.Producto) != null)
                .GroupBy(p => NombreClave(p.Producto)!)
                .Where(g => g.Count() == 1)
                .ToDictionary(g => g.Key, g => g.First());

            int creados = 0, actualizados = 0, sinCambios = 0;
            var errores = new List<string>();

            for (int i = 0; i < request.Filas.Count; i++)
            {
                var f = request.Filas[i];
                int filaExcel = f.Fila ?? (i + 2);

                if (new[] { f.PrecioS, f.PrecioA, f.PrecioB, f.PrecioC }.Any(p => p.HasValue && p.Value < 0))
                {
                    errores.Add($"Fila {filaExcel}: hay un precio negativo.");
                    continue;
                }

                ListaPrecio? item = null;
                if (f.Id.HasValue && f.Id.Value > 0) porId.TryGetValue(f.Id.Value, out item);
                var codA = Codigo(f.CodigoA);
                if (item == null && codA != null) porCodigoA.TryGetValue(codA, out item);
                var nombre = NombreClave(f.Producto);
                if (item == null && nombre != null) porNombre.TryGetValue(nombre, out item);

                if (item == null)
                {
                    if (string.IsNullOrWhiteSpace(f.Producto))
                    {
                        errores.Add($"Fila {filaExcel}: producto nuevo sin nombre.");
                        continue;
                    }
                    item = new ListaPrecio { FechaIngreso = DateTime.Now, Activo = true };
                    Aplicar(item, f);
                    _context.ListaPrecios.Add(item);
                    if (codA != null) porCodigoA[codA] = item;
                    if (nombre != null) porNombre[nombre] = item; // si el nombre se repite en el Excel, la otra fila lo actualiza
                    creados++;
                    if (sedeOrigenNoCentral.HasValue) envios.Add((item, sedeOrigenNoCentral.Value));
                    AgregarEnvios(f.EnviarSedes, "ENVIAR A SEDES", item, sedes, envios, errores, filaExcel);
                    continue;
                }

                AgregarEnvios(f.EnviarSedes, "ENVIAR A SEDES", item, sedes, envios, errores, filaExcel);
                AgregarEnvios(f.QuitarSedes, "QUITAR DE SEDES", item, sedes, quitas, errores, filaExcel);

                var antes = Firma(item);
                var general = (item.PrecioS, item.PrecioA, item.PrecioB, item.PrecioC);
                if (string.IsNullOrWhiteSpace(f.Producto)) f.Producto = item.Producto;
                Aplicar(item, f);
                var cambiaPrecioSede = false;
                if (sedeId.HasValue && item.Id > 0) // Id 0: producto creado en esta misma carga (su precio es el general)
                {
                    (item.PrecioS, item.PrecioA, item.PrecioB, item.PrecioC) = general;
                    propios.TryGetValue(item.Id, out var propio);
                    cambiaPrecioSede = GuardarPrecioSede(item, sedeId.Value, propio, f, out var quedo);
                    // Si el mismo producto viene otra vez en el Excel, se actualiza este mismo precio de sede (no se crea otro).
                    if (quedo != null) propios[item.Id] = quedo; else propios.Remove(item.Id);
                }
                else if (request.TodasLasSedes)
                {
                    quitarPropios.Add(item.Id);
                }
                if (Firma(item) != antes || cambiaPrecioSede)
                {
                    item.FechaModificacion = DateTime.Now;
                    actualizados++;
                }
                else
                {
                    sinCambios++;
                }
            }

            if (quitarPropios.Count > 0)
                _context.ListaPreciosSede.RemoveRange(_context.ListaPreciosSede.Where(x => quitarPropios.Contains(x.ListaPrecioId)));
            await _context.SaveChangesAsync();

            // Los productos nuevos ya tienen Id: se registran los envíos que falten.
            int enviados = 0;
            if (envios.Count > 0)
            {
                var ya = (await _context.ListaPreciosDisponible.AsNoTracking()
                        .Select(d => new { d.ListaPrecioId, d.SedeId }).ToListAsync())
                    .Select(d => (d.ListaPrecioId, d.SedeId)).ToHashSet();
                foreach (var (item, sede) in envios)
                {
                    if (!ya.Add((item.Id, sede))) continue;
                    _context.ListaPreciosDisponible.Add(new ListaPrecioDisponible { ListaPrecioId = item.Id, SedeId = sede });
                    enviados++;
                }
                if (enviados > 0) await _context.SaveChangesAsync();
            }

            // QUITAR DE SEDES: el producto deja de verse en esas sedes (no se borra; CENTRAL lo sigue viendo).
            int quitados = 0;
            if (quitas.Count > 0)
            {
                var pares = quitas.Select(q => (q.Item.Id, q.SedeId)).ToHashSet();
                var ids = pares.Select(q => q.Item1).Distinct().ToList();
                var filas = (await _context.ListaPreciosDisponible.Where(d => ids.Contains(d.ListaPrecioId)).ToListAsync())
                    .Where(d => pares.Contains((d.ListaPrecioId, d.SedeId))).ToList();
                _context.ListaPreciosDisponible.RemoveRange(filas);
                quitados = filas.Count;
                if (quitados > 0) await _context.SaveChangesAsync();
            }

            var mensaje = $"Importación lista: {creados} nuevos, {actualizados} actualizados, {sinCambios} sin cambios"
                          + (enviados > 0 ? $", {enviados} envíos a sedes" : "")
                          + (quitados > 0 ? $", {quitados} quitados de sedes" : "")
                          + (errores.Count > 0 ? $", {errores.Count} con error." : ".");
            return new ListaPrecioImportRes(creados, actualizados, sinCambios, errores, mensaje, enviados, quitados);
        }

        // ===================== Sedes de un producto (desde la web) =====================

        /// <summary>Todas las sedes menos CENTRAL, marcando en cuáles se ve el producto.</summary>
        public async Task<List<SedeProductoRes>> SedesDelProducto(int id)
        {
            await BuscarActivo(id);
            var tiene = await _context.ListaPreciosDisponible.AsNoTracking()
                .Where(d => d.ListaPrecioId == id).Select(d => d.SedeId).ToListAsync();
            var sedes = await _context.Sedes.AsNoTracking().ToListAsync();
            return sedes.Where(x => !PreciosPorSede.EsCentral(x))
                .Select(x => new SedeProductoRes(x.Id, (x.Nombre ?? $"SEDE {x.Id}").Trim().ToUpper(), tiene.Contains(x.Id)))
                .OrderBy(x => x.Nombre)
                .ToList();
        }

        /// <summary>
        /// Deja el producto visible exactamente en <paramref name="sedeIds"/> (además de CENTRAL, que ve todo).
        /// Las sedes que no vienen dejan de verlo; el producto no se borra.
        /// </summary>
        public async Task<List<SedeProductoRes>> GuardarSedesDelProducto(int id, List<int> sedeIds)
        {
            await BuscarActivo(id);
            var validas = (await _context.Sedes.AsNoTracking().ToListAsync())
                .Where(x => !PreciosPorSede.EsCentral(x)).Select(x => x.Id).ToHashSet();
            var pedidas = (sedeIds ?? new()).Distinct().ToList();
            var invalidas = pedidas.Where(x => !validas.Contains(x)).ToList();
            if (invalidas.Count > 0)
                throw new BadRequestException("Una de las sedes elegidas no existe o es CENTRAL (CENTRAL siempre ve todos los productos).");

            var actuales = await _context.ListaPreciosDisponible.Where(d => d.ListaPrecioId == id).ToListAsync();
            _context.ListaPreciosDisponible.RemoveRange(actuales.Where(d => !pedidas.Contains(d.SedeId)));
            foreach (var sede in pedidas.Where(x => actuales.All(d => d.SedeId != x)))
                _context.ListaPreciosDisponible.Add(new ListaPrecioDisponible { ListaPrecioId = id, SedeId = sede });
            await _context.SaveChangesAsync();
            return await SedesDelProducto(id);
        }

        // ===================== Ayudas =====================

        /// <summary>
        /// Lee una columna de sedes (ENVIAR A SEDES o QUITAR DE SEDES: "TACNA, PUNO" o "TODAS") y anota cada par
        /// producto-sede. CENTRAL se ignora (siempre ve todo).
        /// Un nombre que no corresponde a ninguna sede se informa como error de la fila (el resto de la fila sí se guarda).
        /// </summary>
        private static void AgregarEnvios(string? texto, string columna, ListaPrecio item, List<Sede> sedes,
            List<(ListaPrecio Item, int SedeId)> envios, List<string> errores, int filaExcel)
        {
            if (string.IsNullOrWhiteSpace(texto)) return;
            var destino = sedes.Where(x => !PreciosPorSede.EsCentral(x)).ToList();
            foreach (var parte in texto.Split(new[] { ',', ';', '/', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var nombre = NormalizarSede(parte);
                if (nombre.Length == 0) continue;
                if (nombre == "TODAS" || nombre == "TODAS LAS SEDES")
                {
                    envios.AddRange(destino.Select(x => (item, x.Id)));
                    continue;
                }
                if (nombre.Contains("CENTRAL")) continue;
                var sede = destino.FirstOrDefault(x => NormalizarSede(x.Nombre) == nombre);
                if (sede == null)
                {
                    var parecidas = destino.Where(x => NormalizarSede(x.Nombre).Contains(nombre)).ToList();
                    if (parecidas.Count == 1) sede = parecidas[0];
                }
                if (sede == null)
                {
                    errores.Add($"Fila {filaExcel}: no existe la sede \"{parte}\" ({columna}). Sedes válidas: {string.Join(", ", destino.Select(x => (x.Nombre ?? "").Trim().ToUpper()).OrderBy(n => n))} o TODAS.");
                    continue;
                }
                envios.Add((item, sede.Id));
            }
        }

        /// <summary>Nombre de sede para comparar: sin tildes, en mayúsculas y sin espacios de más.</summary>
        private static string NormalizarSede(string? nombre)
        {
            var t = (nombre ?? "").Trim().ToUpperInvariant().Normalize(System.Text.NormalizationForm.FormD);
            var sb = new System.Text.StringBuilder();
            foreach (var c in t)
            {
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark) sb.Append(c);
            }
            return string.Join(" ", sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }

        private async Task ValidarSede(int sedeId)
        {
            if (!await _context.Sedes.AnyAsync(s => s.Id == sedeId))
                throw new BadRequestException("La sede no existe. Vuelva a elegir su sede.");
        }

        /// <summary>
        /// Guarda los precios de <paramref name="r"/> como precio propio de la sede. Si son iguales al general,
        /// la sede deja de tener precio propio. Devuelve true si cambió el precio que ve la sede.
        /// </summary>
        private bool GuardarPrecioSede(ListaPrecio general, int sedeId, ListaPrecioSede? propio, ListaPrecioReq r) =>
            GuardarPrecioSede(general, sedeId, propio, r, out _);

        /// <param name="quedo">El precio propio de la sede que queda tras guardar (null si se quitó).</param>
        private bool GuardarPrecioSede(ListaPrecio general, int sedeId, ListaPrecioSede? propio, ListaPrecioReq r, out ListaPrecioSede? quedo)
        {
            quedo = null;
            bool antesIgual = propio == null
                ? PreciosPorSede.MismosPrecios(general, r.PrecioS, r.PrecioA, r.PrecioB, r.PrecioC)
                : PreciosPorSede.Iguales(propio.PrecioS, r.PrecioS) && PreciosPorSede.Iguales(propio.PrecioA, r.PrecioA)
                  && PreciosPorSede.Iguales(propio.PrecioB, r.PrecioB) && PreciosPorSede.Iguales(propio.PrecioC, r.PrecioC);

            if (PreciosPorSede.MismosPrecios(general, r.PrecioS, r.PrecioA, r.PrecioB, r.PrecioC))
            {
                if (propio != null) _context.ListaPreciosSede.Remove(propio);
                return !antesIgual;
            }
            if (propio == null)
            {
                propio = new ListaPrecioSede { ListaPrecioId = general.Id, SedeId = sedeId };
                _context.ListaPreciosSede.Add(propio);
            }
            propio.PrecioS = r.PrecioS;
            propio.PrecioA = r.PrecioA;
            propio.PrecioB = r.PrecioB;
            propio.PrecioC = r.PrecioC;
            propio.FechaModificacion = DateTime.Now;
            quedo = propio;
            return !antesIgual;
        }

        private async Task<ListaPrecio> BuscarActivo(int id) =>
            await _context.ListaPrecios.FirstOrDefaultAsync(p => p.Id == id && p.Activo)
            ?? throw new NotFoundException("Producto no encontrado.");

        private static void Aplicar(ListaPrecio item, ListaPrecioReq r)
        {
            item.CodigoS = Texto(r.CodigoS);
            item.CodigoA = Texto(r.CodigoA);
            item.CodigoB = Texto(r.CodigoB);
            item.CodigoC = Texto(r.CodigoC);
            item.Producto = (r.Producto ?? "").Trim().ToUpper();
            item.Ifas = Texto(r.Ifas);
            item.PrecioS = r.PrecioS;
            item.PrecioA = r.PrecioA;
            item.PrecioB = r.PrecioB;
            item.PrecioC = r.PrecioC;
            item.Especialidad1 = Mayus(r.Especialidad1);
            item.Especialidad2 = Mayus(r.Especialidad2);
            item.Especialidad3 = Mayus(r.Especialidad3);
            item.Indicaciones = Texto(r.Indicaciones);
            item.Presentacion = Mayus(r.Presentacion);
            item.FormaFarmaceutica = Mayus(r.FormaFarmaceutica);
            item.Enfermedades = Mayus(r.Enfermedades);
            item.Categoria = Mayus(r.Categoria) ?? (string.IsNullOrWhiteSpace(item.Categoria) ? "FM" : item.Categoria);
            item.ModoUso = Texto(r.ModoUso);
            item.Precauciones = Texto(r.Precauciones);
            item.Observaciones = Texto(r.Observaciones);
        }

        private static string Firma(ListaPrecio p) => string.Join("|", new object?[]
        {
            p.CodigoS, p.CodigoA, p.CodigoB, p.CodigoC, p.Producto, p.Ifas,
            N(p.PrecioS), N(p.PrecioA), N(p.PrecioB), N(p.PrecioC),
            p.Especialidad1, p.Especialidad2, p.Especialidad3, p.Indicaciones, p.Presentacion, p.FormaFarmaceutica, p.Enfermedades,
            p.ModoUso, p.Precauciones, p.Observaciones, p.Categoria
        });

        private static string? N(decimal? v) => v?.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);

        private static void Validar(ListaPrecioReq? r)
        {
            if (r == null) throw new BadRequestException("Datos incompletos.");
            if (string.IsNullOrWhiteSpace(r.Producto)) throw new BadRequestException("Ingrese el nombre del producto.");
            if (new[] { r.PrecioS, r.PrecioA, r.PrecioB, r.PrecioC }.Any(p => p.HasValue && p.Value < 0))
                throw new BadRequestException("Los precios no pueden ser negativos.");
        }

        private static string? Texto(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();

        /// <summary>Código de lista para buscar: "-", "0", "N/A", etc. cuentan como "sin código".</summary>
        public static string? Codigo(string? v)
        {
            var t = Texto(v);
            if (t == null) return null;
            var sinRelleno = t.Trim('-', '—', '–', '.', '_', ' ', '/');
            if (sinRelleno.Length == 0) return null;
            var u = t.ToUpperInvariant();
            return u is "0" or "N/A" or "NA" or "S/C" or "SC" or "SIN CODIGO" or "SIN CÓDIGO" ? null : t;
        }

        /// <summary>Nombre del producto normalizado para comparar (mayúsculas, sin tildes ni espacios repetidos).</summary>
        public static string? NombreClave(string? v)
        {
            var t = Texto(v);
            if (t == null) return null;
            var sinTildes = new string(t.Normalize(System.Text.NormalizationForm.FormD)
                .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
                .ToArray()).ToUpperInvariant();
            return System.Text.RegularExpressions.Regex.Replace(sinTildes, @"\s+", " ").Trim();
        }

        private static string? Mayus(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim().ToUpper();
    }
}
