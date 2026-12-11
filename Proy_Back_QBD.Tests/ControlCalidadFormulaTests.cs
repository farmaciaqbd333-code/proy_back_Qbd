using Microsoft.EntityFrameworkCore;
using Proy_back_QBD.Data;
using Proy_back_QBD.Models;
using Proy_back_QBD.Services;
using Xunit;

namespace Proy_Back_QBD.Tests;

public class ControlCalidadFormulaTests
{
    private static ApiContext Contexto() => new(new DbContextOptionsBuilder<ApiContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static LaboratorioService Servicio(ApiContext contexto) => new(contexto, null!, null!, null!);

    [Fact]
    public async Task Guardar_CreaYLuegoReemplaza_PorFormulaYSede()
    {
        using var contexto = Contexto();
        contexto.Laboratorios.Add(new Laboratorio { Id = 500, SedeId = 1 });
        await contexto.SaveChangesAsync();
        var servicio = Servicio(contexto);

        Assert.Null(await servicio.ObtenerControlCalidad(500, 1));

        await servicio.GuardarControlCalidad(500, 1, "{\"capsulas\":[296,302]}", 7);
        await servicio.GuardarControlCalidad(500, 1, "{\"capsulas\":[296,302,304]}", 8);

        ControlCalidadFormulaRes? leido = await servicio.ObtenerControlCalidad(500, 1);
        Assert.NotNull(leido);
        Assert.Equal("{\"capsulas\":[296,302,304]}", leido!.Datos);
        Assert.Single(contexto.ControlesCalidadFormula);
        Assert.Null(await servicio.ObtenerControlCalidad(500, 2));
    }

    [Fact]
    public async Task Guardar_FormulaDeOtraSede_DevuelveNull()
    {
        using var contexto = Contexto();
        contexto.Laboratorios.Add(new Laboratorio { Id = 500, SedeId = 1 });
        await contexto.SaveChangesAsync();

        Assert.Null(await Servicio(contexto).GuardarControlCalidad(500, 2, "{}", 7));
        Assert.Empty(contexto.ControlesCalidadFormula);
    }
}
