using Microsoft.EntityFrameworkCore;
using proy_back_Qbd.Exceptions;
using Proy_back_QBD.Data;

namespace proy_back_Qbd.Services
{
    /// <summary>
    /// Explica de dónde sale el costo de un maestro: las líneas de compra que entran en el promedio,
    /// cada una pasada a soles (y en MP a costo por KG/L), con las mismas reglas de <see cref="CostoPromedio"/>.
    /// </summary>
    public static class CostoDetalle
    {
        public record Linea(
            int IdCompra, DateTime? Fecha, string Proveedor, string Comprobante, string Estado,
            decimal Cantidad, string Um, decimal CostoUnitario, string Moneda, decimal TipoCambio,
            decimal CostoSoles, decimal Factor, decimal CostoNormalizado, bool Cuenta, string? Motivo);

        public record Resultado(
            string Familia, int Id, string Descripcion, decimal? CostoGuardado, decimal? Promedio,
            string UnidadCosto, int LineasQueCuentan, List<Linea> Lineas);

        private record Fila(int IdCompra, DateTime? Fecha, string? Proveedor, string? Serie, string? Numero, string? Estado,
            decimal Cantidad, string? Um, decimal CostoUnitario, string? Moneda, decimal? TipoCambio);

        public static async Task<Resultado> Obtener(ApiContext ctx, string familia, int id)
        {
            var fam = (familia ?? "").Trim().ToUpperInvariant();
            List<Fila> filas;
            string descripcion;
            decimal? costoGuardado;
            bool porKg = false;

            switch (fam)
            {
                case "MP":
                case "PI":
                    var ins = await ctx.Insumos.AsNoTracking().Where(i => i.Id == id)
                        .Select(i => new { Descripcion = (string?)i.Descripcion, i.Costo }).FirstOrDefaultAsync()
                        ?? throw new NotFoundException($"No existe el maestro {id}.");
                    descripcion = ins.Descripcion ?? ""; costoGuardado = ins.Costo; porKg = true;
                    filas = await ctx.CompraInsumos.AsNoTracking().Where(d => d.IdInsumo == id)
                        .Select(d => new Fila(d.IdCompra, d.Compra!.FechaFactura ?? d.Compra.FechaCotizacion,
                            d.Compra.Proveedor != null ? d.Compra.Proveedor.Datos : null,
                            d.Compra.SerieComprobante, d.Compra.NumeroComprobante, (string?)d.Compra.EstadoCompra,
                            d.CantidadSolicitada, (string?)d.Um, d.CostoUnitario, (string?)d.Compra.Moneda, (decimal?)d.Compra.TipoCambio))
                        .ToListAsync();
                    break;
                case "ME":
                    var emp = await ctx.Empaques.AsNoTracking().Where(e => e.Id == id)
                        .Select(e => new { e.Descripcion, e.Costo }).FirstOrDefaultAsync()
                        ?? throw new NotFoundException($"No existe el maestro {id}.");
                    descripcion = emp.Descripcion ?? ""; costoGuardado = emp.Costo;
                    filas = await ctx.CompraEmpaques.AsNoTracking().Where(d => d.IdEmpaque == id)
                        .Select(d => new Fila(d.IdCompra, d.Compra!.FechaFactura ?? d.Compra.FechaCotizacion,
                            d.Compra.Proveedor != null ? d.Compra.Proveedor.Datos : null,
                            d.Compra.SerieComprobante, d.Compra.NumeroComprobante, (string?)d.Compra.EstadoCompra,
                            d.CantidadSolicitada, d.Um, d.CostoUnitario, (string?)d.Compra.Moneda, (decimal?)d.Compra.TipoCambio))
                        .ToListAsync();
                    break;
                case "PT":
                    var prod = await ctx.Productos.AsNoTracking().Where(p => p.Id == id)
                        .Select(p => new { p.Descripcion, p.Costo }).FirstOrDefaultAsync()
                        ?? throw new NotFoundException($"No existe el maestro {id}.");
                    descripcion = prod.Descripcion ?? ""; costoGuardado = prod.Costo;
                    filas = await ctx.CompraProductos.AsNoTracking().Where(d => d.IdProducto == id)
                        .Select(d => new Fila(d.IdCompra, d.Compra!.FechaFactura ?? d.Compra.FechaCotizacion,
                            d.Compra.Proveedor != null ? d.Compra.Proveedor.Datos : null,
                            d.Compra.SerieComprobante, d.Compra.NumeroComprobante, (string?)d.Compra.EstadoCompra,
                            d.CantidadSolicitada, d.Um, d.CostoUnitario, (string?)d.Compra.Moneda, (decimal?)d.Compra.TipoCambio))
                        .ToListAsync();
                    break;
                default:
                    throw new BadRequestException("La familia debe ser MP, PI, ME o PT.");
            }

            var lineas = filas
                .OrderByDescending(f => f.Fecha)
                .Select(f =>
                {
                    decimal soles = CostoPromedio.EnSoles(f.CostoUnitario, f.Moneda, f.TipoCambio);
                    decimal factor = porKg ? CostoPromedio.FactorPorKg(f.Um) : 1m;
                    bool cuenta = f.CostoUnitario > 0;
                    string comprobante = string.Join("-", new[] { f.Serie, f.Numero }.Where(s => !string.IsNullOrWhiteSpace(s)));
                    return new Linea(f.IdCompra, f.Fecha, f.Proveedor ?? "", comprobante, f.Estado ?? "",
                        f.Cantidad, f.Um ?? "", f.CostoUnitario, f.Moneda ?? "", f.TipoCambio ?? 0m,
                        Math.Round(soles, 4), factor, Math.Round(soles * factor, 4), cuenta,
                        cuenta ? null : "Costo unitario 0: no entra en el promedio");
                })
                .ToList();

            var queCuentan = lineas.Where(l => l.Cuenta).ToList();
            decimal? promedio = queCuentan.Count > 0 ? Math.Round(queCuentan.Average(l => l.CostoNormalizado), 4) : null;

            return new Resultado(fam, id, descripcion, costoGuardado, promedio,
                porKg ? "KG / L" : "unidad de compra", queCuentan.Count, lineas);
        }
    }
}
