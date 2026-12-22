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

    private static Compra Orden(int id, int sede) => new()
    {
        Id = id, Moneda = "S/", TipoCambio = 1, FechaCotizacion = DateTime.Today, Modalidad = "", Observaciones = "",
        IdSede = sede, EstadoCompra = "LABORATORIO", IdCreador = 1, Igv = true, Familia = "MP",
        CompraInsumos = new(), CompraEmpaques = new(),
        IdProveedor = 1,
    };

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
    public async Task Analisis_SubirOtroReemplazaAlAnterior_YSePuedeQuitar()
    {
        using var ctx = Contexto();
        ctx.Usuarios.Add(new Usuario { Id = 1, Codigo = "ADMIN", Contrasena = "x" });
        ctx.Set<Proveedor>().Add(new Proveedor { Id = 1, NumeroProv = "20", Datos = "QUIMICA", IdCreador = 1 });
        ctx.Compras.AddRange(Orden(1, 15), Orden(2, 15));
        // La orden 2 quedó con dos PDF de cuando se permitían varios: vale el último
        ctx.ComprasAnalisis.AddRange(
            new CompraAnalisis { IdCompra = 2, Nombre = "viejo.pdf", Url = "u1" },
            new CompraAnalisis { IdCompra = 2, Nombre = "ultimo.pdf", Url = "u2" });
        await ctx.SaveChangesAsync();
        var c = Controlador(ctx, new AlmacenFalso());
        var servicio = new CompraLaboratorioService(ctx, null!);
        async Task<List<AnalisisRes>> De(int id) => (await servicio.Listar(["LABORATORIO"], 15)).Single(o => o.Id == id).Analisis;

        Assert.IsType<OkObjectResult>(await c.SubirAnalisis(1, Archivo("%PDF-1.4 a", "urea.pdf"), default));
        Assert.IsType<OkObjectResult>(await c.SubirAnalisis(1, Archivo("%PDF-1.7 b", "zinc.pdf"), default));
        Assert.Equal("zinc.pdf", (await De(1)).Single().Nombre);
        Assert.Equal(1, ctx.ComprasAnalisis.Count(a => a.IdCompra == 1));

        var ultimo = (await De(2)).Single();
        Assert.Equal("ultimo.pdf", ultimo.Nombre);
        Assert.IsType<NotFoundObjectResult>(await c.QuitarAnalisis(1, ultimo.Id)); // es de otra orden
        Assert.IsType<NoContentResult>(await c.QuitarAnalisis(2, ultimo.Id));
        Assert.Empty(await De(2)); // no reaparece el viejo
        Assert.Single(await De(1));
    }

    [Fact]
    public async Task Analisis_RechazaLoQueNoEsPdf_YOrdenesQueNoExisten()
    {
        using var ctx = Contexto();
        ctx.Compras.Add(Orden(1, 15));
        await ctx.SaveChangesAsync();
        var almacen = new AlmacenFalso();
        var c = Controlador(ctx, almacen);

        Assert.IsType<BadRequestObjectResult>(await c.SubirAnalisis(1, Archivo("<html>", "falso.pdf"), default));
        Assert.IsType<BadRequestObjectResult>(await c.SubirAnalisis(1, null, default));
        Assert.IsType<NotFoundObjectResult>(await c.SubirAnalisis(99, Archivo("%PDF-1.4", "a.pdf"), default));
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
