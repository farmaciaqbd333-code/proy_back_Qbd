using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using proy_back_Qbd.Models;
using proy_back_Qbd.Services.Kardex;
using proy_back_Qbd.Services.Kardex.Stock;
using Proy_back_QBD.Data;
using Proy_back_QBD.Models;
using Xunit;

namespace Proy_Back_QBD.Tests;

/// <summary>
/// La lista de stock MP debe mostrar los mismos ingresos y stock que el kardex de detalle, también para insumos cuya
/// clasificación no es "MP" ni nula (el alta del maestro guardaba "FORMULA"). Caso real: 441 SAW PALMETTO, compra
/// OC503 de 250 G en CENTRAL (sede 15): el kardex mostraba 250 G y la lista 0.
/// </summary>
public class StockMpListaVsKardexTests
{
    private const int Central = 15;

    private static ApiContext Contexto() => new(new DbContextOptionsBuilder<ApiContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static Insumo NuevoInsumo(int id, string descripcion, string? clasificacion, string? tipo = null) => new()
    {
        Id = id,
        Descripcion = descripcion,
        UnidadMedida = "G",
        FactorCorreccion = "1",
        Clasificacion = clasificacion,
        Tipo = tipo
    };

    private static void Comprar(ApiContext ctx, int idCompra, int idCompraInsumo, int idInsumo, decimal gramos)
    {
        ctx.Compras.Add(new Compra
        {
            Id = idCompra, IdProveedor = 1, Moneda = "PEN", TipoCambio = 1, FechaCotizacion = new DateTime(2026, 12, 3),
            Modalidad = "CONTADO", Observaciones = "", IdSede = Central, EstadoCompra = "RECIBIDO", IdCreador = 1,
            Igv = true, Familia = "MP", NumeroComprobante = "F001-11606", FechaCreacion = new DateTime(2026, 12, 3, 11, 36, 0)
        });
        ctx.CompraInsumos.Add(new CompraInsumos
        {
            Id = idCompraInsumo, IdCompra = idCompra, IdInsumo = idInsumo, CantidadSolicitada = gramos, CantidadRecibida = gramos,
            Um = "G", Lote = "20250912", IdCreador = 1, FechaCreacion = new DateTime(2026, 12, 3, 11, 36, 0),
            FechaVencimiento = new DateTime(2028, 9, 11)
        });
    }

    [Theory]
    [InlineData("FORMULA")]
    [InlineData("MP")]
    [InlineData(null)]
    [InlineData("")]
    public async Task ListaMp_IncluyeIngresoDeCompra_IgualQueElKardex(string? clasificacion)
    {
        using var ctx = Contexto();
        ctx.Insumos.Add(NuevoInsumo(441, "SAW PALMETTO", clasificacion));
        Comprar(ctx, 503, 478038, 441, 250m);
        await ctx.SaveChangesAsync();

        var lista = await new MateriaPrimaStockStrategy(ctx, NullLogger<MateriaPrimaStockStrategy>.Instance).ObtenerStock(Central);
        var fila = Assert.Single(lista, f => f.Codigo == "441");

        var detalle = await new KardexDetalleService(ctx, null!, NullLogger<KardexDetalleService>.Instance)
            .ObtenerDetalleInsumo(441, Central);
        var lote = Assert.Single(detalle);

        Assert.Equal(250m, lote.CantidadIngresada);
        Assert.Equal(250m, lote.Saldo);
        Assert.Equal(lote.CantidadIngresada, fila.Entradas);
        Assert.Equal(lote.Saldo, fila.Stock);
        Assert.Equal(0m, fila.Salidas);
        Assert.Equal(0m, fila.Ajustes);
        Assert.Equal(0m, fila.Baja);
    }

    [Fact]
    public async Task ListaMp_NoIncluyeProductosIntermedios()
    {
        using var ctx = Contexto();
        ctx.Insumos.AddRange(
            NuevoInsumo(441, "SAW PALMETTO", "FORMULA"),
            NuevoInsumo(500, "B- GEL BASE", "PI"),
            NuevoInsumo(501, "B- SYNDET", "FORMULA", tipo: "PI-F%"));
        await ctx.SaveChangesAsync();

        var lista = await new MateriaPrimaStockStrategy(ctx, NullLogger<MateriaPrimaStockStrategy>.Instance).ObtenerStock(Central);

        Assert.Equal(new[] { "441" }, lista.Select(f => f.Codigo).ToArray());
    }
}
