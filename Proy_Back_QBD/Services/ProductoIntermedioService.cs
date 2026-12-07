using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using proy_back_Qbd.Exceptions;
using proy_back_Qbd.Models;
using proy_back_Qbd.Models.ProductoIntermedio;
using proy_back_Qbd.Util;
using proy_back_Qbd.Util.Familias;
using Proy_back_QBD.Data;
using Proy_back_QBD.Dto;
using Proy_back_QBD.Interface;
using Proy_back_QBD.Models;
using Proy_back_QBD.Request;

namespace proy_back_Qbd.Services
{
    public class ProductoIntermedioService : IProductoIntermedioService
    {
        private readonly ApiContext _context;
        private readonly ILogger<ProductoIntermedioService> _logger;
        public ProductoIntermedioService(ApiContext context, ILogger<ProductoIntermedioService> _logger)
        {
            _context = context;
            this._logger = _logger;
        }

        
        private async Task<List<StockInsumo>> ObtenerStockInsumosParaConsumo(
            int idInsumo,
            string tipo,
            int idSede,
            string? registro,
            string? lote,
            DateTime ahora)
        {
            List<StockInsumo> stockInsumos = new();
            StockInsumo? targetStock = null;
            bool registroEspecificado = !string.IsNullOrWhiteSpace(registro) && registro.Trim() != "---" && registro.Trim() != "-";

            string tipoEfectivo = (tipo ?? "").Trim().ToUpper();
            if (registroEspecificado)
            {
                string regUpper = registro!.Trim().ToUpper();
                if (regUpper.StartsWith("PI"))
                {
                    tipoEfectivo = "PI";
                }
                else if (regUpper.StartsWith("MP"))
                {
                    tipoEfectivo = "MP";
                }
            }

            if (tipoEfectivo != "PI" && tipoEfectivo != "MP")
            {
                var insumoInfo = await _context.Insumos.FirstOrDefaultAsync(i => i.Id == idInsumo);
                if (insumoInfo != null && ((insumoInfo.Clasificacion ?? "").ToUpper() == "PI" || (insumoInfo.Tipo ?? "").ToUpper().StartsWith("PI")))
                {
                    tipoEfectivo = "PI";
                }
                else
                {
                    tipoEfectivo = "MP";
                }
            }

            if (tipoEfectivo == "MP")
            {
                int? targetCompraInsumoId = null;
                if (registroEspecificado)
                {
                    string regClean = registro!.Trim().ToUpper();
                    if (regClean.StartsWith("MP"))
                    {
                        regClean = regClean.Substring(2);
                    }
                    int decoded = Alfanumerico.ConvertFromBase36(regClean);
                    if (decoded > 0)
                    {
                        targetCompraInsumoId = decoded;
                    }
                }

                if (targetCompraInsumoId.HasValue)
                {
                    targetStock = await _context.StockInsumos
                        .Include(x => x.CompraInsumo)
                            .ThenInclude(ci => ci!.Compra)
                        .FirstOrDefaultAsync(x => x.IdCompraInsumo == targetCompraInsumoId.Value && (x.IdSede == idSede || x.IdSede == 15));

                    if (targetStock == null)
                    {
                        var ci = await _context.CompraInsumos
                            .Include(c => c.Compra)
                            .Include(c => c.NotaSalidaInsumos)
                                .ThenInclude(nsi => nsi.NotaSalida)
                            .FirstOrDefaultAsync(c => c.Id == targetCompraInsumoId.Value);

                        if (ci != null)
                        {
                            bool ciEsKg = ci.Um == "KG" || ci.Um == "KILOGRAMOS" || ci.Um == "Kg" || ci.Um == "Kgs";
                            decimal entradas = (ci.CantidadRecibida.HasValue && ci.CantidadRecibida.Value > 0)
                                ? ci.CantidadRecibida.Value
                                : (ciEsKg ? ci.CantidadSolicitada * 1000m : ci.CantidadSolicitada);

                            decimal salidasNS = ci.NotaSalidaInsumos
                                .Where(nsi => nsi.NotaSalida != null && nsi.NotaSalida.IdSedeOrigen == idSede)
                                .Sum(nsi => ((nsi.Um == "KG" || nsi.Um == "KILOGRAMOS" || nsi.Um == "Kg") ? 1000m : 1m) * nsi.Cantidad);

                            decimal saldoInicial = Math.Max(0m, entradas - salidasNS);

                            targetStock = new StockInsumo
                            {
                                IdCompraInsumo = ci.Id,
                                IdSede = idSede,
                                Tipo = "MP",
                                StockDisponible = saldoInicial,
                                UnidadMedida = "G"
                            };
                            _context.StockInsumos.Add(targetStock);
                            await _context.SaveChangesAsync();
                        }
                    }
                }

                if (targetStock != null && targetStock.StockDisponible > 0)
                {
                    stockInsumos.Add(targetStock);
                }

                // Si no se especificó registro o el objetivo no tiene suficiente stock, permitir tomar de otros registros con stock
                var otrosStockMP = await _context.StockInsumos
                    .Include(x => x.CompraInsumo)
                        .ThenInclude(ci => ci!.Compra)
                    .Where(x =>
                        x.CompraInsumo != null &&
                        x.CompraInsumo.IdInsumo == idInsumo &&
                        (x.IdSede == idSede || x.IdSede == 15) &&
                        x.StockDisponible > 0 &&
                        (targetStock == null || x.Id != targetStock.Id) &&
                        (x.CompraInsumo.FechaVencimiento == null || x.CompraInsumo.FechaVencimiento >= ahora))
                    .OrderBy(x => string.IsNullOrEmpty(x.CompraInsumo.Lote) || x.CompraInsumo.Compra == null ? 1 : 0)
                    .ThenBy(x => x.CompraInsumo.Compra != null ? (x.CompraInsumo.Compra.FechaLab ?? x.CompraInsumo.Compra.FechaFactura ?? x.CompraInsumo.Compra.FechaCreacion) : x.CompraInsumo.FechaCreacion)
                    .ThenBy(x => x.CompraInsumo.FechaVencimiento)
                    .ThenBy(x => x.CompraInsumo.Id)
                    .ToListAsync();

                stockInsumos.AddRange(otrosStockMP);
            }
            else // PI
            {
                int? targetPIId = null;
                if (registroEspecificado)
                {
                    string regClean = registro!.Trim().ToUpper();
                    if (regClean.StartsWith("PI"))
                    {
                        regClean = regClean.Substring(2);
                    }
                    int decoded = Alfanumerico.ConvertFromBase36(regClean);
                    if (decoded > 0)
                    {
                        targetPIId = decoded;
                    }
                }

                if (targetPIId.HasValue)
                {
                    // 1. Buscar en la sede solicitada o en sede Central (15)
                    targetStock = await _context.StockInsumos
                        .Include(x => x.ProductoIntermedio)
                        .FirstOrDefaultAsync(x => (x.IdProductoIntermedio == targetPIId.Value || (x.ProductoIntermedio != null && x.ProductoIntermedio.Id == targetPIId.Value)) && x.Tipo == "PI" && (x.IdSede == idSede || x.IdSede == 15));

                    if (targetStock == null)
                    {
                        targetStock = await _context.StockInsumos
                            .Include(x => x.ProductoIntermedio)
                            .FirstOrDefaultAsync(x => (x.IdProductoIntermedio == targetPIId.Value || (x.ProductoIntermedio != null && x.ProductoIntermedio.Id == targetPIId.Value)) && x.Tipo == "PI");
                    }

                    // 2. Si no existe en StockInsumo, auto-inicializarlo desde ProductosIntermedios
                    if (targetStock == null)
                    {
                        var piObj = await _context.ProductosIntermedios
                            .FirstOrDefaultAsync(p => p.Id == targetPIId.Value);

                        if (piObj != null)
                        {
                            decimal saldoInicial = piObj.LoteEstTotal ?? (decimal)(piObj.LoteEstandar ?? 0);
                            targetStock = new StockInsumo
                            {
                                IdProductoIntermedio = piObj.Id,
                                IdSede = idSede > 0 ? idSede : piObj.IdSede,
                                Tipo = "PI",
                                StockDisponible = saldoInicial,
                                UnidadMedida = string.IsNullOrWhiteSpace(piObj.Um) ? "G" : piObj.Um
                            };
                            _context.StockInsumos.Add(targetStock);
                            await _context.SaveChangesAsync();
                        }
                    }
                    else if (targetStock.StockDisponible <= 0)
                    {
                        var tieneConsumos = await _context.StockInsumoProductoIntermedios
                            .AnyAsync(c => c.IdStockInsumo == targetStock.Id);
                        if (!tieneConsumos)
                        {
                            var piObj = await _context.ProductosIntermedios.FirstOrDefaultAsync(p => p.Id == targetPIId.Value);
                            if (piObj != null && (piObj.LoteEstTotal > 0 || piObj.LoteEstandar > 0))
                            {
                                targetStock.StockDisponible = piObj.LoteEstTotal ?? (decimal)(piObj.LoteEstandar ?? 0);
                                await _context.SaveChangesAsync();
                            }
                        }
                    }
                }

                if (targetStock != null)
                {
                    stockInsumos.Add(targetStock);
                }

                // Incluir los demás registros con stock disponible para este insumo (sede actual o central 15)
                var otrosStockPI = await _context.StockInsumos
                    .Include(x => x.ProductoIntermedio)
                    .Where(x =>
                        x.ProductoIntermedio != null &&
                        x.ProductoIntermedio.IdInsumo == idInsumo &&
                        (x.IdSede == idSede || x.IdSede == 15) &&
                        x.StockDisponible > 0 &&
                        (targetStock == null || x.Id != targetStock.Id) &&
                        (x.ProductoIntermedio.FechaVencimiento == null || x.ProductoIntermedio.FechaVencimiento >= ahora))
                    .OrderBy(x => x.ProductoIntermedio.FechaCreacion)
                    .ThenBy(x => x.ProductoIntermedio.FechaVencimiento)
                    .ThenBy(x => x.ProductoIntermedio.Id)
                    .ToListAsync();

                // Auto-inicializar cualquier PI huérfano sin StockInsumo
                var pisSinStock = await _context.ProductosIntermedios
                    .Where(p => p.IdInsumo == idInsumo && (p.IdSede == idSede || p.IdSede == 15) && !_context.StockInsumos.Any(s => s.IdProductoIntermedio == p.Id))
                    .ToListAsync();

                if (pisSinStock.Count > 0)
                {
                    foreach (var piObj in pisSinStock)
                    {
                        decimal saldoInicial = piObj.LoteEstTotal ?? (decimal)(piObj.LoteEstandar ?? 0);
                        if (saldoInicial > 0)
                        {
                            var nuevoStock = new StockInsumo
                            {
                                IdProductoIntermedio = piObj.Id,
                                IdSede = piObj.IdSede,
                                Tipo = "PI",
                                StockDisponible = saldoInicial,
                                UnidadMedida = string.IsNullOrWhiteSpace(piObj.Um) ? "G" : piObj.Um
                            };
                            _context.StockInsumos.Add(nuevoStock);
                            await _context.SaveChangesAsync();
                            otrosStockPI.Add(nuevoStock);
                        }
                    }
                }

                stockInsumos.AddRange(otrosStockPI);
            }

            return stockInsumos;
        }
        
        public async Task<int> CrearProductoIntermedio(CrearProductoIntermedioReq request)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();

            var ahora = DateTime.UtcNow;

            try
            {
                if (request.TipoUso is not ("PI-FMG" or "PI-F%"))
                {
                    throw new BadRequestException(
                        $"Tipo de uso no válido: {request.TipoUso}. Los valores permitidos son PI-FMG y PI-F%.");
                }

                if (string.Equals(request.TipoUso, "PI-FMG", StringComparison.OrdinalIgnoreCase))
                {
                    var insumosValidos = request.Insumos?
                        .Where(i => !string.IsNullOrWhiteSpace(i.CodigoInsumo) || !string.IsNullOrWhiteSpace(i.Descripcion))
                        .ToList() ?? new List<InsumoProductoIntermedioReq>();

                    int conteoCsp = insumosValidos.Count(i => i.Csp);

                    if (conteoCsp == 0)
                    {
                        throw new BadRequestException("En preparaciones de Cápsulas (PI-FMG) es obligatorio seleccionar un insumo como CSP (Cantidad Suficiente Para) para evitar sobredosificación y asegurar las cantidades correctas.");
                    }

                    if (conteoCsp > 1)
                    {
                        throw new BadRequestException("Solo se permite un único insumo como CSP (Cantidad Suficiente Para).");
                    }
                }
                else
                {
                    var insumosValidos = request.Insumos?
                        .Where(i => !string.IsNullOrWhiteSpace(i.CodigoInsumo) || !string.IsNullOrWhiteSpace(i.Descripcion))
                        .ToList() ?? new List<InsumoProductoIntermedioReq>();

                    if (insumosValidos.Count(i => i.Csp) > 1)
                    {
                        throw new BadRequestException("Solo se permite un único insumo como CSP (Cantidad Suficiente Para).");
                    }
                }

                ProductoIntermedio productoIntermedio =
                    new ProductoIntermedioMapper().CrearProductoIntermedio(request);

                if (!productoIntermedio.FechaVencimiento.HasValue && productoIntermedio.FechaEmision.HasValue)
                {
                    productoIntermedio.FechaVencimiento = productoIntermedio.FechaEmision.Value.AddMonths(10);
                }

                if (productoIntermedio.FechaEmision.HasValue)
                {
                    productoIntermedio.FechaEmision = productoIntermedio.FechaEmision.Value.Kind switch
                    {
                        DateTimeKind.Unspecified => DateTime.SpecifyKind(productoIntermedio.FechaEmision.Value, DateTimeKind.Utc),
                        DateTimeKind.Local => productoIntermedio.FechaEmision.Value.ToUniversalTime(),
                        _ => productoIntermedio.FechaEmision.Value
                    };
                }

                if (productoIntermedio.FechaVencimiento.HasValue)
                {
                    productoIntermedio.FechaVencimiento = productoIntermedio.FechaVencimiento.Value.Kind switch
                    {
                        DateTimeKind.Unspecified => DateTime.SpecifyKind(productoIntermedio.FechaVencimiento.Value, DateTimeKind.Utc),
                        DateTimeKind.Local => productoIntermedio.FechaVencimiento.Value.ToUniversalTime(),
                        _ => productoIntermedio.FechaVencimiento.Value
                    };
                }

                _context.ProductosIntermedios.Add(productoIntermedio);

                // ============================================================
                // EMPAQUES
                // ============================================================

                var listaEmpaques = request.IdEmpaques?.ToList() ?? new List<int>();

                if (listaEmpaques.Count > 0)
                {
                    var empaquesRelacionados = new List<int>();

                    foreach (var idEmpaque in listaEmpaques)
                    {
                        var empaque = await _context.Empaques
                            .Where(x => x.Id == idEmpaque)
                            .Select(x => new
                            {
                                x.IdCaja,
                                x.IdFunda,
                                x.IdEtiqueta1,
                                x.IdEtiqueta2
                            })
                            .FirstOrDefaultAsync();

                        if (empaque == null)
                        {
                            throw new NotFoundException(
                                $"No existe este Empaque con id {idEmpaque}");
                        }

                        empaquesRelacionados.Add(idEmpaque);

                        if (empaque.IdCaja.HasValue)
                            empaquesRelacionados.Add(empaque.IdCaja.Value);

                        if (empaque.IdFunda.HasValue)
                            empaquesRelacionados.Add(empaque.IdFunda.Value);

                        if (empaque.IdEtiqueta1.HasValue)
                            empaquesRelacionados.Add(empaque.IdEtiqueta1.Value);

                        if (empaque.IdEtiqueta2.HasValue)
                            empaquesRelacionados.Add(empaque.IdEtiqueta2.Value);
                    }

                    var conteoEmpaques = empaquesRelacionados
                        .GroupBy(x => x)
                        .ToDictionary(
                            g => g.Key,
                            g => (decimal)g.Count());

                    foreach (var conteoEmpaque in conteoEmpaques)
                    {
                        decimal cantidadPendiente = conteoEmpaque.Value;

                        var stockEmpaques = await _context.StockEmpaques
                            .Where(x =>
                                x.CompraEmpaque.IdEmpaque == conteoEmpaque.Key &&
                                x.IdSede == request.IdSede &&
                                x.StockDisponible > 0 &&
                                (x.CompraEmpaque.FechaVencimiento == null || x.CompraEmpaque.FechaVencimiento >= ahora))
                            .OrderBy(x => string.IsNullOrEmpty(x.CompraEmpaque.Lote) ? 1 : 0)
                            .ThenBy(x => x.CompraEmpaque.FechaVencimiento.HasValue ? x.CompraEmpaque.FechaVencimiento.Value : DateTime.MaxValue)
                            .ThenBy(x => x.CompraEmpaque.FechaCreacion)
                            .ThenBy(x => x.CompraEmpaque.Id)
                            .ToListAsync();


                        var empaqueProductoIntermedio = new EmpaqueProductoIntermedio
                        {
                            IdEmpaque = conteoEmpaque.Key,
                            ProductoIntermedio = productoIntermedio
                        };

                        _context.EmpaqueProductoIntermedios.Add(
                            empaqueProductoIntermedio);

                        foreach (var stockEmpaque in stockEmpaques)
                        {
                            if (cantidadPendiente <= 0)
                                break;

                            decimal cantidadConsumida =
                                Math.Min(stockEmpaque.StockDisponible, cantidadPendiente);

                            _context.StockEmpaqueProductoIntermedios.Add(
                                new StockEmpaqueProductoIntermedio
                                {
                                    Cantidad = cantidadConsumida,
                                    IdStockEmpaque = stockEmpaque.Id,
                                    UnidadMedida = "UND",
                                    EmpaqueProductoIntermedio =
                                        empaqueProductoIntermedio
                                });

                            stockEmpaque.StockDisponible -= cantidadConsumida;
                            cantidadPendiente -= cantidadConsumida;
                        }

                        if (cantidadPendiente > 0)
                        {
                            var empaqueDesc = await _context.Empaques
                                .Where(e => e.Id == conteoEmpaque.Key)
                                .Select(e => e.Descripcion)
                                .FirstOrDefaultAsync() ?? conteoEmpaque.Key.ToString();

                            throw new BadRequestException(
                                $"No se puede registrar por falta de stock en el empaque '{empaqueDesc}'. Faltante: {cantidadPendiente}.");
                        }
                    }
                }

                // ============================================================
                // INSUMOS
                // ============================================================

                foreach (var fInsumo in request.Insumos)
                {
                    if (!string.IsNullOrWhiteSpace(fInsumo.Registro) && fInsumo.Registro.Trim().StartsWith("PI", StringComparison.OrdinalIgnoreCase))
                    {
                        fInsumo.Tipo = "PI";
                    }
                    else if (!string.IsNullOrWhiteSpace(fInsumo.Registro) && fInsumo.Registro.Trim().StartsWith("MP", StringComparison.OrdinalIgnoreCase))
                    {
                        fInsumo.Tipo = "MP";
                    }

                    if (fInsumo.Tipo is not ("MP" or "PI"))
                    {
                        throw new BadRequestException(
                            $"Tipo de insumo no válido: {fInsumo.Tipo}");
                    }

                    decimal cantidadUsar = (fInsumo.Practica.HasValue && fInsumo.Practica.Value > 0) ? fInsumo.Practica.Value : fInsumo.CantidadLote;

                    List<StockInsumo> stockInsumos = await ObtenerStockInsumosParaConsumo(
                        fInsumo.IdInsumo,
                        fInsumo.Tipo,
                        request.IdSede,
                        fInsumo.Registro,
                        fInsumo.Lote,
                        ahora);

                    decimal stockDisponibleTotal = stockInsumos.Sum(x => x.StockDisponible);
                    if (stockInsumos.Count == 0 || stockDisponibleTotal < cantidadUsar)
                    {
                        var insumoNombre = await _context.Insumos
                            .Where(i => i.Id == fInsumo.IdInsumo)
                            .Select(i => i.Descripcion)
                            .FirstOrDefaultAsync() ?? fInsumo.CodigoInsumo ?? fInsumo.IdInsumo.ToString();

                        string regDetalle = (!string.IsNullOrWhiteSpace(fInsumo.Registro) && fInsumo.Registro != "---" && fInsumo.Registro != "-")
                            ? $" en el registro '{fInsumo.Registro}'"
                            : "";

                        throw new BadRequestException(
                            $"No se puede registrar por falta de stock{regDetalle} en el insumo '{insumoNombre}'. Stock disponible: {stockDisponibleTotal} {fInsumo.UnidadMedida}, requerido: {cantidadUsar} {fInsumo.UnidadMedida}.");
                    }

                    var insumoProductoIntermedio =
                        new ProductoIntermedioMapper()
                            .CrearInsumosProductoIntermedio(fInsumo);

                    insumoProductoIntermedio.IdCreador = request.IdCreador;
                    insumoProductoIntermedio.ProductoIntermedio = productoIntermedio;
                    insumoProductoIntermedio.Csp = fInsumo.Csp;
                    insumoProductoIntermedio.Lote = fInsumo.Lote;
                    insumoProductoIntermedio.Registro = fInsumo.Registro;
                    insumoProductoIntermedio.Practica = fInsumo.Practica ?? fInsumo.CantidadLote;

                    _context.InsumoProductoIntermedios.Add(
                        insumoProductoIntermedio);

                    foreach (var stockInsumo in stockInsumos)
                    {
                        if (cantidadUsar <= 0)
                            break;

                        decimal cantidadConsumida =
                            Math.Min(stockInsumo.StockDisponible, cantidadUsar);

                        if (cantidadConsumida <= 0)
                            continue;

                        _context.StockInsumoProductoIntermedios.Add(
                            new StockInsumoProductoIntermedio
                            {
                                Cantidad = cantidadConsumida,
                                IdCreador = request.IdCreador,
                                InsumoProductoIntermedio =
                                    insumoProductoIntermedio,
                                IdStockInsumo = stockInsumo.Id
                            });

                        stockInsumo.StockDisponible -= cantidadConsumida;
                        cantidadUsar -= cantidadConsumida;
                    }

                    if (cantidadUsar > 0)
                    {
                        var insumoNombre = await _context.Insumos
                            .Where(i => i.Id == fInsumo.IdInsumo)
                            .Select(i => i.Descripcion)
                            .FirstOrDefaultAsync() ?? fInsumo.CodigoInsumo ?? fInsumo.IdInsumo.ToString();

                        throw new BadRequestException(
                            $"No se puede registrar por falta de stock en el insumo '{insumoNombre}'. Cantidad requerida: {fInsumo.CantidadLote}, faltante: {cantidadUsar}.");
                    }
                }

                // ============================================================
                // STOCK DEL PRODUCTO INTERMEDIO
                // ============================================================

                var stockDisponibleProductoIntermedio =
                    request.TipoUso == "PI-FMG"
                        ? request.LoteEstandar
                        : request.LoteEstTotal;

                var stockInsumoAdd = new StockInsumo
                {
                    Tipo = "PI",
                    ProductoIntermedio = productoIntermedio,
                    UnidadMedida = request.Um,
                    IdSede = request.IdSede,
                    StockDisponible = stockDisponibleProductoIntermedio
                };

                _context.StockInsumos.Add(stockInsumoAdd);

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return productoIntermedio.Id;
            }
            catch (NotFoundException)
            {
                await transaction.RollbackAsync();
                throw;
            }
            catch (BadRequestException)
            {
                await transaction.RollbackAsync();
                throw;
            }
            catch (Exception ex)
            {
                try
                {
                    await transaction.RollbackAsync();
                }
                catch (Exception rollbackEx)
                {
                    _logger.LogError(
                        rollbackEx,
                        "Falló el rollback de la transacción al crear ProductoIntermedio");
                }

                _logger.LogError(
                    ex,
                    "Error al crear ProductoIntermedio: {Detail}",
                    ex.InnerException?.Message ?? ex.Message);

                throw new BadRequestException(
                    ex.InnerException != null
                        ? $"{ex.Message} -> {ex.InnerException.Message}"
                        : ex.Message);
            }
        }

        public async Task<int> ActualizarProductoIntermedio(
            int id,
            ActualizarProductoIntermedioReq request)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();

            var ahora = DateTime.UtcNow;

            try
            {
                if (request.TipoUso is not ("PI-FMG" or "PI-F%"))
                {
                    throw new BadRequestException(
                        $"Tipo de uso no válido: {request.TipoUso}");
                }

                if (string.Equals(request.TipoUso, "PI-FMG", StringComparison.OrdinalIgnoreCase))
                {
                    var insumosValidos = request.Insumos?
                        .Where(i => !string.IsNullOrWhiteSpace(i.CodigoInsumo) || !string.IsNullOrWhiteSpace(i.Descripcion))
                        .ToList() ?? new List<InsumoProductoIntermedioReq>();

                    int conteoCsp = insumosValidos.Count(i => i.Csp);

                    if (conteoCsp == 0)
                    {
                        throw new BadRequestException("En preparaciones de Cápsulas (PI-FMG) es obligatorio seleccionar un insumo como CSP (Cantidad Suficiente Para) para evitar sobredosificación y asegurar las cantidades correctas.");
                    }

                    if (conteoCsp > 1)
                    {
                        throw new BadRequestException("Solo se permite un único insumo como CSP (Cantidad Suficiente Para).");
                    }
                }
                else
                {
                    var insumosValidos = request.Insumos?
                        .Where(i => !string.IsNullOrWhiteSpace(i.CodigoInsumo) || !string.IsNullOrWhiteSpace(i.Descripcion))
                        .ToList() ?? new List<InsumoProductoIntermedioReq>();

                    if (insumosValidos.Count(i => i.Csp) > 1)
                    {
                        throw new BadRequestException("Solo se permite un único insumo como CSP (Cantidad Suficiente Para).");
                    }
                }

                var productoIntermedio = await _context.ProductosIntermedios
                    .FirstOrDefaultAsync(x => x.Id == id);

                if (productoIntermedio == null)
                {
                    throw new NotFoundException(
                        $"No existe el Producto Intermedio con id {id}");
                }

                // ============================================================
                // OBTENER RELACIONES Y STOCK CONSUMIDO ANTERIORMENTE
                // ============================================================

                var empaquesProductoIntermedio =
                    await _context.EmpaqueProductoIntermedios
                        .Where(x => x.ProductoIntermedio.Id == id)
                        .Include(x => x.StockEmpaqueProductoIntermedios)
                        .ToListAsync();

                var consumosEmpaques = empaquesProductoIntermedio
                    .SelectMany(x => x.StockEmpaqueProductoIntermedios)
                    .ToList();

                foreach (var consumo in consumosEmpaques)
                {
                    var stockEmpaque = await _context.StockEmpaques
                        .FirstOrDefaultAsync(x => x.Id == consumo.IdStockEmpaque);

                    if (stockEmpaque != null)
                    {
                        stockEmpaque.StockDisponible += consumo.Cantidad;
                    }
                }

                var insumosProductoIntermedio =
                    await _context.InsumoProductoIntermedios
                        .Where(x => x.ProductoIntermedio.Id == id)
                        .Include(x => x.StockInsumoProductoIntermedios)
                        .ToListAsync();

                var consumosInsumos = insumosProductoIntermedio
                    .SelectMany(x => x.StockInsumoProductoIntermedios)
                    .ToList();

                foreach (var consumo in consumosInsumos)
                {
                    var stockInsumo = await _context.StockInsumos
                        .FirstOrDefaultAsync(x => x.Id == consumo.IdStockInsumo);

                    if (stockInsumo != null)
                    {
                        stockInsumo.StockDisponible += consumo.Cantidad;
                    }
                }

                // ============================================================
                // ELIMINAR CONSUMOS ANTERIORES
                // ============================================================

                if (consumosEmpaques.Count > 0)
                {
                    _context.StockEmpaqueProductoIntermedios.RemoveRange(
                        consumosEmpaques);
                }

                if (empaquesProductoIntermedio.Count > 0)
                {
                    _context.EmpaqueProductoIntermedios.RemoveRange(
                        empaquesProductoIntermedio);
                }

                if (consumosInsumos.Count > 0)
                {
                    _context.StockInsumoProductoIntermedios.RemoveRange(
                        consumosInsumos);
                }

                if (insumosProductoIntermedio.Count > 0)
                {
                    _context.InsumoProductoIntermedios.RemoveRange(
                        insumosProductoIntermedio);
                }

                // Guardar cambios para que PostgreSQL refleje el stock revertido y los consumos eliminados antes de re-consumir
                await _context.SaveChangesAsync();

                // ============================================================
                // ACTUALIZAR PRODUCTO INTERMEDIO
                // ============================================================

                productoIntermedio.Lote = request.Lote;
                productoIntermedio.IdInsumo = request.IdInsumo;
                productoIntermedio.LoteEstandar = request.LoteEstandar;
                productoIntermedio.PesoUnidad = request.PesoUnidad ?? (request.Cantidad > 0 ? request.Cantidad : productoIntermedio.PesoUnidad);
                productoIntermedio.LoteEstTotal = request.LoteEstTotal;
                productoIntermedio.TipoUso = request.TipoUso;
                productoIntermedio.Um = request.Um;
                productoIntermedio.FechaEmision = request.FechaEmision;
                productoIntermedio.FechaVencimiento = request.FechaVencimiento;
                productoIntermedio.IdElaborado = request.IdElaborado;
                productoIntermedio.IdAutorizado = request.IdAutorizado;
                productoIntermedio.Procedimiento = request.Procedimiento;
                productoIntermedio.Aspecto = request.Aspecto;
                productoIntermedio.Color = request.Color;
                productoIntermedio.Olor = request.Olor;
                productoIntermedio.Ph = request.Ph;
                productoIntermedio.CondicionAlmacenamiento =
                    request.CondicionAlmacenamiento;
                productoIntermedio.IdModificador = request.IdModificador;
                productoIntermedio.FechaModificacion = ahora;

                if (!productoIntermedio.FechaVencimiento.HasValue && productoIntermedio.FechaEmision.HasValue)
                {
                    productoIntermedio.FechaVencimiento = productoIntermedio.FechaEmision.Value.AddMonths(10);
                }

                if (productoIntermedio.FechaEmision.HasValue)
                {
                    productoIntermedio.FechaEmision = productoIntermedio.FechaEmision.Value.Kind switch
                    {
                        DateTimeKind.Unspecified => DateTime.SpecifyKind(productoIntermedio.FechaEmision.Value, DateTimeKind.Utc),
                        DateTimeKind.Local => productoIntermedio.FechaEmision.Value.ToUniversalTime(),
                        _ => productoIntermedio.FechaEmision.Value
                    };
                }

                if (productoIntermedio.FechaVencimiento.HasValue)
                {
                    productoIntermedio.FechaVencimiento = productoIntermedio.FechaVencimiento.Value.Kind switch
                    {
                        DateTimeKind.Unspecified => DateTime.SpecifyKind(productoIntermedio.FechaVencimiento.Value, DateTimeKind.Utc),
                        DateTimeKind.Local => productoIntermedio.FechaVencimiento.Value.ToUniversalTime(),
                        _ => productoIntermedio.FechaVencimiento.Value
                    };
                }

                // ============================================================
                // EMPAQUES
                // ============================================================

                var listaEmpaques = request.IdEmpaques?.ToList()
                    ?? new List<int>();

                if (listaEmpaques.Count > 0)
                {
                    var empaquesRelacionados = new List<int>();

                    foreach (var idEmpaque in listaEmpaques)
                    {
                        var empaque = await _context.Empaques
                            .Where(x => x.Id == idEmpaque)
                            .Select(x => new
                            {
                                x.IdCaja,
                                x.IdFunda,
                                x.IdEtiqueta1,
                                x.IdEtiqueta2
                            })
                            .FirstOrDefaultAsync();

                        if (empaque == null)
                        {
                            throw new NotFoundException(
                                $"No existe este Empaque con id {idEmpaque}");
                        }

                        empaquesRelacionados.Add(idEmpaque);

                        if (empaque.IdCaja.HasValue)
                            empaquesRelacionados.Add(empaque.IdCaja.Value);

                        if (empaque.IdFunda.HasValue)
                            empaquesRelacionados.Add(empaque.IdFunda.Value);

                        if (empaque.IdEtiqueta1.HasValue)
                            empaquesRelacionados.Add(empaque.IdEtiqueta1.Value);

                        if (empaque.IdEtiqueta2.HasValue)
                            empaquesRelacionados.Add(empaque.IdEtiqueta2.Value);
                    }

                    var conteoEmpaques = empaquesRelacionados
                        .GroupBy(x => x)
                        .ToDictionary(
                            x => x.Key,
                            x => (decimal)x.Count());

                    foreach (var conteoEmpaque in conteoEmpaques)
                    {
                        decimal cantidadPendiente = conteoEmpaque.Value;

                        var stockEmpaques = await _context.StockEmpaques
                            .Where(x =>
                                x.CompraEmpaque.IdEmpaque ==
                                    conteoEmpaque.Key &&
                                x.IdSede == productoIntermedio.IdSede &&
                                x.StockDisponible > 0 &&
                                (x.CompraEmpaque.FechaVencimiento == null || x.CompraEmpaque.FechaVencimiento >= ahora))
                            .OrderBy(x => string.IsNullOrEmpty(x.CompraEmpaque.Lote) ? 1 : 0)
                            .ThenBy(x => x.CompraEmpaque.FechaVencimiento.HasValue ? x.CompraEmpaque.FechaVencimiento.Value : DateTime.MaxValue)
                            .ThenBy(x => x.CompraEmpaque.FechaCreacion)
                            .ThenBy(x => x.CompraEmpaque.Id)
                            .ToListAsync();

                        if (stockEmpaques.Count == 0)
                        {
                            throw new NotFoundException(
                                $"No hay stock disponible para el empaque " +
                                $"{conteoEmpaque.Key}");
                        }

                        var stockDisponible =
                            stockEmpaques.Sum(x => x.StockDisponible);

                        if (stockDisponible < cantidadPendiente)
                        {
                            throw new BadRequestException(
                                $"Stock insuficiente para el empaque " +
                                $"{conteoEmpaque.Key}. " +
                                $"Disponible: {stockDisponible}, " +
                                $"requerido: {cantidadPendiente}");
                        }

                        var empaqueProductoIntermedio =
                            new EmpaqueProductoIntermedio
                            {
                                Id = 0,
                                IdEmpaque = conteoEmpaque.Key,
                                IdProductoIntermedio = productoIntermedio.Id,
                                ProductoIntermedio = productoIntermedio
                            };

                        _context.EmpaqueProductoIntermedios.Add(
                            empaqueProductoIntermedio);

                        foreach (var stockEmpaque in stockEmpaques)
                        {
                            if (cantidadPendiente <= 0)
                                break;

                            decimal cantidadConsumida = Math.Min(
                                stockEmpaque.StockDisponible,
                                cantidadPendiente);

                            _context.StockEmpaqueProductoIntermedios.Add(
                                new StockEmpaqueProductoIntermedio
                                {
                                    Cantidad = cantidadConsumida,
                                    IdStockEmpaque = stockEmpaque.Id,
                                    UnidadMedida = "UND",
                                    EmpaqueProductoIntermedio =
                                        empaqueProductoIntermedio
                                });

                            stockEmpaque.StockDisponible -= cantidadConsumida;
                            cantidadPendiente -= cantidadConsumida;
                        }

                        if (cantidadPendiente > 0)
                        {
                            throw new BadRequestException(
                                $"No se pudo completar el consumo del " +
                                $"empaque {conteoEmpaque.Key}");
                        }
                    }
                }

                // ============================================================
                // INSUMOS
                // ============================================================

                foreach (var fInsumo in request.Insumos)
                {
                    if (!string.IsNullOrWhiteSpace(fInsumo.Registro) && fInsumo.Registro.Trim().StartsWith("PI", StringComparison.OrdinalIgnoreCase))
                    {
                        fInsumo.Tipo = "PI";
                    }
                    else if (!string.IsNullOrWhiteSpace(fInsumo.Registro) && fInsumo.Registro.Trim().StartsWith("MP", StringComparison.OrdinalIgnoreCase))
                    {
                        fInsumo.Tipo = "MP";
                    }

                    if (fInsumo.Tipo is not ("MP" or "PI"))
                    {
                        throw new BadRequestException(
                            $"Tipo de insumo no válido: {fInsumo.Tipo}");
                    }

                    decimal cantidadUsar = (fInsumo.Practica.HasValue && fInsumo.Practica.Value > 0) ? fInsumo.Practica.Value : fInsumo.CantidadLote;

                    List<StockInsumo> stockInsumos = await ObtenerStockInsumosParaConsumo(
                        fInsumo.IdInsumo,
                        fInsumo.Tipo,
                        productoIntermedio.IdSede,
                        fInsumo.Registro,
                        fInsumo.Lote,
                        ahora);

                    decimal stockDisponibleTotal = stockInsumos.Sum(x => x.StockDisponible);
                    if (stockInsumos.Count == 0 || stockDisponibleTotal < cantidadUsar)
                    {
                        var insumoNombre = await _context.Insumos
                            .Where(i => i.Id == fInsumo.IdInsumo)
                            .Select(i => i.Descripcion)
                            .FirstOrDefaultAsync() ?? fInsumo.CodigoInsumo ?? fInsumo.IdInsumo.ToString();

                        string regDetalle = (!string.IsNullOrWhiteSpace(fInsumo.Registro) && fInsumo.Registro != "---" && fInsumo.Registro != "-")
                            ? $" en el registro '{fInsumo.Registro}'"
                            : "";

                        throw new BadRequestException(
                            $"No se puede actualizar por falta de stock{regDetalle} en el insumo '{insumoNombre}'. Stock disponible: {stockDisponibleTotal} {fInsumo.UnidadMedida}, requerido: {cantidadUsar} {fInsumo.UnidadMedida}.");
                    }

                    var insumoProductoIntermedio =
                        new ProductoIntermedioMapper()
                            .CrearInsumosProductoIntermedio(fInsumo);

                    insumoProductoIntermedio.Id = 0;
                    insumoProductoIntermedio.IdCreador =
                        request.IdModificador > 0 ? request.IdModificador : productoIntermedio.IdCreador;
                    insumoProductoIntermedio.IdModificador =
                        request.IdModificador > 0 ? request.IdModificador : null;
                    insumoProductoIntermedio.FechaModificacion = ahora;
                    insumoProductoIntermedio.IdProductoIntermedio = productoIntermedio.Id;
                    insumoProductoIntermedio.ProductoIntermedio = productoIntermedio;
                    insumoProductoIntermedio.Csp = fInsumo.Csp;
                    insumoProductoIntermedio.Lote = fInsumo.Lote;
                    insumoProductoIntermedio.Registro = fInsumo.Registro;
                    insumoProductoIntermedio.Practica = fInsumo.Practica ?? fInsumo.CantidadLote;

                    _context.InsumoProductoIntermedios.Add(
                        insumoProductoIntermedio);

                    foreach (var stockInsumo in stockInsumos)
                    {
                        if (cantidadUsar <= 0)
                            break;

                        decimal cantidadConsumida = Math.Min(
                            stockInsumo.StockDisponible,
                            cantidadUsar);

                        _context.StockInsumoProductoIntermedios.Add(
                            new StockInsumoProductoIntermedio
                            {
                                Cantidad = cantidadConsumida,
                                IdCreador = request.IdModificador,
                                InsumoProductoIntermedio =
                                    insumoProductoIntermedio,
                                IdStockInsumo = stockInsumo.Id
                            });

                        stockInsumo.StockDisponible -= cantidadConsumida;
                        cantidadUsar -= cantidadConsumida;
                    }

                    if (cantidadUsar > 0)
                    {
                        throw new BadRequestException(
                            $"No se pudo completar el consumo del insumo " +
                            $"{fInsumo.IdInsumo}");
                    }
                }

                // ============================================================
                // ACTUALIZAR STOCK DEL PRODUCTO INTERMEDIO
                // ============================================================

                var stockProductoIntermedio =
                    await _context.StockInsumos
                        .FirstOrDefaultAsync(x =>
                            x.ProductoIntermedio.Id == id &&
                            x.Tipo == "PI");

                decimal nuevoStock =
                    request.TipoUso == "PI-FMG"
                        ? request.LoteEstandar
                        : request.LoteEstTotal;

                if (stockProductoIntermedio == null)
                {
                    stockProductoIntermedio = new StockInsumo
                    {
                        Tipo = "PI",
                        ProductoIntermedio = productoIntermedio,
                        UnidadMedida = request.Um,
                        IdSede = productoIntermedio.IdSede,
                        StockDisponible = nuevoStock
                    };

                    _context.StockInsumos.Add(stockProductoIntermedio);
                }
                else
                {
                    stockProductoIntermedio.UnidadMedida = request.Um;
                    stockProductoIntermedio.IdSede = productoIntermedio.IdSede;
                    stockProductoIntermedio.StockDisponible = nuevoStock;
                }

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return productoIntermedio.Id;
            }
            catch (NotFoundException)
            {
                await transaction.RollbackAsync();
                throw;
            }
            catch (BadRequestException)
            {
                await transaction.RollbackAsync();
                throw;
            }
            catch (Exception ex)
            {
                try
                {
                    await transaction.RollbackAsync();
                }
                catch (Exception rollbackEx)
                {
                    _logger.LogError(
                        rollbackEx,
                        "Falló el rollback al actualizar ProductoIntermedio {Id}",
                        id);
                }

                _logger.LogError(
                    ex,
                    "Error al actualizar ProductoIntermedio {Id}: {Detail}",
                    id,
                    ex.InnerException?.Message ?? ex.Message);

                throw new BadRequestException(
                    ex.InnerException != null
                        ? $"{ex.Message} -> {ex.InnerException.Message}"
                        : ex.Message);
            }
        }

        public async Task<int> ActualizarInsumosProductoIntermedio(
            int id,
            ActualizarInsumosPIReq request)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();

            var ahora = DateTime.UtcNow;

            try
            {
                var productoIntermedio = await _context.ProductosIntermedios
                    .FirstOrDefaultAsync(x => x.Id == id);

                if (productoIntermedio == null)
                {
                    throw new NotFoundException(
                        $"No existe el Producto Intermedio con id {id}");
                }

                // ============================================================
                // OBTENER INSUMOS EXISTENTES Y SU STOCK CONSUMIDO ANTERIORMENTE
                // ============================================================

                var insumosProductoIntermedio =
                    await _context.InsumoProductoIntermedios
                        .Where(x => x.IdProductoIntermedio == id)
                        .Include(x => x.Insumo)
                        .Include(x => x.StockInsumoProductoIntermedios)
                        .ToListAsync();

                if (insumosProductoIntermedio.Count == 0)
                {
                    throw new NotFoundException(
                        $"No se encontraron insumos asociados al Producto Intermedio con id {id}");
                }

                var consumosInsumos = insumosProductoIntermedio
                    .SelectMany(x => x.StockInsumoProductoIntermedios)
                    .ToList();

                // 1. Revertir el stock que había sido consumido anteriormente
                foreach (var consumo in consumosInsumos)
                {
                    var stockInsumo = await _context.StockInsumos
                        .FirstOrDefaultAsync(x => x.Id == consumo.IdStockInsumo);

                    if (stockInsumo != null)
                    {
                        stockInsumo.StockDisponible += consumo.Cantidad;
                    }
                }

                // 2. Eliminar los registros antiguos de detalle de consumo de stock
                if (consumosInsumos.Count > 0)
                {
                    _context.StockInsumoProductoIntermedios.RemoveRange(
                        consumosInsumos);
                }

                // Guardar cambios para que el stock revertido sea visible en la base de datos
                await _context.SaveChangesAsync();

                // ============================================================
                // ACTUALIZAR CantidadLote EN INSUMOS EXISTENTES Y RE-CONSUMIR STOCK
                // ============================================================

                foreach (var item in request.Insumos)
                {
                    var insumoPI = (item.Id.HasValue && item.Id.Value > 0)
                        ? insumosProductoIntermedio.FirstOrDefault(x => x.Id == item.Id.Value)
                        : (!string.IsNullOrEmpty(item.Variable)
                            ? insumosProductoIntermedio.FirstOrDefault(x => x.IdInsumo == item.IdInsumo && x.Variable == item.Variable)
                            : insumosProductoIntermedio.FirstOrDefault(x => x.IdInsumo == item.IdInsumo));

                    if (insumoPI == null)
                    {
                        throw new NotFoundException(
                            $"El insumo con id {item.IdInsumo} no forma parte de este Producto Intermedio.");
                    }

                    // Actualizar la propiedad CantidadLote y auditoría en el registro existente
                    insumoPI.CantidadLote = item.CantidadLote;
                    insumoPI.Practica = item.Practica ?? item.CantidadLote;
                    insumoPI.FechaModificacion = ahora;
                    if (request.IdModificador > 0)
                    {
                        insumoPI.IdModificador = request.IdModificador;
                    }

                    decimal cantidadUsar = (item.Practica.HasValue && item.Practica.Value > 0) ? item.Practica.Value : item.CantidadLote;

                    if (cantidadUsar <= 0)
                    {
                        continue;
                    }

                    string tipo = !string.IsNullOrEmpty(item.Tipo)
                        ? item.Tipo
                        : ((insumoPI.Insumo != null && (insumoPI.Insumo.Clasificacion == "PI" || (insumoPI.Insumo.Tipo != null && insumoPI.Insumo.Tipo.StartsWith("PI")))) ? "PI" : "MP");

                    List<StockInsumo> stockInsumos = await ObtenerStockInsumosParaConsumo(
                        insumoPI.IdInsumo,
                        tipo,
                        productoIntermedio.IdSede,
                        insumoPI.Registro,
                        insumoPI.Lote,
                        ahora);

                    if (stockInsumos.Count == 0)
                    {
                        throw new NotFoundException(
                            $"No hay stock disponible para el insumo {insumoPI.IdInsumo}");
                    }

                    var stockDisponible =
                        stockInsumos.Sum(x => x.StockDisponible);

                    if (stockDisponible < cantidadUsar)
                    {
                        throw new BadRequestException(
                            $"Stock insuficiente para el insumo {insumoPI.IdInsumo}. " +
                            $"Disponible: {stockDisponible}, " +
                            $"requerido: {cantidadUsar}");
                    }

                    foreach (var stockInsumo in stockInsumos)
                    {
                        if (cantidadUsar <= 0)
                            break;

                        decimal cantidadConsumida = Math.Min(
                            stockInsumo.StockDisponible,
                            cantidadUsar);

                        _context.StockInsumoProductoIntermedios.Add(
                            new StockInsumoProductoIntermedio
                            {
                                Cantidad = cantidadConsumida,
                                IdCreador = request.IdModificador > 0 ? request.IdModificador : insumoPI.IdCreador,
                                InsumoProductoIntermedio = insumoPI,
                                IdStockInsumo = stockInsumo.Id
                            });

                        stockInsumo.StockDisponible -= cantidadConsumida;
                        cantidadUsar -= cantidadConsumida;
                    }

                    if (cantidadUsar > 0)
                    {
                        throw new BadRequestException(
                            $"No se pudo completar el consumo del insumo {insumoPI.IdInsumo}");
                    }
                }

                if (request.IdModificador > 0)
                {
                    productoIntermedio.IdModificador = request.IdModificador;
                    productoIntermedio.FechaModificacion = ahora;
                }

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return productoIntermedio.Id;
            }
            catch (NotFoundException)
            {
                await transaction.RollbackAsync();
                throw;
            }
            catch (BadRequestException)
            {
                await transaction.RollbackAsync();
                throw;
            }
            catch (Exception ex)
            {
                try
                {
                    await transaction.RollbackAsync();
                }
                catch (Exception rollbackEx)
                {
                    _logger.LogError(
                        rollbackEx,
                        "Falló el rollback al actualizar insumos de ProductoIntermedio {Id}",
                        id);
                }

                _logger.LogError(
                    ex,
                    "Error al actualizar insumos de ProductoIntermedio {Id}: {Detail}",
                    id,
                    ex.InnerException?.Message ?? ex.Message);

                throw new BadRequestException(
                    ex.InnerException != null
                        ? $"{ex.Message} -> {ex.InnerException.Message}"
                        : ex.Message);
            }
        }
                        public async Task<IEnumerable<ConsumoPIRes>> DetalleConsumo(int id)
        {
            // 1. Obtener la fórmula completa registrada para este Producto Intermedio (fuente de verdad íntegra)
            var insumosFormula = await _context.InsumoProductoIntermedios
                .Include(i => i.Insumo)
                .Include(i => i.StockInsumoProductoIntermedios)
                    .ThenInclude(s => s.StockInsumo)
                        .ThenInclude(si => si.CompraInsumo)
                .Where(w => w.IdProductoIntermedio == id)
                .OrderBy(ob => ob.Variable)
                .ThenBy(ob => ob.Id)
                .ToListAsync();

            if (insumosFormula != null && insumosFormula.Any())
            {
                var res = insumosFormula.Select(s => {
                    string lote = s.Lote ?? "";
                    string registro = s.Registro ?? "";

                    if (string.IsNullOrEmpty(lote) || string.IsNullOrEmpty(registro))
                    {
                        var firstStock = s.StockInsumoProductoIntermedios.FirstOrDefault(x => x.Cantidad > 0);
                        if (firstStock != null && firstStock.StockInsumo != null)
                        {
                            if (string.IsNullOrEmpty(lote))
                                lote = firstStock.StockInsumo.CompraInsumo?.Lote ?? "";
                            if (string.IsNullOrEmpty(registro) && firstStock.StockInsumo.CompraInsumo != null)
                                registro = "MP" + Alfanumerico.ConvertToBase36(firstStock.StockInsumo.CompraInsumo.Id);
                        }
                    }

                    return new ConsumoPIRes()
                    {
                        Id = s.Id,
                        IdInsumo = s.IdInsumo,
                        Codigo = UtilFamilia.CodigoInsumo(s.IdInsumo),
                        Porcentaje = s.Porcentaje,
                        Descripcion = s.Insumo != null ? s.Insumo.Descripcion : "",
                        V = s.Variable,
                        Lote = lote,
                        Registro = registro,
                        CantidadUnidad = s.CantidadUnidad,
                        FactorCorreccion = s.FactorCorrecion,
                        Dilucion = s.Dilucion,
                        Um = s.UnidadMedida,
                        CantidadLote = s.CantidadLote,
                        Practica = s.Practica ?? s.CantidadLote,
                        CSP = s.Csp
                    };
                }).ToList();

                return res;
            }

            // 2. Fallback maestro: Buscar por el IdInsumo asociado al ProductoIntermedio (fórmula patrón)
            var pi = await _context.ProductosIntermedios.FindAsync(id);
            if (pi != null && pi.IdInsumo > 0)
            {
                int idInsumoMaster = pi.IdInsumo;
                var latestPIId = await _context.InsumoProductoIntermedios
                    .Where(w => w.ProductoIntermedio != null && w.ProductoIntermedio.IdInsumo == idInsumoMaster)
                    .OrderByDescending(ob => ob.IdProductoIntermedio)
                    .Select(s => s.IdProductoIntermedio)
                    .FirstOrDefaultAsync();

                if (latestPIId > 0)
                {
                    return await _context.InsumoProductoIntermedios
                        .Where(w => w.IdProductoIntermedio == latestPIId)
                        .OrderBy(ob => ob.Variable)
                        .Select(s => new ConsumoPIRes()
                        {
                            Id = s.Id,
                            IdInsumo = s.IdInsumo,
                            Codigo = UtilFamilia.CodigoInsumo(s.IdInsumo),
                            Porcentaje = s.Porcentaje,
                            Descripcion = s.Insumo != null ? s.Insumo.Descripcion : "",
                            V = s.Variable,
                            Lote = "",
                            Registro = "",
                            CantidadUnidad = s.CantidadUnidad,
                            FactorCorreccion = s.FactorCorrecion,
                            Dilucion = s.Dilucion,
                            Um = s.UnidadMedida,
                            CantidadLote = s.CantidadLote,
                            Practica = s.Practica ?? s.CantidadLote,
                            CSP = s.Csp
                        })
                        .AsNoTracking()
                        .ToListAsync();
                }
            }

            return new List<ConsumoPIRes>();
        }

        public async Task<bool> ActualizarCondicionAlmacenamiento(int id, string condicion)
        {
            var pi = await _context.ProductosIntermedios.FindAsync(id);
            if (pi == null) return false;

            pi.CondicionAlmacenamiento = condicion;
            await _context.SaveChangesAsync();
            return true;
        }

        public async Task<IEnumerable<TablaPIRes>> ListaProductoIntermedio(int? idSede = null)
        {
            var query = _context.ProductosIntermedios.AsQueryable();
            if (idSede.HasValue && idSede.Value > 0)
            {
                query = query.Where(w => w.IdSede == idSede.Value);
            }

            // Solo las columnas de la tabla: son más de mil productos con su fórmula
            var items = await query
                .OrderByDescending(ob => ob.Id)
                .Select(s => new
                {
                    s.Id,
                    s.Lote,
                    s.LoteEstandar,
                    s.PesoUnidad,
                    s.LoteEstTotal,
                    s.TipoUso,
                    s.Um,
                    s.FechaEmision,
                    s.FechaVencimiento,
                    s.CondicionAlmacenamiento,
                    InsumoId = s.Insumo!.Id,
                    InsumoDescripcion = s.Insumo.Descripcion,
                    InsumoForma = s.Insumo.FormaFarmaceutica,
                    InsumoTipo = s.Insumo.Tipo,
                    InsumoUm = s.Insumo.UnidadMedida,
                    Elaborado = s.Elaborador != null ? s.Elaborador.Codigo : "",
                    s.IdSede,
                    SedeNombre = s.Sede != null ? s.Sede.Nombre : null,
                    Formula = s.InsumoProductoIntermedio
                        .Select(i => new { i.Porcentaje, i.CantidadUnidad, i.CantidadLote, i.Practica })
                        .ToList()
                })
                .AsSplitQuery()
                .ToListAsync();

            return items.Select(s =>
            {
                decimal loteTotal = (s.TipoUso == "PI-FMG" || s.Um == "UND")
                    ? (s.LoteEstandar ?? 0m)
                    : ((s.LoteEstTotal.HasValue && s.LoteEstTotal.Value > 0)
                        ? s.LoteEstTotal.Value
                        : (s.LoteEstandar ?? 0m));


                bool tienePractModificado = s.Formula.Any(i =>
                {
                    decimal cantTeorica = (loteTotal * i.Porcentaje) / 100m;
                    if (cantTeorica <= 0 && i.CantidadUnidad > 0 && loteTotal > 0 && (s.TipoUso == "PI-FMG" || s.Um == "UND"))
                    {
                        cantTeorica = i.CantidadUnidad * loteTotal;
                    }
                    if (cantTeorica <= 0) cantTeorica = i.CantidadLote;

                    decimal cantComparar = (i.Practica.HasValue && i.Practica.Value > 0) ? i.Practica.Value : i.CantidadLote;
                    return cantComparar > 0 && Math.Abs(cantComparar - cantTeorica) > 0.001m;
                });

                return new TablaPIRes()
                {
                    Id = s.Id,
                    Registro = "PI" + Alfanumerico.ConvertToBase36(s.Id),
                    Lote = s.Lote,
                    Codigo = UtilFamilia.CodigoInsumo(s.InsumoId),
                    Descripcion = s.InsumoDescripcion,
                    LoteEstandar = s.LoteEstandar ?? 0m,
                    PesoUnidad = s.PesoUnidad,
                    LoteEstTotal = s.LoteEstTotal,
                    Cantidad = loteTotal,
                    Tipo = !string.IsNullOrEmpty(s.InsumoForma) ? s.InsumoForma : s.InsumoTipo,
                    TipoUso = s.InsumoTipo,
                    Um = !string.IsNullOrEmpty(s.InsumoUm) ? s.InsumoUm : (s.Um ?? "G"),
                    FechaEmision = s.FechaEmision.HasValue ? s.FechaEmision.Value : DateTime.Now,
                    FechaVencimiento = s.FechaVencimiento,
                    Elaborado = s.Elaborado,
                    CondicionAlmacenamiento = s.CondicionAlmacenamiento,
                    Descargado = tienePractModificado,
                    IdSede = s.IdSede,
                    Sede = s.SedeNombre
                };
            }).ToList();
        }

        public async Task<IEnumerable<MasterPIRes>> ListaMaestraPI(string tipoUso)
        {
            var isOral = tipoUso.ToLower().Contains("oral") || tipoUso.ToLower().Contains("fmg");
            var query = _context.Insumos.AsNoTracking()
                .Where(i => i.Clasificacion == "PI" || (i.Tipo != null && i.Tipo.StartsWith("PI")));

            if (isOral)
            {
                query = query.Where(i => i.Tipo == "PI-FMG" || i.Tipo == "ORAL" || (i.FormaFarmaceutica != null && i.FormaFarmaceutica.Contains("CAP")));
            }
            else
            {
                query = query.Where(i => i.Tipo == "PI-F%" || i.Tipo == "TOPICO" || i.Tipo == "EXTERNO" || (i.Tipo != "PI-FMG" && i.Tipo != "ORAL"));
            }

            var insumos = await query
                .Select(i => new MasterPIRes
                {
                    IdInsumo = i.Id,
                    Codigo = UtilFamilia.CodigoInsumo(i.Id),
                    Descripcion = i.Descripcion,
                    TipoUso = i.Tipo,
                    Um = i.UnidadMedida,
                    FormaFarmaceutica = !string.IsNullOrEmpty(i.FormaFarmaceutica) ? i.FormaFarmaceutica : i.Tipo,
                    UltimoProductoIntermedioId = _context.ProductosIntermedios
                        .Where(pi => pi.IdInsumo == i.Id)
                        .OrderByDescending(pi => pi.Id)
                        .Select(pi => (int?)pi.Id)
                        .FirstOrDefault()
                })
                .ToListAsync();

            return insumos;
        }
        public async Task<int> EliminarProductoIntermedio(int id)
        {
            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                // 1. Cargar el ProductoIntermedio con todas sus relaciones de consumo
                ProductoIntermedio productoIntermedio = await _context.ProductosIntermedios
                    .Include(p => p.EmpaqueProductoIntermedios)
                        .ThenInclude(e => e.StockEmpaqueProductoIntermedios)
                            .ThenInclude(c => c.StockEmpaque)
                    .Include(p => p.InsumoProductoIntermedio)
                        .ThenInclude(i => i.StockInsumoProductoIntermedios)
                            .ThenInclude(c => c.StockInsumo)
                    .FirstOrDefaultAsync(p => p.Id == id)
                    ?? throw new NotFoundException("No existe este ProductoIntermedio con id " + id);

                // 2. REVERTIR stock de Empaques ya consumidos
                foreach (var empaqueProdInt in productoIntermedio.EmpaqueProductoIntermedios.ToList())
                {
                    foreach (var compraEmpaqueProdInt in empaqueProdInt.StockEmpaqueProductoIntermedios.ToList())
                    {
                        compraEmpaqueProdInt.StockEmpaque.StockDisponible += compraEmpaqueProdInt.Cantidad;
                        _context.StockEmpaqueProductoIntermedios.Remove(compraEmpaqueProdInt);
                    }
                    _context.EmpaqueProductoIntermedios.Remove(empaqueProdInt);
                }

                // 3. REVERTIR stock de Insumos ya consumidos
                foreach (var insumoProdInt in productoIntermedio.InsumoProductoIntermedio.ToList())
                {
                    foreach (var compraInsumoProdInt in insumoProdInt.StockInsumoProductoIntermedios.ToList())
                    {
                        compraInsumoProdInt.StockInsumo.StockDisponible += compraInsumoProdInt.Cantidad;
                        _context.StockInsumoProductoIntermedios.Remove(compraInsumoProdInt);
                    }
                    _context.InsumoProductoIntermedios.Remove(insumoProdInt);
                }

                // 4. Eliminar el ProductoIntermedio
                _context.ProductosIntermedios.Remove(productoIntermedio);

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                return productoIntermedio.Id;
            }
            catch (Exception ex) when (ex is NotFoundException || ex is BadRequestException)
            {
                try
                {
                    await transaction.RollbackAsync();
                }
                catch (Exception rollbackEx)
                {
                    Console.WriteLine($"Rollback falló: {rollbackEx}");
                }
                throw;
            }
        }

        public async Task<RegistroPIRes> ObtenerRegistro()
        {
            int currentValue = await _context.Database
    .SqlQuery<int>($"""
        SELECT last_value AS "Value"
        FROM base_y_insumo_sequence
    """)
    .SingleAsync();

            var hoy = DateTime.Today;

            var siguienteNumero = await _context.ProductosIntermedios
     .CountAsync(x => x.FechaCreacion.Date == hoy) + 1;


            string lote = $"PI-{hoy:yyyyMMdd}{siguienteNumero}";

            string registro = Alfanumerico.ConvertToBase36(currentValue + 1);

            RegistroPIRes response = new()
            {
                Lote = lote,
                NroReg = registro
            };
            return response;
        }


        public async Task<ObtenerProductoIntermedioReq?> ObtenerPI(int id)
        {
            return await _context.ProductosIntermedios
                .AsNoTracking()
                .Where(x => x.Id == id)
                .Select(x => new ObtenerProductoIntermedioReq
                {
                    Lote = x.Lote,
                    IdInsumo = x.IdInsumo,
                    LoteEstandar = x.LoteEstandar.Value,
                    PesoUnidad = x.PesoUnidad,
                    LoteEstTotal = x.LoteEstTotal,
                    TipoUso = x.TipoUso,
                    Um = x.Um,
                    FechaEmision = x.FechaEmision,
                    FechaVencimiento = x.FechaVencimiento,
                    IdElaborado = x.IdElaborado.Value,
                    IdAutorizado = x.IdAutorizado,
                    Procedimiento = x.Procedimiento,
                    Aspecto = x.Aspecto,
                    Color = x.Color,
                    Olor = x.Olor,
                    Ph = x.Ph.Value,

                    IdEmpaques = x.EmpaqueProductoIntermedios
                        .Select(e => e.IdEmpaque)
                        .ToList(),

                    Insumos = x.InsumoProductoIntermedio
                        .OrderBy(i => i.Variable)
                        .ThenBy(i => i.Id)
                        .Select(i => new InsumoProductoIntermedioRes
                        {
                            Id = i.Id,
                            IdInsumo = i.IdInsumo,
                            CodigoInsumo = UtilFamilia.CodigoInsumo(i.IdInsumo),
                            Descripcion = i.Insumo != null ? i.Insumo.Descripcion : null,
                            Porcentaje = i.Porcentaje,
                            Variable = i.Variable,
                            Lote = i.Lote,
                            Registro = i.Registro,
                            CantidadUnidad = i.CantidadUnidad,
                            FactorCorrecion = i.FactorCorrecion,
                            Dilucion = i.Dilucion,
                            UnidadMedida = i.UnidadMedida,
                            CantidadLote = i.CantidadLote,
                            Practica = i.Practica ?? i.CantidadLote,
                            Csp = i.Csp
                        })
                        .ToList()
                })
                .FirstOrDefaultAsync();
        }

    }
}


