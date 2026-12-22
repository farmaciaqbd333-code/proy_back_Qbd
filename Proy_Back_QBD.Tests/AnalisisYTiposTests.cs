using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using proy_back_Qbd.Controllers;
using proy_back_Qbd.Models;
using proy_back_Qbd.Services;
using Proy_back_QBD.Data;
using Proy_back_QBD.Integraciones;
using Proy_back_QBD.Models;
using Proy_back_QBD.Services;
using Xunit;

namespace Proy_Back_QBD.Tests;

/// <summary>PDF de análisis en Recepción Laboratorio y tipos de usuario leídos de la tabla.</summary>
public class AnalisisYTiposTests
{
    private sealed class AlmacenFalso : IAlmacenamientoArchivos
    {
        public List<string> Subidos { get; } = new();
        public bool EstaConfigurado => true;
        public Task<ArchivoSubido> SubirAsync(Stream contenido, string key, string contentType, CancellationToken ct = default)
        {
            Subidos.Add(key);
            return Task.FromResult(new ArchivoSubido("https://archivos/" + key, key));
        }
        public Task EliminarAsync(string key, CancellationToken ct = default) => Task.CompletedTask;
    }

    private static ApiContext Contexto() =>
        new(new DbContextOptionsBuilder<ApiContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    /// <summary>Una orden con dos insumos MP (11 y 12) y uno de otra familia (13).</summary>
    private static async Task<ApiContext> ConOrden()
    {
        var ctx = Contexto();
        ctx.Usuarios.Add(new Usuario { Id = 1, Codigo = "ADMIN", Contrasena = "x" });
        ctx.Set<Proveedor>().Add(new Proveedor { Id = 1, NumeroProv = "20", Datos = "QUIMICA", IdCreador = 1 });
        ctx.Familias.AddRange(new Familia { Id = 1, Nombre = "MP", Abreviatura = "MP" }, new Familia { Id = 8, Nombre = "PI", Abreviatura = "PI" });
        Insumo Ins(int id, int fam) => new() { Id = id, Descripcion = "I" + id, UnidadMedida = "G", FactorCorreccion = "1", IdFamilia = fam };
        ctx.Insumos.AddRange(Ins(1, 1), Ins(2, 1), Ins(3, 8));
        ctx.Compras.Add(new Compra
        {
            Id = 1, IdProveedor = 1, Moneda = "S/", TipoCambio = 1, FechaCotizacion = DateTime.Today, Modalidad = "", Observaciones = "",
            IdSede = 15, EstadoCompra = "LABORATORIO", IdCreador = 1, Igv = true, Familia = "MP",
        });
        foreach (var i in new[] { 1, 2, 3 })
            ctx.CompraInsumos.Add(new CompraInsumos { Id = 10 + i, IdCompra = 1, IdInsumo = i, CantidadSolicitada = 1, IdCreador = 1, Um = "G" });
        await ctx.SaveChangesAsync();
        return ctx;
    }

    private static IFormFile Archivo(string texto, string nombre)
    {
        var bytes = Encoding.ASCII.GetBytes(texto);
        return new FormFile(new MemoryStream(bytes), 0, bytes.Length, "archivo", nombre);
    }

    private static CompraLabController Controlador(ApiContext ctx, IAlmacenamientoArchivos almacen) =>
        new(new CompraLaboratorioService(ctx, null!), almacen)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

    [Fact]
    public async Task Analisis_EsPorInsumo_SubirOtroReemplaza_YSePuedeQuitar()
    {
        using var ctx = await ConOrden();
        ctx.ComprasAnalisis.Add(new CompraAnalisis { IdCompra = 1, Nombre = "de-la-orden.pdf", Url = "u" }); // de cuando era por orden
        await ctx.SaveChangesAsync();
        var c = Controlador(ctx, new AlmacenFalso());
        async Task<string?> De(int id) => (await new CompraLaboratorioService(ctx, null!).GetDetalleCompraLab(1))
            .ListaInsumos!.Single(i => i.Id == id).Analisis?.Nombre;

        Assert.Null(await De(11));
        Assert.IsType<OkObjectResult>(await c.SubirAnalisis(11, Archivo("%PDF-1.4 a", "urea.pdf"), default));
        Assert.IsType<OkObjectResult>(await c.SubirAnalisis(12, Archivo("%PDF-1.4 a", "zinc.pdf"), default));
        Assert.IsType<OkObjectResult>(await c.SubirAnalisis(11, Archivo("%PDF-1.7 b", "urea-2.pdf"), default));
        Assert.Equal(("urea-2.pdf", "zinc.pdf"), (await De(11), await De(12)));
        Assert.Equal(1, ctx.ComprasAnalisis.Count(a => a.IdCompraInsumo == 11));

        Assert.IsType<NoContentResult>(await c.QuitarAnalisis(11));
        Assert.IsType<NotFoundObjectResult>(await c.QuitarAnalisis(11));
        Assert.Equal((null, "zinc.pdf"), (await De(11), await De(12)));
    }

    [Fact]
    public async Task Analisis_RechazaLoQueNoEsPdf_YLoQueNoEsMp()
    {
        using var ctx = await ConOrden();
        var almacen = new AlmacenFalso();
        var c = Controlador(ctx, almacen);

        Assert.IsType<BadRequestObjectResult>(await c.SubirAnalisis(11, Archivo("<html>", "falso.pdf"), default));
        Assert.IsType<BadRequestObjectResult>(await c.SubirAnalisis(11, null, default));
        Assert.IsType<BadRequestObjectResult>(await c.SubirAnalisis(13, Archivo("%PDF-1.4", "a.pdf"), default)); // familia PI
        Assert.IsType<BadRequestObjectResult>(await c.SubirAnalisis(99, Archivo("%PDF-1.4", "a.pdf"), default));
        Assert.Empty(almacen.Subidos);
    }

    [Fact]
    public async Task Tipos_SalenDeLaTabla_SinAdmin()
    {
        using var ctx = Contexto();
        ctx.TiposUsuario.AddRange(
            new TipoUsuario { Id = 10, Nombre = "Asistente DT" }, new TipoUsuario { Id = 1, Nombre = "Admin" },
            new TipoUsuario { Id = 9, Nombre = "S1" });
        await ctx.SaveChangesAsync();

        var tipos = await new UserService(ctx, null!).ListarTipos();
        Assert.Equal(new[] { (9, "S1"), (10, "Asistente DT") }, tipos.Select(t => (t.Id, t.Nombre)));
    }
}
