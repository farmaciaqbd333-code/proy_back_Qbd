using proy_back_Qbd.Models.ProductoIntermedio;
using Microsoft.EntityFrameworkCore;
using proy_back_Qbd.Exceptions;
using proy_back_Qbd.Models;
using proy_back_Qbd.Models.Ajuste;
using proy_back_Qbd.Models.Ajuste.request;
using proy_back_Qbd.Models.Ajuste.response;
using proy_back_Qbd.Util;
using proy_back_Qbd.Services.Kardex;
using proy_back_Qbd.Services.Kardex.Ledger;
using proy_back_Qbd.Util.Familias;
using Proy_back_QBD.Data;
using Proy_back_QBD.Services;

namespace Proy_back_QBD.Service.AjusteService.Familias
{
    /// <summary>Ajustes de inventario de la familia PI (productos intermedios).</summary>
    public class ProductoIntermedioAjusteStrategy : IAjusteFamiliaStrategy
    {
        private readonly ApiContext _context;

        public ProductoIntermedioAjusteStrategy(ApiContext context)
        {
            _context = context;
        }

        public string Familia => "PI";

        public async Task<List<TablaAjustesRes>> Listar(int idSede)
        {
            var resultado = new List<TablaAjustesRes>();

            // Saldo por registro = libro mayor de PI (misma regla que el kardex, la lista de stock y la nota de salida).
            // Antes salía de la columna StockDisponible y no cuadraba con el kardex.
            var mayor = await new KardexLedgerPiService(_context).CalcularAsync(idSede, null);
            List<LedgerParte> PartesDe(int idInsumo) =>
                mayor.PorInsumo.TryGetValue(idInsumo, out var m) ? m.Partes : new List<LedgerParte>();

            // 1. Elaboraciones directas en esta sede
            // Sin Include de StockInsumo: un PI tiene una fila de stock POR SEDE y ese Include repetía el PI una vez
            // por cada una (PI-QbD-0103 REG A336 salía 4 veces en Central: stock en Central, Puno, Juliaca y Lima).
            // Cada copia se contaba en el Excel y quedaba el conteo de la última (inventario del 03/12).
            // Los ajustes del PI en la sede ya salen de ajustesPorPI.
            var piList = await _context.ProductosIntermedios
                .AsNoTracking()
                .Include(pi => pi.Insumo)
                .Where(w => w.IdSede == idSede)
                .OrderBy(o => o.FechaCreacion)
                .ToListAsync();

            var piIds = piList.Select(p => p.Id).ToList();

            var ajustesPIQuery = await _context.AjusteInsumos
                .Include(a => a.StockInsumo)
                .Where(a =>
                    (a.StockInsumo != null && a.StockInsumo.IdProductoIntermedio.HasValue && piIds.Contains(a.StockInsumo.IdProductoIntermedio.Value) && (idSede == 0 || a.StockInsumo.IdSede == idSede)) ||
                    piIds.Contains(a.IdStockInsumo)
                )
                .OrderByDescending(a => a.FechaCreacion)
                .ToListAsync();

            var ajustesPorPI = ajustesPIQuery
                .GroupBy(a => (a.StockInsumo != null && a.StockInsumo.IdProductoIntermedio.HasValue && a.StockInsumo.IdProductoIntermedio.Value > 0) ? a.StockInsumo.IdProductoIntermedio.Value : a.IdStockInsumo)
                .ToDictionary(g => g.Key, g => g.ToList());

            foreach (var s in piList)
            {
                decimal cantIngresada = (s.TipoUso == "PI-FMG" || s.Um == "UND")
                    ? (s.LoteEstandar ?? 0)
                    : (s.LoteEstTotal ?? s.LoteEstandar ?? 0);

                var ajustesDePI = ajustesPorPI.ContainsKey(s.Id) ? ajustesPorPI[s.Id] : new List<AjusteInsumo>();
                var ultimoAjuste = ajustesDePI.FirstOrDefault();

                // Saldo de TODO el registro en la sede (elaboración y, si las hubiera, notas de salida recibidas de él):
                // el ajuste es un conteo físico del registro completo (ver KardexLedger), así que la fila debe mostrar
                // el total del registro, una sola vez.
                var partesPi = PartesDe(s.IdInsumo).Where(p => p.IdCompraInsumo == s.Id).ToList();
                decimal saldo = partesPi.Sum(p => p.Saldo);
                decimal baja = partesPi.Sum(p => p.Baja);
                string observacionAjuste = ultimoAjuste?.Observacion ?? "";

                resultado.Add(new TablaAjustesRes
                {
                    Codigo = UtilFamilia.CodigoProductoIntermedio(s.IdInsumo),
                    IdCompraFamilia = s.Id,
                    Registro = "PI" + Alfanumerico.ConvertToBase36(s.Id),
                    Descripcion = s.Insumo?.Descripcion ?? "",
                    Lote = s.Lote ?? "",
                    Saldo = saldo,
                    Baja = baja,
                    FechaFabricacion = s.FechaEmision ?? s.FechaCreacion,
                    FechaVencimiento = s.FechaVencimiento,
                    Clasificacion = "PI",
                    Observacion = observacionAjuste
                });
            }

            // 2. Transferencias recibidas por Nota de Salida en esta sede
            var allPIs = await _context.ProductosIntermedios
                .Include(p => p.Insumo)
                .AsNoTracking()
                .ToListAsync();

            var piById = allPIs.ToDictionary(p => p.Id);
            // Lote (PI) de cada línea de nota de salida recibida: el mismo que le asignó el libro mayor
            var piDeNs = mayor.PorInsumo.Values.SelectMany(r => r.Partes)
                .Where(p => p.IdNotaSalidaInsumo.HasValue && p.IdCompraInsumo > 0)
                .GroupBy(p => p.IdNotaSalidaInsumo!.Value)
                .ToDictionary(g => g.Key, g => g.First().IdCompraInsumo);

            var notasSalidaDestinoPI = await _context.NotaSalidaInsumos.AsNoTracking()
                .Include(nsi => nsi.NotaSalida)
                .Where(nsi => !nsi.IdCompraInsumo.HasValue &&
                              nsi.NotaSalida != null &&
                              nsi.NotaSalida.IdSedeDestino == idSede &&
                              (nsi.NotaSalida.Estado == "RECIBIDO" || nsi.NotaSalida.Estado == "RECEPCIONADO" || nsi.NotaSalida.FechaRecepcion != null || (nsi.CantidadRecibida.HasValue && nsi.CantidadRecibida.Value > 0)))
                .OrderBy(nsi => nsi.NotaSalida!.FechaRecepcion ?? nsi.NotaSalida!.FechaSalida)
                .ToListAsync();

            var nsiIds = notasSalidaDestinoPI.Select(n => n.Id).ToList();

            // Filas de stock de la sede de esas recepciones (para la observación del último ajuste)
            var stockNSList = await _context.StockInsumos
                .Include(s => s.AjusteInsumos)
                .Where(s => s.IdSede == idSede && s.IdNotaSalidaInsumo.HasValue && nsiIds.Contains(s.IdNotaSalidaInsumo.Value))
                .ToListAsync();

            // Una fila por registro PI (como en MP), no una por cada nota de salida recibida.
            // El ajuste se guarda contra el registro y el libro mayor lo aplica como conteo de TODO el registro; si la
            // lista mostraba una fila por nota (con el saldo de esa nota), contar una fila borraba lo recibido por las
            // demás notas del mismo registro (p. ej. contar 0 en la fila de NT288 dejaba en 0 también NT304…NT442).
            var registrosNs = notasSalidaDestinoPI
                .Select(nsi => new { Nsi = nsi, IdPi = piDeNs.TryGetValue(nsi.Id, out var idPi) ? idPi : 0 })
                .Where(x => x.IdPi > 0 && piById.ContainsKey(x.IdPi) && !piIds.Contains(x.IdPi))
                .GroupBy(x => x.IdPi)
                .ToList();

            // Ajustes guardados contra el registro (fila de stock del PI en la sede, sin nota de salida)
            var idsRegistrosNs = registrosNs.Select(g => (int?)g.Key).ToList();
            var ajustesRegistroNs = (await _context.StockInsumos.AsNoTracking()
                    .Include(s => s.AjusteInsumos)
                    .Where(s => s.IdSede == idSede && s.IdNotaSalidaInsumo == null && idsRegistrosNs.Contains(s.IdProductoIntermedio))
                    .ToListAsync())
                .GroupBy(s => s.IdProductoIntermedio!.Value)
                .ToDictionary(g => g.Key, g => g.SelectMany(s => s.AjusteInsumos ?? new List<AjusteInsumo>()).ToList());

            foreach (var grupo in registrosNs)
            {
                var piRef = piById[grupo.Key];
                var idsNsRegistro = grupo.Select(x => x.Nsi.Id).ToHashSet();

                var ultimoAjusteNS = stockNSList
                    .Where(s => idsNsRegistro.Contains(s.IdNotaSalidaInsumo!.Value))
                    .SelectMany(s => s.AjusteInsumos ?? new List<AjusteInsumo>())
                    .Concat(ajustesRegistroNs.TryGetValue(piRef.Id, out var ajPi) ? ajPi : new List<AjusteInsumo>())
                    .OrderByDescending(a => a.FechaCreacion)
                    .FirstOrDefault();

                var partesRegistro = PartesDe(piRef.IdInsumo).Where(p => p.IdCompraInsumo == piRef.Id).ToList();
                decimal saldo = partesRegistro.Sum(p => p.Saldo);
                decimal baja = partesRegistro.Sum(p => p.Baja);

                resultado.Add(new TablaAjustesRes
                {
                    Codigo = UtilFamilia.CodigoProductoIntermedio(piRef.IdInsumo),
                    IdCompraFamilia = piRef.Id,
                    Registro = "PI" + Alfanumerico.ConvertToBase36(piRef.Id),
                    Descripcion = piRef.Insumo?.Descripcion ?? "",
                    Lote = piRef.Lote ?? grupo.Select(x => x.Nsi.Lote).FirstOrDefault(l => !string.IsNullOrWhiteSpace(l)) ?? "",
                    Saldo = saldo,
                    Baja = baja,
                    FechaFabricacion = piRef.FechaEmision ?? piRef.FechaCreacion,
                    FechaVencimiento = piRef.FechaVencimiento,
                    Clasificacion = "PI",
                    Observacion = ultimoAjusteNS?.Observacion ?? ""
                });
            }

            // 3. Tambien incluir cualquier CompraInsumos que haya sido clasificado como "PI"
            var comprasPI = await _context.CompraInsumos
                .Include(ci => ci.Insumo)
                .Include(ci => ci.Compra)
                .Include(ci => ci.StockInsumos)
                    .ThenInclude(si => si.AjusteInsumos)
                .Include(ci => ci.NotaSalidaInsumos)
                    .ThenInclude(nsi => nsi.NotaSalida)
                .Where(ci => ci.Insumo != null && InsumosPi.Query(_context).Any(i => i.Id == ci.IdInsumo) &&
                    ((ci.Compra != null && ci.Compra.IdSede == idSede && (idSede == 15 || ci.Compra.FechaLab != null)) ||
                     ci.NotaSalidaInsumos.Any(nsi => nsi.NotaSalida != null && nsi.NotaSalida.IdSedeDestino == idSede &&
                        (nsi.NotaSalida.Estado == "RECIBIDO" || nsi.NotaSalida.Estado == "RECEPCIONADO" || nsi.NotaSalida.FechaRecepcion != null || (nsi.CantidadRecibida.HasValue && nsi.CantidadRecibida.Value > 0)))))
                .ToListAsync();

            foreach (var ci in comprasPI)
            {
                var stockSede = ci.StockInsumos.Where(si => si.IdSede == idSede).ToList();
                var partesCompra = PartesDe(ci.IdInsumo).Where(p => p.IdCompraInsumo == -ci.Id).ToList();
                decimal saldo = partesCompra.Sum(p => p.Saldo);
                decimal baja = partesCompra.Sum(p => p.Baja);
                var ultimoAjuste = stockSede.SelectMany(s => s.AjusteInsumos).OrderByDescending(a => a.FechaCreacion).FirstOrDefault();

                resultado.Add(new TablaAjustesRes
                {
                    Codigo = UtilFamilia.CodigoProductoIntermedio(ci.IdInsumo),
                    IdCompraFamilia = ci.Id,
                    Registro = "PI" + Alfanumerico.ConvertToBase36(ci.Id),
                    Descripcion = ci.Insumo?.Descripcion ?? "",
                    Lote = ci.Lote ?? "",
                    Saldo = saldo,
                    Baja = baja,
                    FechaFabricacion = ci.FechaFabricacion,
                    FechaVencimiento = ci.FechaVencimiento,
                    Clasificacion = "PI",
                    Observacion = ultimoAjuste?.Observacion ?? ""
                });
            }

            return resultado.OrderBy(r => r.Codigo).ThenBy(r => r.Registro).ToList();
        }

        /// <summary>
        /// Los ajustes de PI se guardan en el stock de insumos, buscando primero por producto intermedio
        /// (el id que manda esta lista) y luego por compra de un insumo PI.
        /// </summary>
        public Task Registrar(List<CrearAjustes> listaAjustes, int idCreador, int idSede = 0)
            => new MateriaPrimaAjusteStrategy(_context).RegistrarInsumos(listaAjustes, idCreador, idSede, esProductoIntermedio: true);

        /// <summary>El detalle de PI es el de materia prima.</summary>
        public Task<List<DetalleAjusteRes>> Detalle(int registroId, int? idInsumo, int? idSede)
            => new MateriaPrimaAjusteStrategy(_context).Detalle(registroId, idInsumo, idSede);
    }
}
