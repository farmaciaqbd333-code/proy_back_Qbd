using Microsoft.EntityFrameworkCore;
using Proy_back_QBD.Data;

namespace proy_back_Qbd.Services
{
    /// <summary>
    /// El costo de un maestro (MP/PI en insumos, ME en empaques, PT en productos) es el promedio
    /// de los costos unitarios de sus compras (detalle de las órdenes de compra).
    /// - Las compras en dólares se pasan a soles con el tipo de cambio de la orden.
    /// - En MP el costo va por KG (o L): una compra en G/ML se multiplica por 1000 y en MG por 1 000 000.
    /// - Las líneas con costo unitario 0 no cuentan. Un maestro sin compras conserva su costo.
    /// </summary>
    public static class CostoPromedio
    {
        public record Resultado(int Insumos, int Empaques, int Productos, List<string>? Errores = null);

        public record ItemsCompra(List<int> Insumos, List<int> Empaques, List<int> Productos)
        {
            public ItemsCompra Unir(ItemsCompra o) => new(
                Insumos.Union(o.Insumos).ToList(), Empaques.Union(o.Empaques).ToList(), Productos.Union(o.Productos).ToList());
        }

        /// <summary>Maestros que aparecen en el detalle de una orden de compra.</summary>
        public static async Task<ItemsCompra> ItemsDeCompra(ApiContext ctx, int idCompra) => new(
            await ctx.CompraInsumos.Where(d => d.IdCompra == idCompra).Select(d => d.IdInsumo).Distinct().ToListAsync(),
            await ctx.CompraEmpaques.Where(d => d.IdCompra == idCompra).Select(d => d.IdEmpaque).Distinct().ToListAsync(),
            await ctx.CompraProductos.Where(d => d.IdCompra == idCompra).Select(d => d.IdProducto).Distinct().ToListAsync());

        /// <summary>Recalcula el costo de los maestros indicados.</summary>
        public static Task<Resultado> Recalcular(ApiContext ctx, ItemsCompra items) =>
            Recalcular(ctx, items.Insumos, items.Empaques, items.Productos);

        /// <summary>Recalcula el costo de todos los maestros que tienen compras.</summary>
        public static Task<Resultado> RecalcularTodos(ApiContext ctx) => Recalcular(ctx, null, null, null);

        /// <summary>
        /// Recalcula y guarda el costo promedio. Una lista null significa "todos"; una lista vacía, "ninguno".
        /// </summary>
        public static async Task<Resultado> Recalcular(ApiContext ctx, ICollection<int>? insumos, ICollection<int>? empaques, ICollection<int>? productos)
        {
            var errores = new List<string>();
            int nIns = 0, nEmp = 0, nProd = 0;

            // Dentro de una transacción (crear/editar orden) un UPDATE fallido la invalida: ahí se propaga el error.
            bool enTransaccion = ctx.Database.CurrentTransaction != null;
            // Proveedores no relacionales (pruebas en memoria) no admiten ExecuteUpdate.
            bool relacional = ctx.Database.IsRelational();

            if (insumos is null || insumos.Count > 0)
            {
                var lineas = await ctx.CompraInsumos.AsNoTracking()
                    .Where(d => d.CostoUnitario > 0 && (insumos == null || insumos.Contains(d.IdInsumo)))
                    .Select(d => new { Id = d.IdInsumo, d.CostoUnitario, Um = (string?)d.Um, Moneda = (string?)d.Compra!.Moneda, TipoCambio = (decimal?)d.Compra.TipoCambio })
                    .ToListAsync();
                var promedios = lineas.GroupBy(l => l.Id).ToDictionary(g => g.Key,
                    g => Math.Round(g.Average(l => EnSoles(l.CostoUnitario, l.Moneda, l.TipoCambio) * FactorPorKg(l.Um)), 4));
                var ids = promedios.Keys.ToList();
                var actuales = await ctx.Insumos.AsNoTracking().Where(i => ids.Contains(i.Id))
                    .Select(i => new { i.Id, i.Costo }).ToListAsync();
                foreach (var a in actuales.Where(a => a.Costo != promedios[a.Id]))
                {
                    decimal? nuevo = promedios[a.Id];
                    if (await Actualizar(() => relacional
                            ? ctx.Insumos.Where(i => i.Id == a.Id).ExecuteUpdateAsync(s => s.SetProperty(i => i.Costo, nuevo))
                            : GuardarRastreado(ctx, ctx.Insumos, a.Id, x => x.Costo = nuevo), "MP", a.Id, nuevo, errores, enTransaccion)) nIns++;
                }
            }

            if (empaques is null || empaques.Count > 0)
            {
                var lineas = await ctx.CompraEmpaques.AsNoTracking()
                    .Where(d => d.CostoUnitario > 0 && (empaques == null || empaques.Contains(d.IdEmpaque)))
                    .Select(d => new { Id = d.IdEmpaque, d.CostoUnitario, Moneda = (string?)d.Compra!.Moneda, TipoCambio = (decimal?)d.Compra.TipoCambio })
                    .ToListAsync();
                var promedios = lineas.GroupBy(l => l.Id).ToDictionary(g => g.Key,
                    g => Math.Round(g.Average(l => EnSoles(l.CostoUnitario, l.Moneda, l.TipoCambio)), 4));
                var ids = promedios.Keys.ToList();
                var actuales = await ctx.Empaques.AsNoTracking().Where(e => ids.Contains(e.Id))
                    .Select(e => new { e.Id, e.Costo }).ToListAsync();
                foreach (var a in actuales.Where(a => a.Costo != promedios[a.Id]))
                {
                    decimal? nuevo = promedios[a.Id];
                    if (await Actualizar(() => relacional
                            ? ctx.Empaques.Where(e => e.Id == a.Id).ExecuteUpdateAsync(s => s.SetProperty(e => e.Costo, nuevo))
                            : GuardarRastreado(ctx, ctx.Empaques, a.Id, x => x.Costo = nuevo), "ME", a.Id, nuevo, errores, enTransaccion)) nEmp++;
                }
            }

            if (productos is null || productos.Count > 0)
            {
                var lineas = await ctx.CompraProductos.AsNoTracking()
                    .Where(d => d.CostoUnitario > 0 && (productos == null || productos.Contains(d.IdProducto)))
                    .Select(d => new { Id = d.IdProducto, d.CostoUnitario, Moneda = (string?)d.Compra!.Moneda, TipoCambio = (decimal?)d.Compra.TipoCambio })
                    .ToListAsync();
                var promedios = lineas.GroupBy(l => l.Id).ToDictionary(g => g.Key,
                    g => Math.Round(g.Average(l => EnSoles(l.CostoUnitario, l.Moneda, l.TipoCambio)), 4));
                var ids = promedios.Keys.ToList();
                var actuales = await ctx.Productos.AsNoTracking().Where(p => ids.Contains(p.Id))
                    .Select(p => new { p.Id, p.Costo }).ToListAsync();
                foreach (var a in actuales.Where(a => a.Costo != promedios[a.Id]))
                {
                    decimal? nuevo = promedios[a.Id];
                    if (await Actualizar(() => relacional
                            ? ctx.Productos.Where(p => p.Id == a.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.Costo, nuevo))
                            : GuardarRastreado(ctx, ctx.Productos, a.Id, x => x.Costo = nuevo), "PT", a.Id, nuevo, errores, enTransaccion)) nProd++;
                }
            }

            return new Resultado(nIns, nEmp, nProd, errores);
        }

        private static async Task<int> GuardarRastreado<T>(ApiContext ctx, DbSet<T> set, int id, Action<T> cambio) where T : class
        {
            var entidad = await set.FindAsync(id);
            if (entidad == null) return 0;
            cambio(entidad);
            return await ctx.SaveChangesAsync();
        }

        /// <summary>Ejecuta un UPDATE; si falla (p. ej. el costo no cabe en la columna) lo anota y sigue.</summary>
        private static async Task<bool> Actualizar(Func<Task<int>> update, string familia, int id, decimal? costo, List<string> errores, bool propagar)
        {
            try
            {
                return await update() > 0;
            }
            catch (Exception ex)
            {
                if (propagar) throw;
                errores.Add($"{familia} {id}: costo {costo} — {(ex.InnerException ?? ex).Message}");
                return false;
            }
        }

        internal static decimal EnSoles(decimal costo, string? moneda, decimal? tipoCambio)
        {
            var m = (moneda ?? "").Trim().ToUpperInvariant();
            bool dolares = m == "USD" || m == "$" || m.StartsWith("DOLAR") || m.StartsWith("DÓLAR");
            return dolares && tipoCambio > 0 ? costo * tipoCambio.Value : costo;
        }

        internal static decimal FactorPorKg(string? um) => (um ?? "").Trim().ToUpperInvariant() switch
        {
            "G" or "GR" or "GRS" or "GRAMO" or "GRAMOS" or "ML" or "MILILITRO" or "MILILITROS" => 1000m,
            "MG" => 1_000_000m,
            _ => 1m,
        };
    }
}
