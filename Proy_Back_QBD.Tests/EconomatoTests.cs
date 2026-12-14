using Microsoft.EntityFrameworkCore;
using proy_back_Qbd.Exceptions;
using proy_back_Qbd.Models;
using Proy_back_QBD.Data;
using Proy_back_QBD.Dto.Request;
using Proy_back_QBD.Services;
using Xunit;

namespace Proy_Back_QBD.Tests;

/// <summary>Al crear un economato la familia la pone el servidor (el formulario no la pide).</summary>
public class EconomatoTests
{
    private static ApiContext Memoria() => new(new DbContextOptionsBuilder<ApiContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static readonly EconomatoReq Nuevo = new() { Descripcion = "ENCAPSULADORA MANUAL", UnidadMedida = "UND" };

    [Fact]
    public async Task Crear_UsaLaFamiliaEconomato()
    {
        using var ctx = Memoria();
        ctx.Familias.AddRange(new Familia { Id = 1, Nombre = "Materia Prima", Abreviatura = "MP" }, new Familia { Id = 6, Nombre = "Economato", Abreviatura = "ECO" });
        await ctx.SaveChangesAsync();
        Assert.Equal(6, (await new EconomatoService(ctx).Crear(Nuevo))!.IdFamilia);
    }

    [Fact]
    public async Task Crear_SinFamiliaEco_UsaLaDeLosDemasEconomatos()
    {
        using var ctx = Memoria();
        ctx.Familias.Add(new Familia { Id = 4, Nombre = "Varios", Abreviatura = "VAR" });
        ctx.Economatos.Add(new Economato { Id = 1, Descripcion = "PAPEL BOND A4", IdFamilia = 4 });
        await ctx.SaveChangesAsync();
        Assert.Equal(4, (await new EconomatoService(ctx).Crear(Nuevo))!.IdFamilia);
    }

    [Fact]
    public async Task Crear_SinNingunaFamilia_ExplicaQueFalta()
    {
        using var ctx = Memoria();
        await Assert.ThrowsAsync<BadRequestException>(() => new EconomatoService(ctx).Crear(Nuevo));
    }
}
