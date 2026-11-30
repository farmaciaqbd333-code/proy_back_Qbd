using proy_back_Qbd.Exceptions;
using Microsoft.EntityFrameworkCore;
using Proy_back_QBD.Data;
using Proy_back_QBD.Dto.Request;
using Proy_back_QBD.Dto.Response;
using Proy_back_QBD.Models;
using Proy_back_QBD.Security;
using Proy_back_QBD.Services;
using Xunit;

namespace Proy_Back_QBD.Tests;

/// <summary>Horario rotativo: un horario por día de la semana, con días libres.</summary>
public class HorarioSemanalTests
{
    // 23/11/2026 es lunes
    private static readonly DateOnly Lunes = new(2026, 11, 23);
    private static readonly DateOnly Martes = Lunes.AddDays(1);
    private static readonly DateOnly Domingo = Lunes.AddDays(-1);

    private static DateTime A(DateOnly dia, int hora, int minuto = 0) => dia.ToDateTime(new TimeOnly(hora, minuto));

    private static UsuarioHorarioDia Dia(DayOfWeek dia, int entrada, int salida) =>
        new() { DiaSemana = (int)dia, HorarioEntrada = new TimeOnly(entrada, 0), HorarioSalida = new TimeOnly(salida, 0) };

    private static UsuarioHorarioDia Libre(DayOfWeek dia) => new() { DiaSemana = (int)dia, Libre = true };

    /// <summary>Lunes 09–13, martes 14–22, domingo libre; el resto usa el horario fijo 08–17.</summary>
    private static HorarioSemanal Rotativo() => HorarioSemanal.Crear(
        new TimeOnly(8, 0), new TimeOnly(17, 0), null, null,
        new[] { Dia(DayOfWeek.Monday, 9, 13), Dia(DayOfWeek.Tuesday, 14, 22), Libre(DayOfWeek.Sunday) });

    [Fact]
    public void SinDias_EsElHorarioFijoTodosLosDias()
    {
        var fijo = HorarioSemanal.DeFijo(new TimeOnly(9, 0), new TimeOnly(13, 0));
        Assert.False(fijo.EsRotativo);
        Assert.Equal(new TimeOnly(9, 0), fijo.DelDia(Domingo).Entrada);
        Assert.Equal(new TimeOnly(9, 0), fijo.DelDia(Martes).Entrada);
    }

    [Fact]
    public void Rotativo_CadaDiaUsaSuHorarioYElRestoElFijo()
    {
        var h = Rotativo();
        Assert.True(h.EsRotativo);
        Assert.Equal(new TimeOnly(9, 0), h.DelDia(Lunes).Entrada);
        Assert.Equal(new TimeOnly(14, 0), h.DelDia(Martes).Entrada);
        Assert.False(h.DelDia(Domingo).TieneTurno);
        Assert.Equal(new TimeOnly(8, 0), h.DelDia(Lunes.AddDays(2)).Entrada); // miércoles sin fila: fijo
    }

    [Theory]
    [InlineData(1, 8, 30, true)]    // lunes 30 min antes de su entrada de las 9
    [InlineData(1, 13, 30, true)]
    [InlineData(1, 14, 0, false)]   // lunes 14:00: ese día sale a las 13
    [InlineData(2, 13, 30, true)]   // martes 30 min antes de su entrada de las 14
    [InlineData(2, 9, 0, false)]    // martes 9:00: ese día entra a las 14
    [InlineData(0, 10, 0, false)]   // domingo libre
    public void PuedeIngresar_ConElHorarioDelDia(int diasDesdeDomingo, int hora, int minuto, bool esperado)
    {
        var dia = Domingo.AddDays(diasDesdeDomingo);
        Assert.Equal(esperado, EstadoTurno.PuedeIngresar(Roles.AsesorVentas, Rotativo(), A(dia, hora, minuto)));
    }

    [Fact]
    public void Calcular_ActivoSoloEnElTurnoDelDiaQueMarco()
    {
        var h = Rotativo();
        Assert.Equal(EstadoTurno.Activo, EstadoTurno.Calcular(true, Roles.AsesorVentas, h, new[] { Martes }, A(Martes, 18)));
        // A las 10 del martes está fuera: el horario de 9 a 13 es del lunes
        Assert.Equal(EstadoTurno.Inactivo, EstadoTurno.Calcular(true, Roles.AsesorVentas, h, new[] { Martes }, A(Martes, 10)));
        Assert.Equal(EstadoTurno.Activo, EstadoTurno.Calcular(true, Roles.AsesorVentas, h, new[] { Lunes }, A(Lunes, 10)));
    }

    [Fact]
    public void Calcular_TurnoNocturnoUsaElHorarioDelDiaEnQueEmpezo()
    {
        // Lunes 22:00 a 06:00; martes libre: el martes a las 03:00 sigue en el turno del lunes
        var h = HorarioSemanal.Crear(null, null, null, null,
            new[] { Dia(DayOfWeek.Monday, 22, 6), Libre(DayOfWeek.Tuesday) });
        Assert.Equal(EstadoTurno.Activo, EstadoTurno.Calcular(true, Roles.AsesorVentas, h, new[] { Lunes }, A(Martes, 3)));
        Assert.True(EstadoTurno.PuedeIngresar(Roles.AsesorVentas, h, A(Martes, 3)));
        Assert.Null(EstadoTurno.Motivo(true, Roles.AsesorVentas, h, new[] { Lunes }, A(Martes, 3)));
        // Martes 10:00 ya terminó el turno del lunes y el martes es libre
        Assert.Equal(EstadoTurno.MotivoDiaLibre, EstadoTurno.Motivo(true, Roles.AsesorVentas, h, new[] { Lunes }, A(Martes, 10)));
    }

    [Fact]
    public void Motivo_DiaLibreYSinHorario()
    {
        Assert.Equal(EstadoTurno.MotivoDiaLibre, EstadoTurno.Motivo(true, Roles.AsesorVentas, Rotativo(), Array.Empty<DateOnly>(), A(Domingo, 10)));
        Assert.Equal(EstadoTurno.MotivoSinEntrada, EstadoTurno.Motivo(true, Roles.AsesorVentas, Rotativo(), Array.Empty<DateOnly>(), A(Martes, 15)));
        var soloLibres = HorarioSemanal.Crear(null, null, null, null, new[] { Libre(DayOfWeek.Monday) });
        Assert.Equal(EstadoTurno.MotivoSinHorario, EstadoTurno.Motivo(true, Roles.AsesorVentas, soloLibres, Array.Empty<DateOnly>(), A(Lunes, 10)));
    }

    [Fact]
    public void MotivoSinIngreso_MensajesSegunElDia()
    {
        var h = Rotativo();
        Assert.Null(EstadoTurno.MotivoSinIngreso(Roles.AsesorVentas, h, A(Martes, 15)));
        Assert.Contains("día libre", EstadoTurno.MotivoSinIngreso(Roles.AsesorVentas, h, A(Domingo, 10)));
        Assert.Contains("13:30 a 22:30", EstadoTurno.MotivoSinIngreso(Roles.AsesorVentas, h, A(Martes, 9)));
        Assert.Null(EstadoTurno.MotivoSinIngreso(Roles.Admin, h, A(Domingo, 10)));
    }

    [Fact]
    public void HorariosDiaDesde_Valida()
    {
        Assert.Empty(UserService.HorariosDiaDesde(Array.Empty<HorarioDiaDto>()));
        Assert.Throws<BadRequestException>(() => UserService.HorariosDiaDesde(new[] { new HorarioDiaDto { DiaSemana = 1, HorarioEntrada = new TimeOnly(9, 0) } }));
        Assert.Throws<BadRequestException>(() => UserService.HorariosDiaDesde(new[] { new HorarioDiaDto { DiaSemana = 7, Libre = true } }));
        Assert.Throws<BadRequestException>(() => UserService.HorariosDiaDesde(new[] { new HorarioDiaDto { DiaSemana = 1, Libre = true } }));
        var filas = UserService.HorariosDiaDesde(new[]
        {
            new HorarioDiaDto { DiaSemana = 0, Libre = true, HorarioEntrada = new TimeOnly(9, 0) },
            new HorarioDiaDto { DiaSemana = 1, HorarioEntrada = new TimeOnly(9, 0), HorarioSalida = new TimeOnly(13, 0) },
        });
        Assert.Equal(2, filas.Count);
        Assert.Null(filas[0].HorarioEntrada); // un día libre no guarda horas
    }

    [Fact]
    public async Task Listar_UsaElHorarioDelDiaYDevuelveLosDias()
    {
        await using var contexto = new ApiContext(new DbContextOptionsBuilder<ApiContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var sede = new Sede { Id = 1, Nombre = "PUNO" };
        var tipo = new TipoUsuario { Id = Roles.AsesorVentas, Nombre = "ASESOR" };
        contexto.AddRange(sede, tipo);
        Usuario Nuevo(int id) => new()
        {
            Id = id, Codigo = "U" + id, Contrasena = "x", SedeId = 1, Sede = sede, TipoId = tipo.Id, Tipo = tipo,
            HorarioEntrada = new TimeOnly(9, 0), HorarioSalida = new TimeOnly(13, 0),
            Persona = new Persona { Id = id, NombreCompleto = "PERSONA " + id },
        };
        var fijo = Nuevo(1);
        var rotativo = Nuevo(2);
        rotativo.HorariosDia = new() { Dia(DayOfWeek.Tuesday, 14, 22), Libre(DayOfWeek.Wednesday) };
        contexto.Usuarios.AddRange(fijo, rotativo);
        // Los dos marcaron su entrada el martes a las 08:55
        contexto.Asistencias.Add(new Asistencia { Id = 1, CreadorId = 1, ModificadorId = 1, SedeId = 1, Tipo = "entrada", FechaCreacion = A(Martes, 8, 55) });
        contexto.Asistencias.Add(new Asistencia { Id = 2, CreadorId = 2, ModificadorId = 2, SedeId = 1, Tipo = "entrada", FechaCreacion = A(Martes, 8, 55) });
        await contexto.SaveChangesAsync();

        var lista = await new UserService(contexto, null!).Listar(A(Martes, 10));

        Assert.Equal(EstadoTurno.Activo, lista!.Single(u => u.Id == 1).EstadoTurno);
        // El martes el rotativo entra a las 14: a las 10 está fuera de su horario
        var r = lista.Single(u => u.Id == 2);
        Assert.Equal(EstadoTurno.Inactivo, r.EstadoTurno);
        Assert.Equal(EstadoTurno.MotivoFueraDeHorario, r.MotivoTurno);
        Assert.Equal(new[] { 2, 3 }, r.HorariosDia.Select(d => d.DiaSemana));
        Assert.True(r.HorariosDia[1].Libre);
        Assert.Empty(lista.Single(u => u.Id == 1).HorariosDia);
    }

    [Fact]
    public async Task BloqueoDeIngreso_DiaLibre()
    {
        await using var contexto = new ApiContext(new DbContextOptionsBuilder<ApiContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        contexto.Usuarios.Add(new Usuario
        {
            Id = 1, Contrasena = "x", TipoId = Roles.AsesorVentas,
            HorarioEntrada = new TimeOnly(9, 0), HorarioSalida = new TimeOnly(13, 0),
            HorariosDia = new() { Libre(DayOfWeek.Sunday) },
        });
        await contexto.SaveChangesAsync();
        var servicio = new UserService(contexto, null!);

        Assert.Contains("día libre", await servicio.BloqueoDeIngreso(1, A(Domingo, 10)));
        Assert.Null(await servicio.BloqueoDeIngreso(1, A(Lunes, 10)));
    }
}
