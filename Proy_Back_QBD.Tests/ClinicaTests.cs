using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Proy_back_QBD.Data;
using Proy_back_QBD.Dto.AppMedico;
using Proy_back_QBD.Dto.Request;
using Proy_back_QBD.Models;
using Proy_back_QBD.Profiles;
using Proy_back_QBD.Security;
using Proy_back_QBD.Services;
using Proy_back_QBD.Services.AppMedico;
using Xunit;

namespace Proy_Back_QBD.Tests;

/// <summary>Clínicas: van en el directorio de médicos con un código CL0001... y entran a la app con él.</summary>
public class ClinicaTests
{
    private static ApiContext Memoria() => new(new DbContextOptionsBuilder<ApiContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static MedicoService Directorio(ApiContext ctx) => new(ctx, new MapperConfiguration(c =>
    {
        c.AddProfile<MedicoMappingProfile>();
        c.AddProfile<PersonaMappingProfile>();
    }).CreateMapper());

    private static MedicoCreateReq Nueva(string nombre, int sede, string? tipo = TiposMedico.Clinica, string? codigo = null) => new()
    {
        Tipo = tipo,
        Cmp = codigo,
        SedeId = sede,
        CreadorId = 1,
        PersonaCReq = new PersMedCreateReq { NombreCompleto = nombre, CreadorId = 1 },
    };

    [Fact]
    public async Task Crear_ClinicaSinCodigo_GeneraElSiguiente()
    {
        using var ctx = Memoria();
        ctx.Medicos.Add(new Medico { Id = 1, Cmp = "091379", SedeId = 1, CreadorId = 1, ModificadorId = 1 });
        await ctx.SaveChangesAsync();
        var d = Directorio(ctx);

        var a = await d.Crear(Nueva("CLINICA SAN PABLO", 1));
        var b = await d.Crear(Nueva("CLINICA DELGADO", 1));

        Assert.Equal("CL0001", a!.MedicoRes!.Cmp);
        Assert.Equal(TiposMedico.Clinica, a.MedicoRes.Tipo);
        Assert.Equal("CL0002", b!.MedicoRes!.Cmp);
        Assert.Equal(TiposMedico.Medico, (await ctx.Medicos.FindAsync(1))!.Tipo);
    }

    [Fact]
    public async Task Crear_MismoCodigo_SoloParaLaMismaClinicaEnOtraSede()
    {
        using var ctx = Memoria();
        var d = Directorio(ctx);
        await d.Crear(Nueva("CLINICA SAN PABLO", 1));

        var otraSede = await d.Crear(Nueva("Clinica San Pablo", 2, codigo: "cl0001"));
        var otraClinica = await d.Crear(Nueva("CLINICA DELGADO", 3, codigo: "CL0001"));
        var repetida = await d.Crear(Nueva("CLINICA SAN PABLO", 1, codigo: "CL0001"));

        Assert.Equal("CL0001", otraSede!.MedicoRes!.Cmp);
        Assert.Null(otraClinica!.MedicoRes);
        Assert.Contains("CLINICA SAN PABLO", otraClinica.Msg);
        Assert.Null(repetida!.MedicoRes);
        Assert.Equal(2, await ctx.Medicos.CountAsync());
    }

    [Fact]
    public async Task Crear_CodigosYCmpNoSeMezclan()
    {
        using var ctx = Memoria();
        var d = Directorio(ctx);

        var medicoConCl = await d.Crear(Nueva("ANA PEREZ", 1, TiposMedico.Medico, "CL0005"));
        var clinicaConCmp = await d.Crear(Nueva("CLINICA DELGADO", 1, codigo: "091379"));
        var medico = await d.Crear(Nueva("ANA PEREZ", 1, tipo: null, codigo: "091379"));

        Assert.Null(medicoConCl!.MedicoRes);
        Assert.Null(clinicaConCmp!.MedicoRes);
        Assert.Equal(TiposMedico.Medico, medico!.MedicoRes!.Tipo);
        Assert.Single(await ctx.Medicos.ToListAsync());
    }

    [Fact]
    public async Task Actualizar_SinTipo_ConservaElTipo()
    {
        using var ctx = Memoria();
        var d = Directorio(ctx);
        var creada = await d.Crear(Nueva("CLINICA SAN PABLO", 1));
        var id = creada!.MedicoRes!.Id!.Value;

        var res = await d.Actualizar(id, new MedicoUpdateReq
        {
            Cmp = "CL0001",
            ModificadorId = 1,
            PersonaCReq = new PersMedUpdateReq { NombreCompleto = "CLINICA SAN PABLO SAC" },
        });

        Assert.Equal(TiposMedico.Clinica, res!.MedicoRes!.Tipo);
        Assert.Equal(TiposMedico.Clinica, (await d.ObtenerById(id))!.Tipo);
        Assert.Equal(TiposMedico.Clinica, (await d.Obtener(1)).Single()!.Tipo);
    }

    [Fact]
    public async Task App_LaClinicaEntraConSuCodigo()
    {
        using var ctx = Memoria();
        ctx.Sedes.Add(new Sede { Id = 1, Nombre = "CENTRAL" });
        await ctx.SaveChangesAsync();
        var creada = await Directorio(ctx).Crear(Nueva("CLINICA SAN PABLO", 1));
        var app = new AppMedicoService(ctx, Options.Create(new JwtOptions { Secret = "clave-de-pruebas-de-al-menos-32-caracteres!!" }));

        await app.AsignarAcceso(creada!.MedicoRes!.Id!.Value, "secreto1", usuarioId: 1);
        var login = await app.Login(new MedicoLoginReq { Cmp = " cl0001 ", Contrasena = "secreto1" });

        Assert.Equal("CL0001", login.Medico.Cmp);
        Assert.Equal(TiposMedico.Clinica, login.Medico.Tipo);
        Assert.Equal("CLINICA SAN PABLO", login.Medico.Nombre);
    }
}
