using AutoMapper;
using Microsoft.EntityFrameworkCore;
using proy_back_Qbd.Exceptions;
using Proy_back_QBD.Controllers;
using Proy_back_QBD.Data;
using Proy_back_QBD.Dto.Request;
using Proy_back_QBD.Models;
using Proy_back_QBD.Profiles;
using Proy_back_QBD.Request;
using Proy_back_QBD.Services;
using Xunit;

namespace Proy_Back_QBD.Tests;

/// <summary>Horario de atención de las sedes, y que editar una sede no borre lo que el formulario no envía.</summary>
public class SedeHorarioTests
{
    private static ApiContext Memoria() => new(new DbContextOptionsBuilder<ApiContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static readonly IMapper Mapper = new MapperConfiguration(c => c.AddProfile<SedeMappingProfile>()).CreateMapper();

    private static List<HorarioDiaDto> Semana() => Enumerable.Range(0, 7).Select(d => new HorarioDiaDto
    {
        DiaSemana = d,
        Libre = d == 0,
        HorarioEntrada = d == 0 ? null : new TimeOnly(9, 0),
        HorarioSalida = d == 0 ? null : new TimeOnly(19, 0),
    }).ToList();

    private static async Task<SedeService> ConSede(ApiContext ctx)
    {
        ctx.Sedes.Add(new Sede { Id = 1, Nombre = "LIMA", Direccion = "SURCO", MsgTerminado = "Su pedido está listo", Meta = 500 });
        await ctx.SaveChangesAsync();
        return new SedeService(ctx, Mapper);
    }

    [Fact]
    public async Task Actualizar_GuardaElHorario_YConservaMensajesYMeta()
    {
        using var ctx = Memoria();
        var servicio = await ConSede(ctx);
        await servicio.Actualizar(1, new SedeUpdateReq { Nombre = "LIMA 2", Horario = Semana() });

        var sede = await ctx.Sedes.AsNoTracking().SingleAsync();
        Assert.Equal("LIMA 2", sede.Nombre);
        Assert.Equal("Su pedido está listo", sede.MsgTerminado);
        Assert.Equal(500, sede.Meta);
        var horario = (await servicio.ObtenerPorId(1))!.Horario;
        Assert.Equal(7, horario.Count);
        Assert.True(horario.Single(h => h.DiaSemana == 0).Libre);
        Assert.Equal(new TimeOnly(19, 0), horario.Single(h => h.DiaSemana == 1).HorarioSalida);
        Assert.Equal(7, (await servicio.Obtener()).Single()!.Horario.Count);
    }

    [Fact]
    public async Task Actualizar_SinHorarioLoConserva_YConListaVaciaLoQuita()
    {
        using var ctx = Memoria();
        var servicio = await ConSede(ctx);
        await servicio.Actualizar(1, new SedeUpdateReq { Horario = Semana() });
        await servicio.Actualizar(1, new SedeUpdateReq { Telefono = "952202143" });
        Assert.Equal(7, (await servicio.ObtenerPorId(1))!.Horario.Count);
        await servicio.Actualizar(1, new SedeUpdateReq { Horario = new() });
        Assert.Empty((await servicio.ObtenerPorId(1))!.Horario);
    }

    [Fact]
    public async Task Crear_GuardaElHorario()
    {
        using var ctx = Memoria();
        var controlador = new SedeController(new SedeService(ctx, Mapper), Mapper);
        await controlador.CrearSede(new SedeCreateReq { Nombre = "X", Horario = Semana() });
        Assert.Equal(7, SedeHorario.DesdeJson((await ctx.Sedes.AsNoTracking().SingleAsync()).HorarioJson).Count);
    }

    [Fact]
    public void DiaSinCierre_EsRechazado()
    {
        var dias = Semana();
        dias[1].HorarioSalida = null;
        Assert.Throws<BadRequestException>(() => SedeHorario.AJson(dias));
    }
}
