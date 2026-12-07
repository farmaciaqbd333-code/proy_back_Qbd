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
            int nIns = 0, nEmp = 0, nProd = 0;

            if (insumos is null || insumos.Count > 0)
            {
                var lineas = await ctx.CompraInsumos
                    .Where(d => d.CostoUnitario > 0 && (insumos == null || insumos.Contains(d.IdInsumo)))
                    .Select(d => new { Id = d.IdInsumo, d.CostoUnitario, Um = (string?)d.Um, Moneda = (string?)d.Compra!.Moneda, TipoCambio = (decimal?)d.Compra.TipoCambio })
                    .ToListAsync();
                var promedios = lineas.GroupBy(l => l.Id).ToDictionary(g => g.Key,
                    g => Math.Round(g.Average(l => EnSoles(l.CostoUnitario, l.Moneda, l.TipoCambio) * FactorPorKg(l.Um)), 4));
                var ids = promedios.Keys.ToList();
                foreach (var ins in await ctx.Insumos.Where(i => ids.Contains(i.Id)).ToListAsync())
                    if (ins.Costo != promedios[ins.Id]) { ins.Costo = promedios[ins.Id]; nIns++; }
            }

            if (empaques is null || empaques.Count > 0)
            {
                var lineas = await ctx.CompraEmpaques
                    .Where(d => d.CostoUnitario > 0 && (empaques == null || empaques.Contains(d.IdEmpaque)))
                    .Select(d => new { Id = d.IdEmpaque, d.CostoUnitario, Moneda = (string?)d.Compra!.Moneda, TipoCambio = (decimal?)d.Compra.TipoCambio })
                    .ToListAsync();
                var promedios = lineas.GroupBy(l => l.Id).ToDictionary(g => g.Key,
                    g => Math.Round(g.Average(l => EnSoles(l.CostoUnitario, l.Moneda, l.TipoCambio)), 4));
                var ids = promedios.Keys.ToList();
                foreach (var emp in await ctx.Empaques.Where(e => ids.Contains(e.Id)).ToListAsync())
                    if (emp.Costo != promedios[emp.Id]) { emp.Costo = promedios[emp.Id]; nEmp++; }
            }

            if (productos is null || productos.Count > 0)
            {
                var lineas = await ctx.CompraProductos
                    .Where(d => d.CostoUnitario > 0 && (productos == null || productos.Contains(d.IdProducto)))
                    .Select(d => new { Id = d.IdProducto, d.CostoUnitario, Moneda = (string?)d.Compra!.Moneda, TipoCambio = (decimal?)d.Compra.TipoCambio })
                    .ToListAsync();
                var promedios = lineas.GroupBy(l => l.Id).ToDictionary(g => g.Key,
                    g => Math.Round(g.Average(l => EnSoles(l.CostoUnitario, l.Moneda, l.TipoCambio)), 4));
                var ids = promedios.Keys.ToList();
                foreach (var prod in await ctx.Productos.Where(p => ids.Contains(p.Id)).ToListAsync())
                    if (prod.Costo != promedios[prod.Id]) { prod.Costo = promedios[prod.Id]; nProd++; }
            }

            if (nIns + nEmp + nProd == 0) return new Resultado(0, 0, 0);

            try
            {
                await ctx.SaveChangesAsync();
                return new Resultado(nIns, nEmp, nProd);
            }
            catch (DbUpdateException)
            {
                // Algún costo no se pudo guardar (p. ej. no cabe en la columna): se guarda uno por uno
                // para actualizar el resto y decir cuáles fallaron.
                return await GuardarUnoPorUno(ctx);
            }
        }

        private static async Task<Resultado> GuardarUnoPorUno(ApiContext ctx)
        {
            var pendientes = ctx.ChangeTracker.Entries()
                .Where(e => e.State == EntityState.Modified)
                .Select(e => new { Entrada = e, Costo = e.Property("Costo").CurrentValue })
                .ToList();
            foreach (var p in pendientes) p.Entrada.State = EntityState.Unchanged;

            int nIns = 0, nEmp = 0, nProd = 0;
            var errores = new List<string>();
            foreach (var p in pendientes)
            {
                p.Entrada.Property("Costo").CurrentValue = p.Costo;
                p.Entrada.Property("Costo").IsModified = true;
                try
                {
                    await ctx.SaveChangesAsync();
                    switch (p.Entrada.Entity)
                    {
                        case Proy_back_QBD.Models.Insumo: nIns++; break;
                        case Proy_back_QBD.Models.Empaque: nEmp++; break;
                        default: nProd++; break;
                    }
                }
                catch (DbUpdateException ex)
                {
                    p.Entrada.State = EntityState.Unchanged;
                    var id = p.Entrada.Property("Id").CurrentValue;
                    var nombre = p.Entrada.Entity.GetType().Name;
                    errores.Add($"{nombre} {id}: costo {p.Costo} — {(ex.InnerException ?? ex).Message}");
                }
            }
            return new Resultado(nIns, nEmp, nProd, errores);
        }

        private static decimal EnSoles(decimal costo, string? moneda, decimal? tipoCambio)
        {
            var m = (moneda ?? "").Trim().ToUpperInvariant();
            bool dolares = m == "USD" || m == "$" || m.StartsWith("DOLAR") || m.StartsWith("DÓLAR");
            return dolares && tipoCambio > 0 ? costo * tipoCambio.Value : costo;
        }

        private static decimal FactorPorKg(string? um) => (um ?? "").Trim().ToUpperInvariant() switch
        {
            "G" or "GR" or "GRS" or "GRAMO" or "GRAMOS" or "ML" or "MILILITRO" or "MILILITROS" => 1000m,
            "MG" => 1_000_000m,
            _ => 1m,
        };
    }
}
