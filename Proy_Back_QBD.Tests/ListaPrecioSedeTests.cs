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
        // Los dos productos ya fueron enviados a PUNO y JULIACA (CENTRAL ve todo sin envío).
        foreach (var sede in new[] { 2, 3 })
            foreach (var prod in new[] { 1, 2 })
                ctx.ListaPreciosDisponible.Add(new ListaPrecioDisponible { ListaPrecioId = prod, SedeId = sede });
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
        Assert.Equal(10m, puno.Single(p => p.CodigoA == "A003").PrecioA); // nuevo: su precio es el general
        Assert.DoesNotContain(juliaca, p => p.CodigoA == "A003");          // creado desde PUNO: solo queda en PUNO
    }

    // ===================== Productos por sede (envío desde Excel) =====================

    [Fact]
    public async Task SedeSinEnvios_NoVeProductos_CentralVeTodos()
    {
        var ctx = await Datos();
        ctx.Sedes.Add(new Sede { Id = 4, Nombre = "TACNA" });
        await ctx.SaveChangesAsync();
        var s = new ListaPrecioService(ctx);

        Assert.Empty(await s.Listar(null, null, null, null, sedeId: 4));
        var central = await s.Listar(null, null, null, null, sedeId: 1);
        Assert.Equal(2, central.Count);
        Assert.Equal(new[] { "JULIACA", "PUNO" }, central.Single(p => p.Id == 1).Sedes);
    }

    [Fact]
    public async Task Importar_EnviarASedes_AgregaElProductoALasSedes()
    {
        var ctx = await Datos();
        ctx.Sedes.AddRange(new Sede { Id = 4, Nombre = "TACNA" }, new Sede { Id = 5, Nombre = "AREQUIPA - CAYMA" });
        await ctx.SaveChangesAsync();
        var s = new ListaPrecioService(ctx);

        var res = await s.Importar(new ListaPrecioImportReq
        {
            SedeId = 1,
            Filas = new()
            {
                new ListaPrecioImportFila { Id = 1, Producto = "ABLANDADOR 20 ML", CodigoA = "A001", PrecioA = 27m, PrecioB = 30m, PrecioC = 54m, EnviarSedes = "tácna, cayma" },
                new ListaPrecioImportFila { Producto = "NUEVO", CodigoA = "A003", PrecioA = 10m, EnviarSedes = "TACNA; CENTRAL" },
                new ListaPrecioImportFila { Id = 2, Producto = "ACICLOVIR 120 G", CodigoA = "A002", PrecioA = 65m, PrecioB = 70m, PrecioC = 150m, EnviarSedes = "LIMA" },
            },
        });

        Assert.Equal(3, res.EnviosASedes);
        Assert.Single(res.Errores);
        Assert.Contains("LIMA", res.Errores[0]);
        var tacna = await s.Listar(null, null, null, null, sedeId: 4);
        Assert.Equal(new[] { "A001", "A003" }, tacna.Select(p => p.CodigoA).OrderBy(c => c));
        Assert.Equal(27m, tacna.Single(p => p.Id == 1).PrecioA);
        Assert.Single(await s.Listar(null, null, null, null, sedeId: 5));
        Assert.Equal(3, (await s.Listar(null, null, null, null, sedeId: 1)).Count);
    }

    [Fact]
    public async Task Importar_EnviarATodas_YRepetirNoDuplica()
    {
        var ctx = await Datos();
        ctx.Sedes.Add(new Sede { Id = 4, Nombre = "TACNA" });
        await ctx.SaveChangesAsync();
        var s = new ListaPrecioService(ctx);
        var req = new ListaPrecioImportReq
        {
            SedeId = 1,
            Filas = new() { new ListaPrecioImportFila { Id = 1, Producto = "ABLANDADOR 20 ML", CodigoA = "A001", PrecioA = 27m, PrecioB = 30m, PrecioC = 54m, EnviarSedes = "TODAS" } },
        };

        Assert.Equal(1, (await s.Importar(req)).EnviosASedes); // PUNO y JULIACA ya lo tenían: solo falta TACNA
        Assert.Equal(0, (await s.Importar(req)).EnviosASedes);
        Assert.Equal(5, ctx.ListaPreciosDisponible.Count()); // 4 iniciales + TACNA
    }

    [Fact]
    public async Task Importar_QuitarDeSedes_DejaDeVerseSoloEnEsasSedes()
    {
        var ctx = await Datos();
        var s = new ListaPrecioService(ctx);
        var res = await s.Importar(new ListaPrecioImportReq
        {
            SedeId = 1,
            Filas = new()
            {
                new ListaPrecioImportFila { Id = 1, Producto = "ABLANDADOR 20 ML", CodigoA = "A001", PrecioA = 27m, PrecioB = 30m, PrecioC = 54m, QuitarSedes = "puno" },
                new ListaPrecioImportFila { Id = 2, Producto = "ACICLOVIR 120 G", CodigoA = "A002", PrecioA = 65m, PrecioB = 70m, PrecioC = 150m, QuitarSedes = "TODAS" },
            },
        });

        Assert.Equal(3, res.QuitadosDeSedes);
        Assert.Empty(await s.Listar(null, null, null, null, sedeId: 2));
        Assert.Equal(new[] { 1 }, (await s.Listar(null, null, null, null, sedeId: 3)).Select(p => p.Id));
        Assert.Equal(2, (await s.Listar(null, null, null, null, sedeId: 1)).Count); // CENTRAL sigue con todo
        Assert.Equal(2, ctx.ListaPrecios.Count(p => p.Activo));                      // no se borra nada

        var otra = await s.Importar(new ListaPrecioImportReq
        {
            SedeId = 1,
            Filas = new() { new ListaPrecioImportFila { Id = 1, Producto = "ABLANDADOR 20 ML", CodigoA = "A001", PrecioA = 27m, PrecioB = 30m, PrecioC = 54m, QuitarSedes = "PUNO" } },
        });
        Assert.Equal(0, otra.QuitadosDeSedes); // ya no estaba
    }

    [Fact]
    public async Task GuardarSedesDelProducto_DejaExactamenteLasElegidas()
    {
        var ctx = await Datos();
        ctx.Sedes.Add(new Sede { Id = 4, Nombre = "TACNA" });
        await ctx.SaveChangesAsync();
        var s = new ListaPrecioService(ctx);

        var antes = await s.SedesDelProducto(1);
        Assert.Equal(new[] { "JULIACA", "PUNO", "TACNA" }, antes.Select(x => x.Nombre)); // sin CENTRAL
        Assert.Equal(new[] { true, true, false }, antes.Select(x => x.Tiene));

        var despues = await s.GuardarSedesDelProducto(1, new() { 4, 3 });
        Assert.Equal(new[] { true, false, true }, despues.Select(x => x.Tiene));
        Assert.Contains(await s.Listar(null, null, null, null, sedeId: 4), p => p.Id == 1);
        Assert.DoesNotContain(await s.Listar(null, null, null, null, sedeId: 2), p => p.Id == 1);

        await Assert.ThrowsAsync<BadRequestException>(() => s.GuardarSedesDelProducto(1, new() { 1 })); // CENTRAL no se elige
    }

    [Fact]
    public async Task Crear_DesdeSedeNoCentral_QuedaEnEsaSede()
    {
        var ctx = await Datos();
        var s = new ListaPrecioService(ctx);
        var nuevo = await s.Crear(new ListaPrecioReq { Producto = "NUEVO", CodigoA = "A009", PrecioA = 5m }, sedeId: 2);

        Assert.Contains(await s.Listar(null, null, null, null, sedeId: 2), p => p.Id == nuevo.Id);
        Assert.DoesNotContain(await s.Listar(null, null, null, null, sedeId: 3), p => p.Id == nuevo.Id);
    }

    [Fact]
    public async Task SedeInexistente_DaError()
    {
        var ctx = await Datos();
        var s = new ListaPrecioService(ctx);
        var p1 = await ctx.ListaPrecios.AsNoTracking().FirstAsync(p => p.Id == 1);
        await Assert.ThrowsAsync<BadRequestException>(() => s.Actualizar(1, Req(p1, 30m, 33m, 60m), sedeId: 99));
    }

    [Fact]
    public async Task Importar_MismoProductoDosVecesDesdeUnaSede_UnSoloPrecioDeSedeConLaUltimaFila()
    {
        var ctx = await Datos();
        var s = new ListaPrecioService(ctx);

        var res = await s.Importar(new ListaPrecioImportReq
        {
            SedeId = 2,
            Filas = new()
            {
                new ListaPrecioImportFila { Id = 1, Producto = "ABLANDADOR 20 ML", CodigoA = "A001", PrecioA = 28m, PrecioB = 30m, PrecioC = 54m },
                new ListaPrecioImportFila { Producto = "ABLANDADOR 20 ML", CodigoA = "A001", PrecioA = 31m, PrecioB = 30m, PrecioC = 54m },
            },
        });

        Assert.Empty(res.Errores);
        var propios = ctx.ListaPreciosSede.Where(x => x.ListaPrecioId == 1 && x.SedeId == 2).ToList();
        Assert.Single(propios);
        Assert.Equal(31m, propios[0].PrecioA);
    }

    [Fact]
    public async Task Importar_CodigoGuion_NoJuntaFilasDistintasEnUnMismoProducto()
    {
        var ctx = await Datos();
        ctx.ListaPrecios.Add(new ListaPrecio { Id = 3, Producto = "PRODUCTO CON GUION", CodigoA = "-", PrecioA = 5m, Activo = true });
        await ctx.SaveChangesAsync();
        var s = new ListaPrecioService(ctx);

        var res = await s.Importar(new ListaPrecioImportReq
        {
            Filas = new()
            {
                new ListaPrecioImportFila { Producto = "FM UREA 10% CREMA / 60 G", CodigoA = "-", PrecioA = 20m },
                new ListaPrecioImportFila { Producto = "FM THC 30 MG/ML / 10 ML", CodigoA = "-", PrecioA = 90m },
            },
        });

        Assert.Equal(2, res.Creados);
        Assert.Equal(5m, ctx.ListaPrecios.Single(p => p.Id == 3).PrecioA); // el producto con "-" no se tocó
    }

    [Fact]
    public async Task Importar_SinIdNiCodigo_ActualizaPorNombreEnVezDeDuplicar()
    {
        var ctx = await Datos();
        var s = new ListaPrecioService(ctx);

        var res = await s.Importar(new ListaPrecioImportReq
        {
            Filas = new()
            {
                new ListaPrecioImportFila { Producto = "aciclovir  120 g", PrecioA = 66m, PrecioB = 70m, PrecioC = 150m },
                new ListaPrecioImportFila { Producto = "PRODUCTO NUEVO", PrecioA = 10m },
                new ListaPrecioImportFila { Producto = "PRODUCTO NUEVO", PrecioA = 12m }, // repetido en el Excel: actualiza el recién creado
            },
        });

        Assert.Equal((1, 2), (res.Creados, res.Actualizados));
        Assert.Equal(66m, ctx.ListaPrecios.Single(p => p.Id == 2).PrecioA);
        Assert.Equal(12m, ctx.ListaPrecios.Single(p => p.Producto == "PRODUCTO NUEVO").PrecioA);
        Assert.Equal(3, ctx.ListaPrecios.Count());
    }
}
