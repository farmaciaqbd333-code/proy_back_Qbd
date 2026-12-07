using Microsoft.EntityFrameworkCore;
using proy_back_Qbd.Models;
using proy_back_Qbd.Services;
using Proy_back_QBD.Data;
using Proy_back_QBD.Models;
using Xunit;

namespace Proy_Back_QBD.Tests;

/// <summary>El detalle del costo muestra las compras del promedio con la misma conversión que el recálculo.</summary>
public class CostoDetalleTests
{
    private static ApiContext Ctx() =>
        new(new DbContextOptionsBuilder<ApiContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static Compra Oc(int id, string moneda = "PEN", decimal tc = 1m) => new()
    {
        Id = id, Moneda = moneda, TipoCambio = tc, FechaCotizacion = DateTime.Today.AddDays(-id), Modalidad = "CONTADO",
        Observaciones = "", IdSede = 1, EstadoCompra = "LABORATORIO", IdCreador = 1, Igv = true, Familia = "MP",
    };

    [Fact]
    public async Task Insumo_DetalleCoincideConElPromedio()
    {
        var ctx = Ctx();
        ctx.Compras.AddRange(Oc(1), Oc(2, "USD", 3.5m), Oc(3), Oc(4));
        ctx.Insumos.Add(new Insumo { Id = 1, Descripcion = "UREA", UnidadMedida = "G", FactorCorreccion = "1", Costo = 44m });
        ctx.CompraInsumos.AddRange(
            new CompraInsumos { IdCompra = 1, IdInsumo = 1, CantidadSolicitada = 1, CostoUnitario = 40m, Um = "KG", IdCreador = 1 },
            new CompraInsumos { IdCompra = 2, IdInsumo = 1, CantidadSolicitada = 1, CostoUnitario = 20m, Um = "KG", IdCreador = 1 },
            new CompraInsumos { IdCompra = 3, IdInsumo = 1, CantidadSolicitada = 500, CostoUnitario = 0.1m, Um = "G", IdCreador = 1 },
            new CompraInsumos { IdCompra = 4, IdInsumo = 1, CantidadSolicitada = 1, CostoUnitario = 0m, Um = "KG", IdCreador = 1 });
        await ctx.SaveChangesAsync();

        var d = await CostoDetalle.Obtener(ctx, "MP", 1);

        Assert.Equal(4, d.Lineas.Count);
        Assert.Equal(3, d.LineasQueCuentan);
        Assert.Equal(70m, d.Promedio);           // (40 + 70 + 100) / 3
        Assert.Equal(44m, d.CostoGuardado);
        var usd = d.Lineas.Single(l => l.IdCompra == 2);
        Assert.Equal(70m, usd.CostoSoles);
        var gramos = d.Lineas.Single(l => l.IdCompra == 3);
        Assert.Equal(1000m, gramos.Factor);
        Assert.Equal(100m, gramos.CostoNormalizado);
        Assert.False(d.Lineas.Single(l => l.IdCompra == 4).Cuenta);
    }
}
