using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Proy_back_QBD.Data;
using Proy_back_QBD.Dto.Insumo;
using Proy_back_QBD.Models;
using Proy_back_QBD.Profiles;
using Proy_back_QBD.Services;
using Xunit;

namespace Proy_Back_QBD.Tests;

/// <summary>Especificaciones de la guía de fabricación: solo se guardan en los PI.</summary>
public class EspecificacionesPiTests
{
    private static (ApiContext, InsumoService) Crear()
    {
        var ctx = new ApiContext(new DbContextOptionsBuilder<ApiContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var mapper = new MapperConfiguration(c => c.AddProfile<InsumoMap>()).CreateMapper();
        return (ctx, new InsumoService(ctx, mapper));
    }

    private static InsumoUpdateReq Req(string clasificacion, EspecificacionesPi? esp) => new()
    {
        Descripcion = "CAP- 1 ZINC 100mg", UnidadMedida = "UND", FactorCorreccion = "1", Dilucion = "1",
        FamiliaId = 8, Clasificacion = clasificacion, Tipo = clasificacion == "PI" ? "PI-FMG" : null, Especificaciones = esp,
    };

    private static EspecificacionesPi Esp() => new()
    {
        Descripcion = "Cápsula de gelatina N° 1, tapa verde", Unidad = "mg/Cáp.",
        PesoPromedio = 340m, Tolerancia = 5m, PesoCapsulaVacia = 77m, Desintegracion = "-",
    };

    [Fact]
    public async Task Pi_GuardaYDevuelveLasEspecificaciones_YNullNoLasBorra()
    {
        var (ctx, s) = Crear();
        ctx.Insumos.Add(new Insumo { Id = 1, Descripcion = "X", UnidadMedida = "UND", FactorCorreccion = "1", Clasificacion = "PI" });
        await ctx.SaveChangesAsync();

        await s.Actualizar(1, Req("PI", Esp()));
        await s.Actualizar(1, Req("PI", null)); // otra pantalla que no manda especificaciones

        var fila = (await ctx.Insumos.FindAsync(1))!;
        Assert.Equal(340m, fila.EspecPesoPromedio);   // cada dato en su propia columna
        Assert.Equal(5m, fila.EspecTolerancia);
        var res = await s.ObtenerById(1);
        Assert.NotNull(res!.Especificaciones);
        Assert.Equal(340m, res.Especificaciones!.PesoPromedio);
        Assert.Equal(77m, res.Especificaciones.PesoCapsulaVacia);
        Assert.Equal("mg/Cáp.", (await s.Obtener()).Single()!.Especificaciones!.Unidad);
    }

    [Fact]
    public async Task Mp_NoGuardaEspecificaciones()
    {
        var (ctx, s) = Crear();
        ctx.Insumos.Add(new Insumo { Id = 1, Descripcion = "UREA", UnidadMedida = "G", FactorCorreccion = "1", Clasificacion = "MP" });
        await ctx.SaveChangesAsync();

        await s.Actualizar(1, Req("MP", Esp()));

        var ins = (await ctx.Insumos.FindAsync(1))!;
        Assert.Null(ins.EspecPesoPromedio);
        Assert.Null(ins.EspecDescripcion);
        Assert.Null(ins.EspecUnidad);
    }

    [Fact]
    public async Task Pi_TodoVacio_BorraLasEspecificaciones()
    {
        var (ctx, s) = Crear();
        ctx.Insumos.Add(new Insumo { Id = 1, Descripcion = "X", UnidadMedida = "UND", FactorCorreccion = "1", Clasificacion = "PI" });
        await ctx.SaveChangesAsync();

        await s.Actualizar(1, Req("PI", Esp()));
        await s.Actualizar(1, Req("PI", new EspecificacionesPi { Unidad = "mg/Cáp." }));

        var ins = (await ctx.Insumos.FindAsync(1))!;
        Assert.Null(ins.EspecPesoPromedio);
        Assert.Null(ins.EspecDescripcion);
        Assert.Null(ins.EspecUnidad);
    }
}
