using Microsoft.EntityFrameworkCore;
using proy_back_Qbd.Exceptions;
using proy_back_Qbd.Services;
using Proy_back_QBD.Data;
using Proy_back_QBD.Dto.ListaPrecios;
using Proy_back_QBD.Models;
using Xunit;

namespace Proy_Back_QBD.Tests;

/// <summary>Lista de precios por sede: cada sede tiene su precio; sin precio propio usa el general.</summary>
public class ListaPrecioSedeTests
{
    private static async Task<ApiContext> Datos()
    {
        var ctx = new ApiContext(new DbContextOptionsBuilder<ApiContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        ctx.Sedes.AddRange(new Sede { Id = 1, Nombre = "CENTRAL" }, new Sede { Id = 2, Nombre = "PUNO" }, new Sede { Id = 3, Nombre = "JULIACA" });
        ctx.ListaPrecios.AddRange(
            new ListaPrecio { Id = 1, Producto = "ABLANDADOR 20 ML", CodigoA = "A001", PrecioA = 27m, PrecioB = 30m, PrecioC = 54m },
            new ListaPrecio { Id = 2, Producto = "ACICLOVIR 120 G", CodigoA = "A002", PrecioA = 65m, PrecioB = 70m, PrecioC = 150m });
        await ctx.SaveChangesAsync();
        return ctx;
    }

    private static ListaPrecioReq Req(ListaPrecio p, decimal a, decimal b, decimal c) => new()
    {
        Producto = p.Producto, CodigoA = p.CodigoA, PrecioA = a, PrecioB = b, PrecioC = c, Categoria = "FM",
    };

    [Fact]
    public async Task CambiarPrecioEnUnaSede_NoCambiaLasDemas()
    {
        var ctx = await Datos();
        var s = new ListaPrecioService(ctx);
        var p1 = await ctx.ListaPrecios.AsNoTracking().FirstAsync(p => p.Id == 1);

        var res = await s.Actualizar(1, Req(p1, 30m, 33m, 60m), sedeId: 3);
        Assert.Equal(30m, res.PrecioA);
        Assert.True(res.PrecioPropioSede);

        var juliaca = (await s.Listar(null, null, null, null, sedeId: 3)).Single(p => p.Id == 1);
        var puno = (await s.Listar(null, null, null, null, sedeId: 2)).Single(p => p.Id == 1);
        var general = (await s.Listar(null, null, null, null)).Single(p => p.Id == 1);
        Assert.Equal((30m, 33m, 60m), (juliaca.PrecioA!.Value, juliaca.PrecioB!.Value, juliaca.PrecioC!.Value));
        Assert.Equal(27m, puno.PrecioA);
        Assert.False(puno.PrecioPropioSede);
        Assert.Equal(27m, general.PrecioA);
    }

    [Fact]
    public async Task VolverAlPrecioGeneral_QuitaElPrecioPropio()
    {
        var ctx = await Datos();
        var s = new ListaPrecioService(ctx);
        var p1 = await ctx.ListaPrecios.AsNoTracking().FirstAsync(p => p.Id == 1);
        await s.Actualizar(1, Req(p1, 30m, 33m, 60m), sedeId: 3);

        var res = await s.Actualizar(1, Req(p1, 27m, 30m, 54m), sedeId: 3);
        Assert.False(res.PrecioPropioSede);
        Assert.Empty(ctx.ListaPreciosSede);
    }

    [Fact]
    public async Task TodasLasSedes_CambiaElGeneralYQuitaLosPropios()
    {
        var ctx = await Datos();
        var s = new ListaPrecioService(ctx);
        var p1 = await ctx.ListaPrecios.AsNoTracking().FirstAsync(p => p.Id == 1);
        await s.Actualizar(1, Req(p1, 30m, 33m, 60m), sedeId: 3);

        await s.Actualizar(1, Req(p1, 40m, 45m, 80m), sedeId: 2, todasLasSedes: true);
        Assert.Empty(ctx.ListaPreciosSede);
        foreach (var sede in new int?[] { null, 1, 2, 3 })
            Assert.Equal(40m, (await s.Listar(null, null, null, null, sede)).Single(p => p.Id == 1).PrecioA);
    }

    [Fact]
    public async Task EditarDatosEnUnaSede_CambiaLosDatosParaTodas()
    {
        var ctx = await Datos();
        var s = new ListaPrecioService(ctx);
        var p1 = await ctx.ListaPrecios.AsNoTracking().FirstAsync(p => p.Id == 1);
        var req = Req(p1, 27m, 30m, 54m);
        req.Ifas = "RESORCINA";
        await s.Actualizar(1, req, sedeId: 3);

        var puno = (await s.Listar(null, null, null, null, sedeId: 2)).Single(p => p.Id == 1);
        Assert.Equal("RESORCINA", puno.Ifas);
        Assert.Empty(ctx.ListaPreciosSede);
    }

    [Fact]
    public async Task Importar_ConSede_GuardaPreciosSoloDeEsaSede()
    {
        var ctx = await Datos();
        var s = new ListaPrecioService(ctx);
        var res = await s.Importar(new ListaPrecioImportReq
        {
            SedeId = 2,
            Filas = new()
            {
                new ListaPrecioImportFila { Id = 1, Producto = "ABLANDADOR 20 ML", CodigoA = "A001", PrecioA = 29m, PrecioB = 30m, PrecioC = 54m },
                new ListaPrecioImportFila { Id = 2, Producto = "ACICLOVIR 120 G", CodigoA = "A002", PrecioA = 65m, PrecioB = 70m, PrecioC = 150m },
                new ListaPrecioImportFila { Producto = "NUEVO", CodigoA = "A003", PrecioA = 10m },
            },
        });
        Assert.Equal((1, 1, 1), (res.Creados, res.Actualizados, res.SinCambios));

        var puno = await s.Listar(null, null, null, null, sedeId: 2);
        var juliaca = await s.Listar(null, null, null, null, sedeId: 3);
        Assert.Equal(29m, puno.Single(p => p.Id == 1).PrecioA);
        Assert.Equal(27m, juliaca.Single(p => p.Id == 1).PrecioA);
        Assert.Equal(10m, juliaca.Single(p => p.CodigoA == "A003").PrecioA); // nuevo: su precio es el general
    }

    [Fact]
    public async Task SedeInexistente_DaError()
    {
        var ctx = await Datos();
        var s = new ListaPrecioService(ctx);
        var p1 = await ctx.ListaPrecios.AsNoTracking().FirstAsync(p => p.Id == 1);
        await Assert.ThrowsAsync<BadRequestException>(() => s.Actualizar(1, Req(p1, 30m, 33m, 60m), sedeId: 99));
    }
}
