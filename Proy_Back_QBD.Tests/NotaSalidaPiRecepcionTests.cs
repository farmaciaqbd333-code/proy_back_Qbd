using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using proy_back_Qbd.Models;
using proy_back_Qbd.Models.ProductoIntermedio;
using proy_back_Qbd.Services.Kardex.Stock;
using Proy_back_QBD.Data;
using Proy_back_QBD.Models;
using Proy_back_QBD.Services.NotaSalidaService;
using Xunit;

namespace Proy_Back_QBD.Tests;

/// <summary>
/// Nota de salida de PI de Central (15) a otra sede (Puno, 3): caso de "B- 1 CREMA I", registro elaborado en Central
/// y recibido en Puno por varias notas.
/// </summary>
public class NotaSalidaPiRecepcionTests
{
    private const int Central = 15;
    private const int Puno = 3;

    private static ApiContext Memoria() => new(new DbContextOptionsBuilder<ApiContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static async Task<ApiContext> PiRecibidoPorTresNotas()
    {
        var ctx = Memoria();
        // Sedes y creador: la lista de notas los une (relaciones requeridas)
        ctx.Sedes.Add(new Sede { Id = Central, Nombre = "CENTRAL" });
        ctx.Sedes.Add(new Sede { Id = Puno, Nombre = "PUNO" });
        ctx.Usuarios.Add(new Usuario { Id = 1, Contrasena = "x" });
        ctx.Insumos.Add(new Insumo { Id = 200, Descripcion = "B- 1 CREMA I", UnidadMedida = "G", FactorCorreccion = "1", Clasificacion = "PI", Tipo = "PI-F%" });
        ctx.ProductosIntermedios.Add(new ProductoIntermedio
        {
            Id = 900, Lote = "PI-26081401", IdInsumo = 200, LoteEstandar = 10000, LoteEstTotal = 10000, Um = "G", IdSede = Central, IdCreador = 1,
            FechaCreacion = new DateTime(2026, 8, 14), FechaVencimiento = DateTime.UtcNow.AddYears(1)
        });
        int id = 1;
        foreach (var (cant, fecha) in new[] { (500m, new DateTime(2026, 8, 23)), (2000m, new DateTime(2026, 11, 19)), (2000m, new DateTime(2026, 11, 20)) })
        {
            ctx.NotaSalidas.Add(new NotaSalida
            {
                Id = id, IdSedeOrigen = Central, IdSedeDestino = Puno, Estado = "RECIBIDO", IdCreador = 1,
                FechaSalida = fecha, FechaCreacion = fecha, FechaRecepcion = fecha.AddHours(2)
            });
            ctx.NotaSalidaInsumos.Add(new NotaSalidaInsumo
            {
                Id = id, IdNotaSalida = id, IdProductoIntermedio = 900, Lote = "PI-26081401", Cantidad = cant, CantidadRecibida = cant, Um = "G", IdCreador = 1
            });
            ctx.StockInsumos.Add(new StockInsumo { Id = id, IdSede = Puno, Tipo = "PI", StockDisponible = cant, UnidadMedida = "G", IdNotaSalidaInsumo = id });
            id++;
        }
        await ctx.SaveChangesAsync();
        return ctx;
    }

    [Fact]
    public async Task RecepcionNs_NotaDePi_SeListaComoPI()
    {
        using var ctx = await PiRecibidoPorTresNotas();
        var ns = new NotaSalidaService(ctx, NullLogger<NotaSalidaService>.Instance);

        var lista = await ns.ObtenerLista(Puno);

        Assert.Equal(3, lista.Count);
        Assert.All(lista, n => Assert.Equal("PI", n.Familia)); // antes "MP"
        Assert.All(lista, n => Assert.Equal("RECIBIDO", n.Estado));
        Assert.Equal("PI", (await ns.ObtenerPorId(1))!.Familia);
        Assert.Equal(3, (await ns.ObtenerListaPorSedeOrigen(Central)).Count);
    }

    [Theory]
    [InlineData(true, false, false, false, false, "MP")]
    [InlineData(false, true, false, false, false, "PI")]
    [InlineData(true, true, false, false, false, "MP, PI")]
    [InlineData(true, false, true, false, false, "MP, ME")]
    [InlineData(false, false, false, true, false, "PT")]
    [InlineData(false, false, false, false, true, "ECO")]
    [InlineData(false, false, false, false, false, "MP")]
    public void FamiliaNota_SegunLineas(bool mp, bool pi, bool me, bool pt, bool eco, string esperado)
        => Assert.Equal(esperado, NotaSalidaService.FamiliaNota(mp, pi, me, pt, eco));

    [Fact]
    public async Task StockPi_SedeDestino_SumaLoRecibido()
    {
        using var ctx = await PiRecibidoPorTresNotas();

        var lista = await new ProductoIntermedioStockStrategy(ctx, NullLogger<ProductoIntermedioStockStrategy>.Instance).ObtenerStock(Puno);

        var fila = Assert.Single(lista);
        Assert.Equal(4500m, fila.Entradas);
        Assert.Equal(4500m, fila.Stock);
    }

    /// <summary>
    /// Caso NT446: "B- SYNDET GEL LIMPIADOR FACIAL" (PI-QbD-0109) tiene Tipo "PI-F%" pero su clasificación no es "PI".
    /// El maestro de PI lo deja elaborar y enviar, pero Stock PI solo miraba Clasificacion == "PI": en Puno no aparecía
    /// y lo recibido no sumaba en ningún lado.
    /// </summary>
    [Fact]
    public async Task StockPi_PiConTipoPiPeroClasificacionMp_ApareceYSumaEnDestino()
    {
        using var ctx = await PiRecibidoPorTresNotas();
        ctx.Insumos.Add(new Insumo { Id = 109, Descripcion = "B- SYNDET GEL LIMPIADOR FACIAL", UnidadMedida = "G", FactorCorreccion = "1", Clasificacion = "MP", Tipo = "PI-F%" });
        ctx.ProductosIntermedios.Add(new ProductoIntermedio
        {
            Id = 950, Lote = "PI-26112801", IdInsumo = 109, LoteEstandar = 100, LoteEstTotal = 100, Um = "G", IdSede = Central, IdCreador = 1,
            FechaCreacion = new DateTime(2026, 11, 28), FechaVencimiento = DateTime.UtcNow.AddYears(1)
        });
        ctx.NotaSalidas.Add(new NotaSalida
        {
            Id = 446, IdSedeOrigen = Central, IdSedeDestino = Puno, Estado = "RECIBIDO", IdCreador = 1,
            FechaSalida = new DateTime(2026, 11, 30), FechaCreacion = new DateTime(2026, 11, 30), FechaRecepcion = new DateTime(2026, 11, 30, 15, 0, 0)
        });
        ctx.NotaSalidaInsumos.Add(new NotaSalidaInsumo
        {
            Id = 446, IdNotaSalida = 446, IdProductoIntermedio = 950, Lote = "PI-26112801", Cantidad = 10, CantidadRecibida = 10, Um = "G", IdCreador = 1
        });
        await ctx.SaveChangesAsync();

        var stockPi = await new ProductoIntermedioStockStrategy(ctx, NullLogger<ProductoIntermedioStockStrategy>.Instance).ObtenerStock(Puno);
        var fila = Assert.Single(stockPi, f => f.Descripcion == "B- SYNDET GEL LIMPIADOR FACIAL");
        Assert.Equal(10m, fila.Stock);

        var stockMp = await new MateriaPrimaStockStrategy(ctx, NullLogger<MateriaPrimaStockStrategy>.Instance).ObtenerStock(Puno);
        Assert.DoesNotContain(stockMp, f => f.Descripcion == "B- SYNDET GEL LIMPIADOR FACIAL");
    }

    /// <summary>
    /// Caso real Puno (PIA650, ácido salicílico): conteo en 0 a las 09:46 y luego NT441 (11:05) y NT446 (12:29).
    /// Las fechas de la BD llegan en hora local; la del ajuste se pasaba a UTC (+5 h = 14:46) y el conteo
    /// anulaba también lo recibido después. Lo recibido después del conteo debe quedar.
    /// </summary>
    [Fact]
    public async Task Conteo_NoAnulaLoRecibidoDespues_MismoDia()
    {
        using var ctx = await PiRecibidoPorTresNotas(); // 4,500 g recibidos hasta el 20/11
        var dia = new DateTime(2026, 11, 30);
        ctx.StockInsumos.Add(new StockInsumo { Id = 50, IdProductoIntermedio = 900, IdSede = Puno, Tipo = "PI", StockDisponible = 0, UnidadMedida = "G" });
        var horaConteo = dia.AddHours(9).AddMinutes(46); // hora local, como la registra el usuario
        ctx.AjusteInsumos.Add(new AjusteInsumo
        {
            Id = 50, IdStockInsumo = 50, StockAnterior = 4500, StockNuevo = 0, Ajuste = -4500, IdCreador = 1,
            FechaCreacion = new DateTimeOffset(horaConteo, TimeZoneInfo.Local.GetUtcOffset(horaConteo)), Observacion = "conteo"
        });
        foreach (var (idNs, cant, hora) in new[] { (441, 100m, dia.AddHours(11).AddMinutes(5)), (446, 1m, dia.AddHours(12).AddMinutes(29)) })
        {
            ctx.NotaSalidas.Add(new NotaSalida
            {
                Id = idNs, IdSedeOrigen = Central, IdSedeDestino = Puno, Estado = "RECIBIDO", IdCreador = 1,
                FechaSalida = dia, FechaCreacion = hora, FechaRecepcion = hora
            });
            ctx.NotaSalidaInsumos.Add(new NotaSalidaInsumo
            {
                Id = idNs, IdNotaSalida = idNs, IdProductoIntermedio = 900, Lote = "PI-26081401", Cantidad = cant, CantidadRecibida = cant, Um = "G", IdCreador = 1
            });
        }
        await ctx.SaveChangesAsync();

        var lista = await new ProductoIntermedioStockStrategy(ctx, NullLogger<ProductoIntermedioStockStrategy>.Instance).ObtenerStock(Puno);

        Assert.Equal(101m, Assert.Single(lista).Stock); // antes 0
    }

    /// <summary>
    /// Gestión de Inv./Ajuste debe mostrar UNA fila por registro con el saldo de todo el registro: el ajuste se guarda
    /// contra el registro y cuenta para todo él. Antes había una fila por nota recibida (500, 2000, 2000) y contar
    /// 0 en la de 500 dejaba en 0 el registro entero (como pasó con NT288 en Puno).
    /// </summary>
    [Fact]
    public async Task AjustePi_RegistroRecibidoPorVariasNotas_UnaFilaConElTotal()
    {
        using var ctx = await PiRecibidoPorTresNotas();

        var ajuste = await new Proy_back_QBD.Service.AjusteService.Familias.ProductoIntermedioAjusteStrategy(ctx).Listar(Puno);

        var fila = Assert.Single(ajuste);
        Assert.Equal(900, fila.IdCompraFamilia);
        Assert.Equal(4500m, fila.Saldo);
    }
}
