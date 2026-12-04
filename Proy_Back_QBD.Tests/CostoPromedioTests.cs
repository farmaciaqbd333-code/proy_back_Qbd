using Microsoft.EntityFrameworkCore;
using proy_back_Qbd.Models;
using proy_back_Qbd.Services;
using Proy_back_QBD.Data;
using Proy_back_QBD.Models;
using Xunit;

namespace Proy_Back_QBD.Tests;

/// <summary>El costo del maestro es el promedio de los costos unitarios de sus compras.</summary>
public class CostoPromedioTests
{
    private static ApiContext Ctx() =>
        new(new DbContextOptionsBuilder<ApiContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static Compra Oc(int id, string moneda = "PEN", decimal tc = 1m) => new()
    {
        Id = id, Moneda = moneda, TipoCambio = tc, FechaCotizacion = DateTime.Today, Modalidad = "CONTADO",
        Observaciones = "", IdSede = 1, EstadoCompra = "LABORATORIO", IdCreador = 1, Igv = true, Familia = "MP",
    };

    private static CompraInsumos Ci(int compra, int insumo, decimal cu, string um = "KG") => new()
    {
        IdCompra = compra, IdInsumo = insumo, CantidadSolicitada = 1, CostoUnitario = cu, Um = um, IdCreador = 1,
    };

    [Fact]
    public async Task Empaque_PromedioDeSusCompras()
    {
        var ctx = Ctx();
        ctx.Compras.AddRange(Oc(1), Oc(2));
        ctx.Empaques.Add(new Empaque { Id = 1, Descripcion = "T30 TUBO", Costo = 9m });
        ctx.CompraEmpaques.AddRange(
            new CompraEmpaque { IdCompra = 1, IdEmpaque = 1, CostoUnitario = 1.69492m, IdCreador = 1 },
            new CompraEmpaque { IdCompra = 2, IdEmpaque = 1, CostoUnitario = 2.30508m, IdCreador = 1 });
        await ctx.SaveChangesAsync();

        var r = await CostoPromedio.RecalcularTodos(ctx);

        Assert.Equal(1, r.Empaques);
        Assert.Equal(2m, (await ctx.Empaques.FindAsync(1))!.Costo);
    }

    [Fact]
    public async Task Insumo_DolaresATipoDeCambio_YGramosAKilo()
    {
        var ctx = Ctx();
        ctx.Compras.AddRange(Oc(1), Oc(2, "USD", 3.5m), Oc(3));
        ctx.Insumos.Add(new Insumo { Id = 1, Descripcion = "UREA", UnidadMedida = "G", FactorCorreccion = "1", Costo = 44m });
        ctx.CompraInsumos.AddRange(
            Ci(1, 1, 40m),            // S/ 40 el KG
            Ci(2, 1, 20m),            // USD 20 x 3.5 = S/ 70 el KG
            Ci(3, 1, 0.1m, "G"));     // S/ 0.10 el G = S/ 100 el KG
        await ctx.SaveChangesAsync();

        await CostoPromedio.RecalcularTodos(ctx);

        Assert.Equal(70m, (await ctx.Insumos.FindAsync(1))!.Costo);
    }

    [Fact]
    public async Task SinComprasOCostoCero_ConservaElCosto()
    {
        var ctx = Ctx();
        ctx.Compras.Add(Oc(1));
        ctx.Productos.AddRange(new Producto { Id = 1, Descripcion = "PT A", Costo = 15m }, new Producto { Id = 2, Descripcion = "PT B", Costo = 8m });
        ctx.CompraProductos.AddRange(
            new CompraProducto { IdCompra = 1, IdProducto = 2, CostoUnitario = 0m, IdCreador = 1 },
            new CompraProducto { IdCompra = 1, IdProducto = 2, CostoUnitario = 10m, IdCreador = 1 });
        await ctx.SaveChangesAsync();

        await CostoPromedio.RecalcularTodos(ctx);

        Assert.Equal(15m, (await ctx.Productos.FindAsync(1))!.Costo);
        Assert.Equal(10m, (await ctx.Productos.FindAsync(2))!.Costo);
    }

    [Fact]
    public async Task SoloRecalculaLosMaestrosDeLaCompra()
    {
        var ctx = Ctx();
        ctx.Compras.AddRange(Oc(1), Oc(2));
        ctx.Insumos.AddRange(
            new Insumo { Id = 1, Descripcion = "A", UnidadMedida = "G", FactorCorreccion = "1", Costo = 1m },
            new Insumo { Id = 2, Descripcion = "B", UnidadMedida = "G", FactorCorreccion = "1", Costo = 1m });
        ctx.CompraInsumos.AddRange(Ci(1, 1, 50m), Ci(2, 2, 80m));
        await ctx.SaveChangesAsync();

        await CostoPromedio.Recalcular(ctx, await CostoPromedio.ItemsDeCompra(ctx, 1));

        Assert.Equal(50m, (await ctx.Insumos.FindAsync(1))!.Costo);
        Assert.Equal(1m, (await ctx.Insumos.FindAsync(2))!.Costo);
    }
}
