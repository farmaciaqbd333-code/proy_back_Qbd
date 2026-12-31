using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using proy_back_Qbd.Exceptions;
using Proy_back_QBD.Data;
using Proy_back_QBD.Dto.Clinica;
using Proy_back_QBD.Integraciones;
using Proy_back_QBD.Models;
using Proy_back_QBD.Models.AppMedico;
using Proy_back_QBD.Models.Clinica;
using Proy_back_QBD.Security;
using Proy_back_QBD.Services;
using Proy_back_QBD.Services.AppMedico;
using Proy_back_QBD.Services.Clinica;
using Xunit;

namespace Proy_Back_QBD.Tests;

/// <summary>Módulo Clínica: horario, citas, cuentas, historia clínica y recetas.</summary>
public class ClinicaModuloTests
{
    private const string Ana = "91379", Luis = "24669";
    private static readonly SesionMedico SesionAna = new(1, 1);
    private static readonly Profesional MedicoAna = new(Ana, false, 1), MedicoLuis = new(Luis, false, 2);
    private static DateOnly Manana => DateOnly.FromDateTime(EstadoTurno.AhoraLima()).AddDays(1);

    private sealed record Entorno(ApiContext Ctx, ClinicaCuentas Cuentas, ClinicaCitas Citas, ClinicaHistorias Historias);

    private static async Task<Entorno> Crear()
    {
        var ctx = new ApiContext(new DbContextOptionsBuilder<ApiContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        ctx.Sedes.Add(new Sede { Id = 1, Nombre = "CENTRAL" });
        ctx.Especialidads.Add(new Especialidad { Id = 1, Nombre = "DERMATOLOGIA" });
        ctx.Personas.AddRange(new Persona { Id = 1, NombreCompleto = "ANA PEREZ " }, new Persona { Id = 2, NombreCompleto = "LUIS ROJAS" });
        ctx.Medicos.AddRange(
            new Medico { Id = 10, Cmp = "091379", SedeId = 1, PersonaId = 1, EspecialidadId = 1, CreadorId = 1, ModificadorId = 1 },
            new Medico { Id = 20, Cmp = "24669", SedeId = 1, PersonaId = 2, EspecialidadId = 1, CreadorId = 1, ModificadorId = 1 });
        ctx.MedicoAccesos.AddRange(new MedicoAcceso { Id = 1, Cmp = Ana, Activo = true, VersionToken = 1 }, new MedicoAcceso { Id = 2, Cmp = Luis, Activo = true, VersionToken = 1 });
        ctx.ListaPrecios.AddRange(new ListaPrecio { Id = 1, Producto = "CREMA A", CodigoA = "A1", PrecioA = 27m }, new ListaPrecio { Id = 2, Producto = "NO ASIGNADA", PrecioA = 5m });
        ctx.MedicoProductoAsignados.Add(new MedicoProductoAsignado { ListaPrecioId = 1, MedicoId = 10, Cmp = Ana });
        await ctx.SaveChangesAsync();
        var jwt = Options.Create(new JwtOptions { Secret = "clave-de-pruebas-de-al-menos-32-caracteres!!" });
        return new Entorno(ctx, new ClinicaCuentas(ctx, jwt), new ClinicaCitas(ctx), new ClinicaHistorias(ctx, new AppMedicoService(ctx, jwt)));
    }

    /// <summary>Atiende todos los días de 9 a 10 en consultas de 30 minutos: dos horas por día.</summary>
    private static AgendaDto Agenda(bool activa = true) => new()
    {
        Activa = activa, DuracionMin = 30,
        Horario = Enumerable.Range(0, 7).Select(d => new HorarioTramoDto { DiaSemana = d, Desde = new(9, 0), Hasta = new(10, 0), SedeId = 1 }).ToList(),
    };

    private static async Task<ClinicaPaciente> Paciente(Entorno e, string doc = "12345678")
    {
        await e.Cuentas.Registrar(new PacienteRegistroReq { Documento = doc, Nombre = "Rosa Quispe", Telefono = "987654321", Contrasena = "secreta1", Acepta = true });
        return await e.Ctx.ClinicaPacientes.SingleAsync(p => p.Documento == doc);
    }

    private static CitaCrearReq Pedir(string? cmp, int hora = 9, int minuto = 0) => new() { Cmp = cmp, Fecha = Manana, Hora = new(hora, minuto), SedeId = 1 };

    [Fact]
    public async Task Reserva_OcupaLaHora_YSoloMuestraMedicosConAgendaAbierta()
    {
        var e = await Crear();
        await e.Citas.GuardarAgenda(Ana, Agenda());
        await e.Citas.GuardarAgenda(Luis, Agenda(activa: false));
        Assert.Equal(new[] { Ana }, (await e.Citas.MedicosPublicos()).Select(m => m.Cmp));

        var cita = await e.Citas.Reservar(await Paciente(e), Pedir("091379"));
        Assert.Equal(("ANA PEREZ", "RESERVADA", "Sede CENTRAL"), (cita.Medico, cita.Estado, cita.Lugar));
        var dia = (await e.Citas.Horas(Ana, null, Manana, 1, true)).Single();
        Assert.Equal(new TimeOnly(9, 30), Assert.Single(dia.Horas).Hora);

        var otro = await Paciente(e, "87654321");
        await Assert.ThrowsAsync<BadRequestException>(() => e.Citas.Reservar(otro, Pedir(Ana)));
        await Assert.ThrowsAsync<BadRequestException>(() => e.Citas.Reservar(otro, Pedir(Luis)));       // agenda cerrada
        await Assert.ThrowsAsync<BadRequestException>(() => e.Citas.Reservar(otro, Pedir(Ana, 9, 10))); // fuera de turno
    }

    [Fact]
    public async Task ConsultaGeneral_ReparteEntreMedicosLibres()
    {
        var e = await Crear();
        await e.Citas.GuardarAgenda(Ana, Agenda());
        await e.Citas.GuardarAgenda(Luis, Agenda());
        var c1 = await e.Citas.Reservar(await Paciente(e, "11111111"), Pedir(null));
        var c2 = await e.Citas.Reservar(await Paciente(e, "22222222"), Pedir(null));
        Assert.True(c1.EsGeneral);
        Assert.NotEqual(c1.Cmp, c2.Cmp);
        var tercero = await Paciente(e, "33333333");
        await Assert.ThrowsAsync<BadRequestException>(() => e.Citas.Reservar(tercero, Pedir(null)));
    }

    [Fact]
    public async Task Cancelar_LiberaLaHora_YDiaBloqueadoNoOfreceHoras()
    {
        var e = await Crear();
        await e.Citas.GuardarAgenda(Ana, Agenda());
        var p = await Paciente(e);
        var cita = await e.Citas.Reservar(p, Pedir(Ana));
        await Assert.ThrowsAsync<BadRequestException>(() => e.Citas.Reservar(p, Pedir(null))); // ya tiene cita a esa hora
        await e.Citas.CancelarPropia(p, cita.Id);
        Assert.Equal(2, (await e.Citas.Horas(Ana, null, Manana, 1, true)).Single().Horas.Count);
        await Assert.ThrowsAsync<BadRequestException>(() => e.Citas.CancelarPropia(p, cita.Id));

        var conBloqueo = Agenda();
        conBloqueo.Bloqueos.Add(Manana);
        await e.Citas.GuardarAgenda(Ana, conBloqueo);
        Assert.Empty(await e.Citas.Horas(Ana, null, Manana, 1, true));
    }

    [Fact]
    public async Task Horario_ConTurnosCruzados_SeRechaza()
    {
        var e = await Crear();
        var a = Agenda();
        a.Horario.Add(new HorarioTramoDto { DiaSemana = 1, Desde = new(9, 30), Hasta = new(11, 0) });
        await Assert.ThrowsAsync<BadRequestException>(() => e.Citas.GuardarAgenda(Ana, a));
    }

    [Fact]
    public async Task Historia_CadaMedicoVeSoloLoSuyo_YElPacienteSinNotasPrivadasYVerificado()
    {
        var e = await Crear();
        var hoy = Manana.AddDays(-1);
        var p = await Paciente(e);
        // Cita de hoy, ya registrada
        e.Ctx.ClinicaCitas.Add(new ClinicaCita { Id = 1, PacienteId = p.Id, Cmp = Ana, Fecha = hoy, Hora = new(8, 0), DuracionMin = 30, Estado = EstadosCita.Confirmada });
        await e.Ctx.SaveChangesAsync();

        await e.Historias.Atender(MedicoAna, new AtencionReq { PacienteId = p.Id, CitaId = 1, Motivo = "Acné", Diagnostico = "Acné leve", NotasPrivadas = "reservado" });
        Assert.Equal(EstadosCita.Atendida, (await e.Ctx.ClinicaCitas.SingleAsync()).Estado);
        Assert.Equal("reservado", (await e.Historias.Historia(MedicoAna, p.Id)).Atenciones.Single().NotasPrivadas);

        // Otro médico y la asistente no entran
        await Assert.ThrowsAsync<NotFoundException>(() => e.Historias.Historia(MedicoLuis, p.Id));
        await Assert.ThrowsAsync<BadRequestException>(() => e.Historias.Historia(new Profesional(Ana, true, 5), p.Id));

        // El paciente, solo cuando vieron su documento
        await Assert.ThrowsAsync<BadRequestException>(() => e.Historias.HistoriaPropia(p));
        await Assert.ThrowsAsync<NotFoundException>(() => e.Cuentas.Verificar(p.Id, Luis));
        await e.Cuentas.Verificar(p.Id, Ana);
        var propia = (await e.Historias.HistoriaPropia(p)).Atenciones.Single();
        Assert.Equal("Acné leve", propia.Diagnostico);
        Assert.Null(propia.NotasPrivadas);
        Assert.False(propia.Editable);

        // Pasadas 24 horas no se altera
        var a = await e.Ctx.ClinicaAtenciones.SingleAsync();
        a.Fecha = a.Fecha.AddHours(-25);
        await e.Ctx.SaveChangesAsync();
        await Assert.ThrowsAsync<BadRequestException>(() => e.Historias.EditarAtencion(MedicoAna, a.Id, new AtencionReq { Motivo = "x", Diagnostico = "y" }));
    }

    [Fact]
    public async Task Receta_ManualYProductoAsignado_SeEnviaUnaVezAQbd()
    {
        var e = await Crear();
        await e.Citas.GuardarAgenda(Ana, Agenda());
        var p = await Paciente(e);
        await e.Citas.Reservar(p, Pedir(Ana));

        RecetaReq Con(params RecetaItemDto[] items) => new() { PacienteId = p.Id, Items = items.ToList() };
        await Assert.ThrowsAsync<BadRequestException>(() => e.Historias.Recetar(MedicoAna, SesionAna, Con(new RecetaItemDto { ProductoId = 2 }))); // no asignado
        await Assert.ThrowsAsync<BadRequestException>(() => e.Historias.Recetar(MedicoAna, SesionAna, Con(new RecetaItemDto { Descripcion = " " })));

        var r = await e.Historias.Recetar(MedicoAna, SesionAna, Con(
            new RecetaItemDto { Descripcion = "Ácido azelaico 15% crema", Cantidad = 2, FormaFarmaceutica = "Crema", Contenido = 30, Um = "G", ZonaAplicacion = "Rostro" },
            new RecetaItemDto { ProductoId = 1, Descripcion = "nombre falso" }));
        Assert.Equal(new[] { "Ácido azelaico 15% crema", "CREMA A" }, r.Items.Select(i => i.Descripcion));

        var enviada = await e.Historias.Enviar(MedicoAna, SesionAna, r.Id, 1);
        Assert.Equal("PENDIENTE", enviada.PedidoEstado);
        var pedido = await e.Ctx.PedidosMedico.Include(x => x.Detalles).SingleAsync();
        Assert.Equal(27m, pedido.Total);
        var manual = pedido.Detalles.Single(d => d.ListaPrecioId == null);
        Assert.Equal(("Ácido azelaico 15% crema", 2, "Crema · 30 G · Zona: Rostro"), (manual.Producto, manual.Cantidad, manual.Observacion));
        await Assert.ThrowsAsync<BadRequestException>(() => e.Historias.Enviar(MedicoAna, SesionAna, r.Id, 1));
        await Assert.ThrowsAsync<BadRequestException>(() => e.Historias.Anular(MedicoAna, r.Id));
    }

    [Fact]
    public async Task PacientePideSuReceta_SinPreciosDelMedico_UnaVez_YSoloLaSuya()
    {
        var e = await Crear();
        await e.Citas.GuardarAgenda(Ana, Agenda());
        var p = await Paciente(e);
        await e.Citas.Reservar(p, Pedir(Ana));
        var r = await e.Historias.Recetar(MedicoAna, SesionAna, new RecetaReq { PacienteId = p.Id, Items = new() { new RecetaItemDto { ProductoId = 1 } } });

        await Assert.ThrowsAsync<BadRequestException>(() => e.Historias.PedirPropia(p, r.Id, 1)); // sin verificar
        await e.Cuentas.Verificar(p.Id, Ana);
        var otro = await Paciente(e, "87654321");
        otro.Verificado = true;
        await Assert.ThrowsAsync<NotFoundException>(() => e.Historias.PedirPropia(otro, r.Id, 1));

        Assert.Equal("PENDIENTE", (await e.Historias.PedirPropia(p, r.Id, 1)).PedidoEstado);
        var pedido = await e.Ctx.PedidosMedico.Include(x => x.Detalles).SingleAsync();
        Assert.Equal((0m, "CREMA A"), (pedido.Total, pedido.Detalles.Single().Producto));
        Assert.StartsWith("PEDIDO DEL PACIENTE", pedido.Observacion);
        Assert.Contains("987654321", pedido.Observacion);
        await Assert.ThrowsAsync<BadRequestException>(() => e.Historias.PedirPropia(p, r.Id, 1));
        await Assert.ThrowsAsync<BadRequestException>(() => e.Historias.Enviar(MedicoAna, SesionAna, r.Id, 1));
    }

    private static CitaSinCuentaReq SinCuenta(string doc, int minuto = 0, string nombre = "Juan Mamani", string tel = "912345678") => new()
    {
        Cmp = Ana, Fecha = Manana, Hora = new(9, minuto), SedeId = 1, Documento = doc, Nombre = nombre, Telefono = tel, Acepta = true,
    };

    [Fact]
    public async Task ReservaSinCuenta_PorConfirmar_YUnaPendientePorDocumento()
    {
        var e = await Crear();
        await e.Citas.GuardarAgenda(Ana, Agenda());
        var sinAceptar = SinCuenta("44444444");
        sinAceptar.Acepta = false;
        await Assert.ThrowsAsync<BadRequestException>(() => e.Citas.ReservarSinCuenta(sinAceptar));

        Assert.Equal("ANA PEREZ", (await e.Citas.ReservarSinCuenta(SinCuenta("44444444"))).Medico);
        var c = await e.Ctx.ClinicaCitas.Include(x => x.Paciente).SingleAsync();
        Assert.Equal(("RESERVADA", "SIN CUENTA", "JUAN MAMANI"), (c.Estado, c.Origen, c.Paciente!.Nombre));
        await Assert.ThrowsAsync<BadRequestException>(() => e.Citas.ReservarSinCuenta(SinCuenta("44444444", 30)));

        // Quien se registre después con ese documento no ve la cita hasta que comprueben quién es
        var p = await Paciente(e, "44444444");
        Assert.Empty(await e.Citas.CitasDe(p));
        await e.Cuentas.Verificar(p.Id, Ana);
        Assert.Single(await e.Citas.CitasDe(p));
    }

    [Fact]
    public async Task ReservaSinCuenta_NoUsaCuentasAjenas_NiCambiaDatosRegistrados()
    {
        var e = await Crear();
        await e.Citas.GuardarAgenda(Ana, Agenda());
        await Paciente(e, "55555555");
        await Assert.ThrowsAsync<BadRequestException>(() => e.Citas.ReservarSinCuenta(SinCuenta("55555555")));

        e.Ctx.ClinicaPacientes.Add(new ClinicaPaciente { Documento = "66666666", Nombre = "MARIA REAL", Telefono = "999888777" });
        await e.Ctx.SaveChangesAsync();
        await e.Citas.ReservarSinCuenta(SinCuenta("66666666", nombre: "Otra Persona"));
        var c = await e.Ctx.ClinicaCitas.Include(x => x.Paciente).SingleAsync();
        Assert.Equal(("MARIA REAL", "999888777"), (c.Paciente!.Nombre, c.Paciente.Telefono));
        Assert.Contains("OTRA PERSONA, cel. 912345678", c.Motivo);
    }

    private sealed class CorreoFalso : ICorreo
    {
        public bool EstaConfigurado { get; init; } = true;
        public string Web => "https://web.test";
        public List<(string Para, string Html, string Texto)> Enviados { get; } = new();
        public bool Permitido { get; set; } = true;
        public bool Enviar(string clave, string para, string asunto, string html, string texto)
        {
            if (Permitido) Enviados.Add((para, html, texto));
            return Permitido;
        }
        public string UltimoCodigo => System.Text.RegularExpressions.Regex.Match(Enviados[^1].Texto, "\\d{6}").Value;
    }

    [Fact]
    public async Task Correo_SeConfirmaConCodigo_AlRegistrarseYAlCambiarlo()
    {
        var e = await Crear();
        var jwt = Options.Create(new JwtOptions { Secret = "clave-de-pruebas-de-al-menos-32-caracteres!!" });
        var correo = new CorreoFalso();
        var codigos = new CodigosCorreo();
        // Cada petición crea su propio servicio; los códigos son compartidos
        ClinicaCuentas Cuentas() => new(e.Ctx, jwt, correo, codigos);
        PacienteRegistroReq Req(string? codigo = null, string? mail = "Rosa@Correo.com", string doc = "12345678") =>
            new() { Documento = doc, Nombre = "Rosa Quispe", Telefono = "987654321", Contrasena = "secreta1", Acepta = true, Correo = mail, Codigo = codigo };

        // Sin código: solo se envía, no se crea nada
        Assert.Null(await Cuentas().Registrar(Req()));
        Assert.Equal("rosa@correo.com", Assert.Single(correo.Enviados).Para);
        Assert.Empty(await e.Ctx.ClinicaPacientes.ToListAsync());

        // Pedirlo de nuevo enseguida no envía otro y el anterior sigue valiendo; otro documento no puede usarlo
        correo.Permitido = false;
        Assert.Null(await Cuentas().Registrar(Req()));
        await Assert.ThrowsAsync<BadRequestException>(() => Cuentas().Registrar(Req(doc: "87654321")));
        await Assert.ThrowsAsync<BadRequestException>(() => Cuentas().Registrar(Req(correo.UltimoCodigo, doc: "87654321")));
        await Assert.ThrowsAsync<BadRequestException>(() => Cuentas().Registrar(Req(correo.UltimoCodigo, "otro@correo.com")));
        await Assert.ThrowsAsync<BadRequestException>(() => Cuentas().Registrar(Req("abc")));
        Assert.Empty(await e.Ctx.ClinicaPacientes.ToListAsync());

        var s = await Cuentas().Registrar(Req(correo.UltimoCodigo));
        Assert.Equal("rosa@correo.com", s!.Paciente!.Correo);
        var p = await e.Ctx.ClinicaPacientes.SingleAsync();

        // Mi cuenta: el celular solo no pide código; un correo nuevo sí, y no guarda nada hasta confirmarlo
        correo.Permitido = true;
        Assert.NotNull(await Cuentas().EditarPaciente(p, new PacienteEditarReq { Telefono = "911111111", Correo = "rosa@correo.com" }));
        Assert.Single(correo.Enviados);
        Assert.Null(await Cuentas().EditarPaciente(p, new PacienteEditarReq { Telefono = "922222222", Correo = "nuevo@correo.com" }));
        Assert.Equal(("911111111", "rosa@correo.com"), (p.Telefono, p.Correo));
        var cambio = await Cuentas().EditarPaciente(p, new PacienteEditarReq { Telefono = "922222222", Correo = "nuevo@correo.com", Codigo = correo.UltimoCodigo });
        Assert.Equal(("922222222", "nuevo@correo.com"), (cambio!.Telefono, cambio.Correo));

        // Sin correo no hay nada que confirmar; y si no se pueden enviar correos, no se impide el registro
        Assert.NotNull(await Cuentas().Registrar(Req(mail: null, doc: "11111111")));
        Assert.NotNull(await new ClinicaCuentas(e.Ctx, jwt, new CorreoFalso { EstaConfigurado = false }).Registrar(Req(doc: "22222222")));
    }

    [Fact]
    public void CodigosCorreo_VencenSeAnulanYSirvenUnaVez()
    {
        var c = new CodigosCorreo();
        var t = DateTime.UtcNow;
        c.Guardar("1", "a@b.com", "012345", t);
        Assert.False(c.Usar("1", "a@b.com", "012345", t.AddMinutes(16)));
        Assert.True(c.Usar("1", "a@b.com", " 012345 ", t.AddMinutes(14)));
        Assert.False(c.Usar("1", "a@b.com", "012345", t.AddMinutes(14)));

        c.Guardar("1", "a@b.com", "012345", t);
        for (var i = 0; i < CodigosCorreo.MaxIntentos; i++) Assert.False(c.Usar("1", "a@b.com", "999999", t));
        Assert.False(c.Usar("1", "a@b.com", "012345", t));
        Assert.False(c.HayVigente("1", "a@b.com", t));
        Assert.Matches("^\\d{6}$", CodigosCorreo.Generar());

        for (var i = 0; i < CodigosCorreo.MaxPorDocumento; i++) { Assert.True(c.PuedePedir("9", t)); c.Guardar("9", $"x{i}@b.com", "111111", t); }
        Assert.False(c.PuedePedir("9", t));
        Assert.True(c.PuedePedir("8", t));
        Assert.True(c.PuedePedir("9", t.AddHours(25)));
    }

    [Fact]
    public async Task OlvideMiContrasena_EnlaceDeUnSoloUso_SinRevelarCuentasNiDatos()
    {
        var e = await Crear();
        var jwt = Options.Create(new JwtOptions { Secret = "clave-de-pruebas-de-al-menos-32-caracteres!!" });
        var correo = new CorreoFalso();
        var cuentas = new ClinicaCuentas(e.Ctx, jwt, correo);
        var p = await Paciente(e);
        await cuentas.PedirEnlace(new RecuperarReq { Documento = "99999999" }); // no existe
        await cuentas.PedirEnlace(new RecuperarReq { Documento = "12345678" }); // sin correo
        Assert.Empty(correo.Enviados);

        p.Correo = "rosa@correo.com";
        p.Verificado = true;
        await e.Ctx.SaveChangesAsync();
        await cuentas.PedirEnlace(new RecuperarReq { Documento = "12345678" });
        var m = Assert.Single(correo.Enviados);
        Assert.Equal("rosa@correo.com", m.Para);
        Assert.DoesNotContain("12345678", m.Html + m.Texto);
        Assert.DoesNotContain("ROSA", (m.Html + m.Texto).ToUpperInvariant());
        var token = System.Text.RegularExpressions.Regex.Match(m.Texto, "https://web.test/clinica/nueva-clave#(\\S+)").Groups[1].Value;

        await Assert.ThrowsAsync<BadRequestException>(() => cuentas.NuevaClave(new NuevaClaveReq { Token = token, Contrasena = "123" }));
        await Assert.ThrowsAsync<BadRequestException>(() => cuentas.NuevaClave(new NuevaClaveReq { Token = token + "x", Contrasena = "nueva123" }));
        // El token de una sesión no sirve como enlace
        var sesion = await cuentas.LoginPaciente(new ClinicaLoginReq { Documento = "12345678", Contrasena = "secreta1" });
        await Assert.ThrowsAsync<BadRequestException>(() => cuentas.NuevaClave(new NuevaClaveReq { Token = sesion.Token, Contrasena = "nueva123" }));

        await cuentas.NuevaClave(new NuevaClaveReq { Token = token, Contrasena = "nueva123" });
        await Assert.ThrowsAsync<BadRequestException>(() => cuentas.NuevaClave(new NuevaClaveReq { Token = token, Contrasena = "otra1234" }));
        await Assert.ThrowsAsync<NoAutorizadoException>(() => cuentas.LoginPaciente(new ClinicaLoginReq { Documento = "12345678", Contrasena = "secreta1" }));
        Assert.True((await cuentas.LoginPaciente(new ClinicaLoginReq { Documento = "12345678", Contrasena = "nueva123" })).Paciente!.Verificado);

        var sinCorreo = new ClinicaCuentas(e.Ctx, jwt, new CorreoFalso { EstaConfigurado = false });
        await Assert.ThrowsAsync<BadRequestException>(() => sinCorreo.PedirEnlace(new RecuperarReq { Documento = "12345678" }));
    }

    private sealed class HttpFalso : HttpMessageHandler, IHttpClientFactory
    {
        public System.Net.HttpStatusCode Codigo = System.Net.HttpStatusCode.OK;
        public string? Cuerpo;
        public HttpRequestMessage? Pedido;
        public HttpClient CreateClient(string name) => new(this, false);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            (Pedido, Cuerpo) = (r, await r.Content!.ReadAsStringAsync(ct));
            return new HttpResponseMessage(Codigo);
        }
    }

    [Fact]
    public async Task CorreoResend_FormatoYLimites()
    {
        var http = new HttpFalso();
        var c = new CorreoResend(http, Options.Create(new CorreoOptions { ApiKey = "clave" }), Microsoft.Extensions.Logging.Abstractions.NullLogger<CorreoResend>.Instance);
        Assert.True(await c.EnviarAsync("k", "a@b.com", "Asunto", "<p>x</p>", "x"));
        Assert.Equal(("https://api.resend.com/emails", "Bearer clave"), (http.Pedido!.RequestUri!.ToString(), http.Pedido.Headers.Authorization!.ToString()));
        Assert.NotEmpty(http.Pedido.Headers.UserAgent);
        using var j = System.Text.Json.JsonDocument.Parse(http.Cuerpo!);
        Assert.Equal("a@b.com", j.RootElement.GetProperty("to")[0].GetString());
        Assert.Contains("@qbdfm.com", j.RootElement.GetProperty("from").GetString());
        http.Codigo = System.Net.HttpStatusCode.Forbidden;
        Assert.False(await c.EnviarAsync("k", "a@b.com", "Asunto", "x", "x"));

        var t = DateTime.UtcNow;
        Assert.True(c.Permitir("p", t));
        Assert.False(c.Permitir("p", t.AddMinutes(1)));
        for (var i = 1; i < 5; i++) Assert.True(c.Permitir("p", t.AddMinutes(3 * i)));
        Assert.False(c.Permitir("p", t.AddHours(5)));
        Assert.True(c.Permitir("p", t.AddHours(25)));
    }

    [Fact]
    public async Task Cuentas_DocumentoRepetido_Bloqueo_YAsistenteSinMedico()
    {
        var e = await Crear();
        await Paciente(e);
        await Assert.ThrowsAsync<BadRequestException>(() => Paciente(e));
        for (int i = 0; i < AppMedicoReglas.MaxIntentos; i++)
            await Assert.ThrowsAsync<NoAutorizadoException>(() => e.Cuentas.LoginPaciente(new ClinicaLoginReq { Documento = "12345678", Contrasena = "mala" }));
        await Assert.ThrowsAsync<NoAutorizadoException>(() => e.Cuentas.LoginPaciente(new ClinicaLoginReq { Documento = "12345678", Contrasena = "secreta1" }));

        var clave = await e.Cuentas.CrearAsistente(Ana, new AsistenteCrearReq { Documento = "44444444", Nombre = "Eva" });
        await Assert.ThrowsAsync<BadRequestException>(() => e.Cuentas.CrearAsistente(Luis, new AsistenteCrearReq { Documento = "44444444", Nombre = "Eva" }));
        await Assert.ThrowsAsync<NotFoundException>(() => e.Cuentas.RestablecerAsistente(Luis, clave.Id));
        var login = new ClinicaLoginReq { Documento = "44444444", Contrasena = clave.ContrasenaTemporal };
        Assert.Equal("ANA PEREZ", (await e.Cuentas.LoginAsistente(login)).Asistente!.Medico);
        (await e.Ctx.MedicoAccesos.SingleAsync(a => a.Cmp == Ana)).Activo = false;
        await e.Ctx.SaveChangesAsync();
        await Assert.ThrowsAsync<NoAutorizadoException>(() => e.Cuentas.LoginAsistente(login));
    }

    [Fact]
    public async Task RegistroSobrePacienteDelConsultorio_NoRevelaCitasNiQuedaVerificado()
    {
        var e = await Crear();
        await e.Citas.GuardarAgenda(Ana, Agenda());
        await e.Citas.Registrar(Ana, new CitaAgendaReq { Documento = "12345678", Nombre = "Rosa", Fecha = Manana, Hora = new(9, 0), SedeId = 1 });
        var p = await Paciente(e);
        Assert.False(p.Verificado);
        Assert.Empty(await e.Citas.CitasDe(p));
        await e.Cuentas.Verificar(p.Id, Ana);
        Assert.Single(await e.Citas.CitasDe(p));
    }

    [Fact]
    public async Task AgendaDelConsultorio_RegistraMueveYBloquea()
    {
        var e = await Crear();
        await e.Citas.GuardarAgenda(Ana, Agenda()); // 9 a 10, cada 30 min
        CitaAgendaReq Req(string doc, int h, int m, bool especial = false, int? dur = null) =>
            new() { Documento = doc, Nombre = "Eva Luna", Telefono = "987654321", FechaNacimiento = new(1990, 5, 2), Fecha = Manana, Hora = new(h, m), SedeId = 1, HoraEspecial = especial, DuracionMin = dur, Tipo = "Control", Valor = 80.555m, Motivo = "Revisión" };
        Task Falla(Func<Task> f) => Assert.ThrowsAsync<BadRequestException>(f);

        var c = await e.Citas.Registrar(Ana, Req("11111111", 9, 0));
        Assert.Equal(("CONFIRMADA", "Control", 80.56m, 30), (c.Estado, c.Tipo, c.Valor, c.DuracionMin));
        Assert.Equal(new DateOnly(1990, 5, 2), (await e.Ctx.ClinicaPacientes.SingleAsync()).FechaNacimiento);

        await Falla(() => e.Citas.Registrar(Ana, Req("22222222", 9, 0)));                 // ocupada
        await Falla(() => e.Citas.Registrar(Ana, Req("22222222", 9, 15)));                // se cruza
        await Falla(() => e.Citas.Registrar(Ana, Req("22222222", 18, 0)));                // fuera de horario
        await Falla(() => e.Citas.Registrar(Luis, Req("11111111", 9, 0, true)));          // el paciente está ocupado
        await Falla(() => e.Citas.Registrar(Ana, Req("22222222", 23, 45, true, 30)));     // pasa de medianoche
        var ayer = Req("22222222", 9, 0, true); ayer.Fecha = Manana.AddDays(-2);
        await Falla(() => e.Citas.Registrar(Ana, ayer));
        var tipo = Req("22222222", 9, 30); tipo.Tipo = "Otro";
        await Falla(() => e.Citas.Registrar(Ana, tipo));
        var noche = await e.Citas.Registrar(Ana, Req("22222222", 18, 0, true, 45));
        Assert.Equal(45, noche.DuracionMin);

        // Mover: a la hora de otra no; a una libre sí, y la anterior queda disponible
        await Falla(() => e.Citas.Editar(Ana, c.Id, new CitaEditarReq { Fecha = Manana, Hora = new(18, 30), SedeId = 1, HoraEspecial = true }));
        await Assert.ThrowsAsync<NotFoundException>(() => e.Citas.Editar(Luis, c.Id, new CitaEditarReq()));
        var movida = await e.Citas.Editar(Ana, c.Id, new CitaEditarReq { Fecha = Manana, Hora = new(9, 30), SedeId = 1, Tipo = "Urgencia", Valor = 100 });
        Assert.Equal((new TimeOnly(9, 30), "Urgencia", 100m), (movida.Hora, movida.Tipo, movida.Valor));
        Assert.Equal(new TimeOnly(9, 0), Assert.Single((await e.Citas.Horas(Ana, null, Manana, 1, false)).Single().Horas).Hora);
        // Alargarla dentro de su misma hora sí se puede si no se cruza
        Assert.Equal(60, (await e.Citas.Editar(Ana, c.Id, new CitaEditarReq { DuracionMin = 60 })).DuracionMin);

        // Día bloqueado: solo con hora especial
        Assert.Contains(Manana, (await e.Citas.Bloquear(Ana, new BloqueoReq { Fecha = Manana, Bloquear = true })).Bloqueos);
        await Falla(() => e.Citas.Registrar(Ana, Req("33333333", 9, 0)));
        Assert.Empty((await e.Citas.Bloquear(Ana, new BloqueoReq { Fecha = Manana, Bloquear = false })).Bloqueos);
        Assert.Equal("RESERVADA", (await e.Citas.Registrar(Ana, new CitaAgendaReq { Documento = "33333333", Nombre = "Leo", Fecha = Manana, Hora = new(9, 0), SedeId = 1, PorConfirmar = true })).Estado);

        // El paciente no ve el precio
        var p = await e.Ctx.ClinicaPacientes.SingleAsync(x => x.Documento == "11111111");
        p.Verificado = true;
        Assert.Null(Assert.Single(await e.Citas.CitasDe(p)).Valor);
        await e.Citas.CambiarEstado(c.Id, Ana, new CitaEstadoReq { Estado = "CANCELADA", Respuesta = "x" });
        await Falla(() => e.Citas.Editar(Ana, c.Id, new CitaEditarReq()));
    }

    // ===================== PostgreSQL =====================

    private static ApiContext Postgres(AppMedicoTests.SinFilas filas) => new(new DbContextOptionsBuilder<ApiContext>()
        .UseNpgsql("Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x").AddInterceptors(new AppMedicoTests.SinBase(), filas).Options);

    [Fact]
    public async Task Consultas_SeTraducenASqlDePostgres()
    {
        var filas = new AppMedicoTests.SinFilas();
        using var ctx = Postgres(filas);
        var jwt = Options.Create(new JwtOptions { Secret = "clave-de-pruebas-de-al-menos-32-caracteres!!" });
        var cuentas = new ClinicaCuentas(ctx, jwt);
        var citas = new ClinicaCitas(ctx);
        var historias = new ClinicaHistorias(ctx, new AppMedicoService(ctx, jwt));
        var p = new ClinicaPaciente { Id = 1, Verificado = true };

        // La base simulada no devuelve filas: solo importa que ninguna consulta sea intraducible
        async Task Probar(Func<Task> f)
        {
            try { await f(); }
            catch (Exception ex) { Assert.DoesNotContain("could not be translated", ex.ToString()); }
        }
        await Probar(() => cuentas.Pacientes("ROSA 123", Ana));
        await Probar(() => cuentas.Asistentes(Ana));
        await Probar(() => cuentas.LoginPaciente(new ClinicaLoginReq { Documento = "12345678", Contrasena = "x" }));
        await Probar(() => cuentas.Verificar(1, Ana));
        await Probar(() => citas.Medicos());
        await Probar(() => citas.Agenda(Ana));
        await Probar(() => citas.Horas(Ana, 1, null, 14, false));
        await Probar(() => citas.Horas(null, null, null, 14, true));
        await Probar(() => citas.Citas(Ana, null, null, 1, "RESERVADA"));
        await Probar(() => citas.CitasDe(p));
        await Probar(() => citas.CancelarPropia(p, 1));
        await Probar(() => citas.CambiarEstado(1, Ana, new CitaEstadoReq { Estado = "CONFIRMADA" }));
        await Probar(() => citas.Reservar(p, Pedir(Ana)));
        await Probar(() => citas.Registrar(Ana, new CitaAgendaReq { Documento = "12345678", Nombre = "Rosa", Fecha = Manana, Hora = new(9, 0), SedeId = 1 }));
        await Probar(() => citas.Registrar(Ana, new CitaAgendaReq { PacienteSedeId = 1, Fecha = Manana, Hora = new(9, 0), SedeId = 1 }));
        await Probar(() => citas.PacientesDeSede(Ana, "rosa"));
        await Probar(() => citas.DirectorioMedicos());
        await Probar(() => citas.PacientesDeSedeQbd(1, "rosa", 2));
        await Probar(() => citas.PacientesDeSedeQbd(1, "1234", 1));
        await Probar(() => citas.RegistrarQbd(new CitaAgendaReq { Cmp = "SINCMP5", PacienteSedeId = 1, Tipo = "Control", Valor = 5, Fecha = Manana, Hora = new(9, 0) }, new(7, "X")));
        await Probar(() => citas.TiposQbd(Ana));
        await Probar(() => citas.Cobro(1));
        await Probar(() => citas.AnularPago(1, new MotivoReq { Motivo = "x" }, new(7, "X")));
        await Probar(() => citas.Caja(null, null));
        await Probar(() => citas.Editar(Ana, 1, new CitaEditarReq { Fecha = Manana, Hora = new(9, 0), SedeId = 1 }));
        await Probar(() => citas.Bloquear(Ana, new BloqueoReq { Fecha = Manana, Bloquear = true }));
        await Probar(() => citas.Ficha(Ana, 1));
        await Probar(() => citas.GuardarTipos(Ana, new() { new() { Nombre = "Control", Color = "#000000" } }));
        await Probar(() => citas.GuardarFicha(Ana, 1, new FichaReq { Nombre = "Rosa" }));
        await Probar(() => citas.Repetir(Ana, 1, new RepetirReq { Fechas = new() { new() { Fecha = Manana, Hora = new(9, 0) } } }));
        await Probar(() => citas.CancelarFuturas(Ana, 1, new MotivoReq { Motivo = "x" }));
        await Probar(() => citas.CancelarDia(Ana, new CancelarDiaReq { Fecha = Manana, Motivo = "x", Bloquear = true }));
        await Probar(() => citas.Notas(Ana, Manana, Manana));
        await Probar(() => citas.GuardarNota(Ana, new NotaDiaDto { Fecha = Manana, Texto = "x" }));
        await Probar(() => historias.HistoriaPropia(p));
        await Probar(() => historias.Anular(MedicoAna, 1));
        foreach (var tabla in new[] { "clinica_paciente", "clinica_asistente", "clinica_cita", "clinica_horario", "clinica_agenda", "clinica_atencion", "clinica_receta" })
            Assert.Contains(filas.Sql, q => q.Contains(tabla));
    }

    [Fact]
    public async Task Consultorio_HorarioInicialTiposYAusencia()
    {
        var e = await Crear();
        Task Falla(Func<Task> f) => Assert.ThrowsAsync<BadRequestException>(f);
        var lunes = Manana;
        while (lunes.DayOfWeek != DayOfWeek.Monday) lunes = lunes.AddDays(1);
        CitaAgendaReq Req(int h, string? tipo = null, int? dur = null) =>
            new() { Documento = "77777772", Nombre = "Eva Luna", Fecha = lunes, Hora = new(h, 0), Tipo = tipo, DuracionMin = dur };

        // Sin guardar nada ya puede registrar en el horario inicial; los pacientes y QBD no ven esas horas
        var a = await e.Citas.Agenda(Ana, conInicial: true);
        Assert.True(a.PorDefecto);
        Assert.Equal((12, 6), (a.Horario.Count, a.Tipos!.Count));
        Assert.Empty((await e.Citas.Agenda(Ana)).Horario);
        Assert.Empty(await e.Citas.Horas(Ana, null, lunes, 1, false));
        Assert.Empty(await e.Citas.Horas(Ana, null, lunes, 1, true));
        Assert.Equal(20, (await e.Citas.Horas(Ana, null, lunes, 1, false, conInicial: true)).Single().Horas.Count);
        await e.Citas.Registrar(Ana, Req(8));
        await Falla(() => e.Citas.Registrar(Ana, Req(13)));

        // Tipos propios
        var t = await e.Citas.GuardarTipos(Ana, new() { new() { Nombre = "Láser", Valor = 150, Periodos = 3, Color = "#AA00BB" }, new() { Nombre = "Control", Color = "#000000" } });
        Assert.Equal(("Láser", 150m, 3, "#aa00bb"), (t[0].Nombre, t[0].Valor, t[0].Periodos, t[0].Color));
        Assert.Equal(6, (await e.Citas.Agenda(Luis)).Tipos!.Count);
        var c = await e.Citas.Registrar(Ana, Req(9, "Láser", 90));
        Assert.Equal(90, c.DuracionMin);
        await Falla(() => e.Citas.Registrar(Ana, Req(11, "Urgencia")));
        foreach (var malo in new TipoCitaDto[] { new() { Nombre = "", Color = "#000000" }, new() { Nombre = "X", Color = "red" }, new() { Nombre = "X", Color = "#000000", Periodos = 9 }, new() { Nombre = "X", Color = "#000000", Valor = -1 } })
            await Falla(() => e.Citas.GuardarTipos(Ana, new() { malo }));
        await Falla(() => e.Citas.GuardarTipos(Ana, new() { new() { Nombre = "a", Color = "#000000" }, new() { Nombre = "A", Color = "#000000" } }));
        await Falla(() => e.Citas.GuardarTipos(Ana, new()));
        await e.Citas.GuardarTipos(Ana, new() { new() { Nombre = "Control", Color = "#000000" } });
        Assert.Equal("Láser", (await e.Citas.Editar(Ana, c.Id, new CitaEditarReq { Tipo = "Láser" })).Tipo); // conserva el suyo

        // Ausencia marcada por error
        var fila = e.Ctx.ClinicaCitas.Single(x => x.Id == c.Id);
        fila.Estado = EstadosCita.NoAsistio;
        await e.Ctx.SaveChangesAsync();
        await Falla(() => e.Citas.CambiarEstado(c.Id, null, new CitaEstadoReq { Estado = "CONFIRMADA" }));
        Assert.Equal("CONFIRMADA", (await e.Citas.CambiarEstado(c.Id, Ana, new CitaEstadoReq { Estado = "CONFIRMADA" })).Estado);
    }

    [Fact]
    public async Task PacientesDeSede_SeBuscanYSeCitan_SoloEnLasSedesDelMedico()
    {
        var e = await Crear();
        e.Ctx.Personas.AddRange(
            new Persona { Id = 50, NombreCompleto = " José Peña Díaz ", Dni = "40112233", Telefono = "999111222" },
            new Persona { Id = 51, NombreCompleto = "JOSE LEJANO", Dni = "40445566" },
            new Persona { Id = 52, NombreCompleto = "JOSEFA RELLENO", Dni = "11111111" },
            new Persona { Id = 53, NombreCompleto = "JOSE SIN DOCUMENTO", Dni = "767SN" });
        foreach (var (id, persona, sede) in new[] { (500, 50, 1), (501, 51, 2), (502, 52, 1), (503, 53, 1) })
            e.Ctx.Pacientes.Add(new Paciente { Id = id, PersonaId = persona, SedeId = sede, CreadorId = 1, ModificadorId = 1 });
        await e.Ctx.SaveChangesAsync();
        await e.Citas.GuardarAgenda(Ana, Agenda());
        async Task<int[]> Ids(string t) => (await e.Citas.PacientesDeSede(Ana, t)).Select(p => p.Id).ToArray();
        CitaAgendaReq Req(int paciente, int minuto = 0) => new() { PacienteSedeId = paciente, Fecha = Manana, Hora = new(9, minuto), SedeId = 1 };
        Task Falla(int paciente) => Assert.ThrowsAsync<BadRequestException>(() => e.Citas.Registrar(Ana, Req(paciente, 30)));

        Assert.Equal(new[] { 500, 502, 503 }, (await Ids("jose")).Order());                       // 501 es de otra sede
        Assert.Equal(new[] { 500 }, await Ids("pena jose"));
        Assert.Equal("•••••233", Assert.Single(await e.Citas.PacientesDeSede(Ana, "40112233")).Documento);
        foreach (var nada in new[] { "jo", "4011", "40445566", " " }) Assert.Empty(await Ids(nada));

        Assert.Equal(new PacienteElegidoRes("40112233", "José Peña Díaz", "999111222"), await e.Citas.PacienteDeSede(Ana, 500));
        await Assert.ThrowsAsync<BadRequestException>(() => e.Citas.PacienteDeSede(Ana, 501));   // de otra sede
        var cita = await e.Citas.Registrar(Ana, Req(500));
        Assert.Equal(("JOSÉ PEÑA DÍAZ", "40112233", "999111222"), (cita.Paciente, cita.Documento, cita.Telefono));
        Assert.Empty(await Ids("pena jose"));                                                      // ya está en su propia lista
        Assert.Single(await e.Cuentas.Pacientes("40112233", Ana));

        await Paciente(e, "11111111");                                                             // Rosa Quispe usa ese documento
        await Falla(502);
        await Falla(501);
        await Falla(503);
        Assert.Equal(1, await e.Ctx.ClinicaCitas.CountAsync());
    }

    [Fact]
    public async Task Consultorio_FichaRepetirNotasYCancelarDia()
    {
        var e = await Crear();
        await e.Citas.GuardarAgenda(Ana, Agenda());
        Task Falla(Func<Task> f) => Assert.ThrowsAsync<BadRequestException>(f);
        const string foto = "data:image/jpeg;base64,/9j/4AAQSkZJRg==";
        var c = await e.Citas.Registrar(Ana, new CitaAgendaReq
        {
            Documento = "77777771", Nombre = "Eva Luna", Telefono = "987654321", Correo = "Eva@x.com", Fecha = Manana, Hora = new(9, 0), SedeId = 1, Valor = 50, Tipo = "Control",
            Ficha = new FichaDatos { Sexo = "Femenino", Seguro = "EsSalud", Peso = 60.25m, Altura = 160, Foto = foto },
        });

        // Ficha: la ve su consultorio, no otro médico
        var f = await e.Citas.Ficha(Ana, c.PacienteId);
        Assert.True(f.DatosEditables);
        Assert.Equal(("Femenino", "EsSalud", 160, foto, "eva@x.com"), (f.Ficha.Sexo, f.Ficha.Seguro, f.Ficha.Altura, f.Ficha.Foto, f.Paciente.Correo));
        await Assert.ThrowsAsync<NotFoundException>(() => e.Citas.Ficha(Luis, c.PacienteId));
        FichaReq Req(FichaDatos d) => new() { Nombre = "Eva Luna Paz", Telefono = "987654322", Ficha = d };
        f = await e.Citas.GuardarFicha(Ana, c.PacienteId, Req(new() { Aviso = "Alérgica", Foto = foto }));
        Assert.Equal(("EVA LUNA PAZ", "Alérgica", (string?)null), (f.Paciente.Nombre, f.Ficha.Aviso, f.Ficha.Sexo));
        foreach (var malo in new FichaDatos[] { new() { Sexo = "X" }, new() { Peso = -1 }, new() { Altura = 900 }, new() { Foto = "data:image/svg+xml;base64,AAAA" }, new() { Foto = "data:image/jpeg;base64,AAAAAAAA" }, new() { Aviso = new string('a', 201) } })
            await Falla(() => e.Citas.GuardarFicha(Ana, c.PacienteId, Req(malo)));

        // Repetir: la segunda es el mismo día y hora; la tercera cae fuera del horario
        var semana = Manana.AddDays(7);
        var r = await e.Citas.Repetir(Ana, c.Id, new RepetirReq { Fechas = new() { new() { Fecha = semana, Hora = new(9, 0) }, new() { Fecha = semana, Hora = new(9, 0) }, new() { Fecha = semana, Hora = new(22, 0) } } });
        Assert.Equal((1, 2), (r.Creadas.Count, r.Omitidas.Count));
        Assert.Equal(("RESERVADA", 50m, "Control"), (r.Creadas[0].Estado, r.Creadas[0].Valor, r.Creadas[0].Tipo));
        await Falla(() => e.Citas.Repetir(Ana, c.Id, new RepetirReq()));
        await Assert.ThrowsAsync<NotFoundException>(() => e.Citas.Repetir(Luis, c.Id, new RepetirReq { Fechas = new() { new() { Fecha = semana, Hora = new(9, 0) } } }));

        await Falla(() => e.Citas.CancelarFuturas(Ana, c.Id, new MotivoReq()));
        Assert.Equal(r.Creadas[0].Id, Assert.Single(await e.Citas.CancelarFuturas(Ana, c.Id, new MotivoReq { Motivo = "Viaje" })).Id);

        // Nota del día
        await e.Citas.GuardarNota(Ana, new NotaDiaDto { Fecha = Manana, Texto = " Llamar " });
        Assert.Equal("Llamar", Assert.Single(await e.Citas.Notas(Ana, Manana, Manana)).Texto);
        Assert.Empty(await e.Citas.Notas(Luis, Manana, Manana));
        await e.Citas.GuardarNota(Ana, new NotaDiaDto { Fecha = Manana, Texto = "" });
        Assert.Empty(await e.Citas.Notas(Ana, Manana, Manana));

        // Cancelar el día y bloquearlo
        await Falla(() => e.Citas.CancelarDia(Ana, new CancelarDiaReq { Fecha = Manana }));
        Assert.DoesNotContain(Manana, (await e.Citas.Agenda(Ana)).Bloqueos);
        Assert.Equal("CANCELADA", Assert.Single(await e.Citas.CancelarDia(Ana, new CancelarDiaReq { Fecha = Manana, Motivo = "Emergencia", Bloquear = true })).Estado);
        Assert.Contains(Manana, (await e.Citas.Agenda(Ana)).Bloqueos);
    }

    [Fact]
    public async Task ModuloQbd_AdelantoSaldoYRecienIngresa()
    {
        var e = await Crear();
        var yo = new UsuarioQbd(7, "ELENA RECEPCION");
        // Un médico sin CMP en dos sedes y pacientes de dos sedes
        e.Ctx.Sedes.Add(new Sede { Id = 2, Nombre = "JULIACA" });
        e.Ctx.Personas.AddRange(new Persona { Id = 3, NombreCompleto = "LOURDES TIZON" }, new Persona { Id = 4, NombreCompleto = "JOSÉ PEÑA", Dni = "40112233", Telefono = "987654321" },
            new Persona { Id = 5, NombreCompleto = "OTRA SEDE", Dni = "40119999" });
        e.Ctx.Medicos.AddRange(new Medico { Id = 30, Cmp = "--", SedeId = 1, PersonaId = 3 }, new Medico { Id = 31, Cmp = "--", SedeId = 2, PersonaId = 3 });
        e.Ctx.Pacientes.AddRange(new Paciente { Id = 500, SedeId = 1, PersonaId = 4 }, new Paciente { Id = 501, SedeId = 2, PersonaId = 5 });
        await e.Ctx.SaveChangesAsync();
        Task Falla(Func<Task> f) => Assert.ThrowsAsync<BadRequestException>(f);

        var medicos = await e.Citas.DirectorioMedicos();
        Assert.Equal(new[] { (Ana, true), ("SINCMP30", false), (Luis, true) }, medicos.Select(m => (m.Cmp, m.Acceso)));
        Assert.Equal(new int?[] { 1, 2 }, medicos[1].Sedes);
        Assert.Equal(new[] { 500 }, (await e.Citas.PacientesDeSedeQbd(1, "", 1)).Pacientes.Select(p => p.Id));
        Assert.Equal(1, (await e.Citas.PacientesDeSedeQbd(1, "4011", 1)).Total);
        Assert.Equal(0, (await e.Citas.PacientesDeSedeQbd(2, "jose", 1)).Total);

        var hoy = Manana.AddDays(-1);
        CitaAgendaReq Req(string cmp, decimal? valor, DateOnly dia, int hora) =>
            new() { Cmp = cmp, PacienteSedeId = 500, Tipo = "Primera Consulta", Valor = valor, Fecha = dia, Hora = new(hora, 0), SedeId = 1, HoraEspecial = true };
        await Falla(() => e.Citas.RegistrarQbd(Req("99999", 100, hoy, 8), yo));
        await Falla(() => e.Citas.RegistrarQbd(Req(Ana, null, hoy, 8), yo));

        var c = await e.Citas.RegistrarQbd(Req("SINCMP30", 100, hoy, 8), yo);
        Assert.Equal(("RESERVADA", "LOURDES TIZON", "40112233", "ELENA RECEPCION", true), (c.Estado, c.Medico, c.Documento, c.Usuario, c.CobroQbd));
        await Falla(() => e.Citas.Ingresar(c.Id));                                                                       // sin adelanto
        await Falla(() => e.Citas.CambiarEstado(c.Id, null, new CitaEstadoReq { Estado = "CONFIRMADA" }));               // se confirma pagando
        await Falla(() => e.Citas.CambiarEstado(c.Id, null, new CitaEstadoReq { Estado = "ATENDIDA" }));
        await Falla(() => e.Citas.Pagar(c.Id, new PagoReq { Importe = 20, Modalidad = "Trueque" }, yo));
        await Falla(() => e.Citas.Pagar(c.Id, new PagoReq { Importe = 100.01m, Modalidad = "Yape" }, yo));
        await Falla(() => e.Citas.Pagar(c.Id, new PagoReq { Importe = 0, Modalidad = "Yape" }, yo));

        var cobro = await e.Citas.Pagar(c.Id, new PagoReq { Importe = 20, Modalidad = "Efectivo" }, yo);
        Assert.Equal(("CONFIRMADA", 20m), (cobro.Cita.Estado, cobro.Cita.Pagado));
        await Falla(() => e.Citas.Ingresar(c.Id));                                                                       // falta el saldo
        await Falla(() => e.Citas.CambiarImporte(c.Id, new ImporteReq { Valor = 10 }));                                  // menos de lo pagado
        cobro = await e.Citas.Pagar(c.Id, new PagoReq { Importe = 80, Modalidad = "Yape", Operacion = "123" }, yo);
        await Falla(() => e.Citas.Pagar(c.Id, new PagoReq { Importe = 1, Modalidad = "Yape" }, yo));
        await Falla(() => e.Citas.AnularPago(cobro.Pagos[1].Id, new MotivoReq(), yo));
        cobro = await e.Citas.AnularPago(cobro.Pagos[1].Id, new MotivoReq { Motivo = "Era Plin" }, yo);
        Assert.Equal(20m, cobro.Cita.Pagado);
        await Falla(() => e.Citas.Ingresar(c.Id));
        await e.Citas.Pagar(c.Id, new PagoReq { Importe = 80, Modalidad = "Plin" }, yo);
        Assert.NotNull((await e.Citas.Ingresar(c.Id)).Ingreso);
        await Falla(() => e.Citas.Ingresar(c.Id));
        Assert.Equal("ATENDIDA", (await e.Citas.CambiarEstado(c.Id, null, new CitaEstadoReq { Estado = "ATENDIDA" })).Estado);

        var caja = await e.Citas.Caja(hoy, hoy);
        Assert.Equal((3, 100m, "Primera Consulta"), (caja.Count, caja.Where(m => !m.Anulado).Sum(m => m.Importe), caja[0].TipoCita));
        Assert.Empty(await e.Citas.Caja(Manana, Manana));

        // El médico tampoco atiende ni cambia el valor si falta el pago; sus propias citas siguen igual
        var deAna = await e.Citas.RegistrarQbd(Req(Ana, 50, hoy, 10), yo);
        await Falla(() => e.Historias.Atender(MedicoAna, new AtencionReq { PacienteId = deAna.PacienteId, CitaId = deAna.Id, Motivo = "x", Diagnostico = "y" }));
        await Falla(() => e.Citas.Editar(Ana, deAna.Id, new CitaEditarReq { Tipo = deAna.Tipo, Valor = 0 }));
        await e.Citas.Pagar(deAna.Id, new PagoReq { Importe = 50, Modalidad = "Efectivo" }, yo);
        await e.Citas.Ingresar(deAna.Id);
        Assert.True(await e.Historias.Atender(MedicoAna, new AtencionReq { PacienteId = deAna.PacienteId, CitaId = deAna.Id, Motivo = "x", Diagnostico = "y" }) > 0);

        // Sin costo queda confirmada, pero no entra antes de su día
        var gratis = await e.Citas.RegistrarQbd(Req(Ana, 0, Manana, 9), yo);
        Assert.Equal("CONFIRMADA", gratis.Estado);
        await Falla(() => e.Citas.Ingresar(gratis.Id));

        // QBD pone el horario de quien no tiene portal, pero sin reservas web
        await Falla(() => e.Citas.GuardarAgenda("SINCMP30", Agenda(), personal: true));
        Assert.Equal(7, (await e.Citas.GuardarAgenda("SINCMP30", Agenda(activa: false), personal: true)).Horario.Count);
        Assert.True(e.Ctx.Model.FindEntityType(typeof(ClinicaCita))!.FindProperty(nameof(ClinicaCita.Pagado))!.IsConcurrencyToken);
    }

    [Fact]
    public async Task ModuloQbd_CambiaLaHoraSinPerderElPago()
    {
        var e = await Crear();
        var yo = new UsuarioQbd(7, "ELENA RECEPCION");
        await e.Citas.GuardarAgenda(Ana, Agenda());
        var hoy = Manana.AddDays(-1);
        Task Falla(Func<Task> f) => Assert.ThrowsAsync<BadRequestException>(f);
        Task<CitaRes> Registrar(string doc, string cmp, DateOnly dia, int hora, int min = 0) => e.Citas.RegistrarQbd(new()
        { Cmp = cmp, Documento = doc, Nombre = "Paciente " + doc, Tipo = "Control", Valor = 100, Fecha = dia, Hora = new(hora, min), SedeId = 1, HoraEspecial = true }, yo);
        MoverCitaReq A(DateOnly dia, int hora, int min = 0, bool especial = false, int? dura = null) => new() { Fecha = dia, Hora = new(hora, min), SedeId = 1, HoraEspecial = especial, DuracionMin = dura };

        var c = await Registrar("11111111", Ana, Manana, 9);
        await e.Citas.Pagar(c.Id, new PagoReq { Importe = 40, Modalidad = "Yape" }, yo);
        var otra = await Registrar("22222222", Ana, Manana, 9, 30);
        await Registrar("11111111", Luis, Manana.AddDays(1), 9);

        await Falla(() => e.Citas.Mover(c.Id, A(Manana, 9, 30)));                         // ocupada por otro paciente
        await Falla(() => e.Citas.Mover(c.Id, A(Manana.AddDays(1), 9)));                  // el paciente está con otro médico
        await Falla(() => e.Citas.Mover(c.Id, A(Manana, 20)));                            // fuera de horario sin pedirlo
        await Falla(() => e.Citas.Mover(c.Id, A(hoy.AddDays(-1), 9, especial: true)));    // ya pasó
        await Falla(() => e.Citas.Mover(c.Id, A(Manana, 23, 45, true)));                  // pasa la medianoche
        await Falla(() => e.Citas.Mover(c.Id, A(Manana, 9, dura: 45)));                   // más larga: pisa la siguiente

        var r = await e.Citas.Mover(c.Id, A(Manana, 9, 10, true, 15));                    // se cruza solo consigo misma
        Assert.Equal((c.Id, new TimeOnly(9, 10), 15), (r.Id, r.Hora, r.DuracionMin));
        r = await e.Citas.Mover(c.Id, A(hoy, 20, especial: true));
        Assert.Equal((hoy, new TimeOnly(20, 0), 15, "CONFIRMADA", 100m, 40m), (r.Fecha, r.Hora, r.DuracionMin, r.Estado, r.Valor!.Value, r.Pagado));
        Assert.Single((await e.Citas.Cobro(c.Id)).Pagos);
        await e.Citas.Mover(otra.Id, A(Manana, 9));                                       // su hora anterior quedó libre

        await e.Citas.Pagar(c.Id, new PagoReq { Importe = 60, Modalidad = "Yape" }, yo);
        await e.Citas.Ingresar(c.Id);
        await Falla(() => e.Citas.Mover(c.Id, A(Manana, 9, 30)));                         // ya ingresó
        await e.Citas.CambiarEstado(otra.Id, null, new CitaEstadoReq { Estado = "CANCELADA", Respuesta = "x" });
        await Falla(() => e.Citas.Mover(otra.Id, A(Manana, 9, 30)));
        await Assert.ThrowsAsync<NotFoundException>(() => e.Citas.Mover(9999, A(Manana, 9)));
    }

    [Fact]
    public void ModuloQbd_EntranAdminAsistenteClinicaYQuienTengaLaCasilla()
    {
        var tipo = typeof(Proy_back_QBD.Controllers.ClinicaAdminController);
        var permisos = tipo.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), true)
            .Concat(tipo.GetMethods().SelectMany(m => m.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), true)))
            .Cast<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>().Select(a => a.Policy).ToList();
        Assert.Equal(new[] { Roles.PoliticaClinica }, permisos);

        var clave = new string('x', 40);
        System.Security.Claims.ClaimsPrincipal Sesion(int rol, bool casilla, bool renovada)
        {
            var token = JwtTokens.Generar(new() { Id = 7, TipoId = rol, AccesoClinica = casilla }, clave).Token;
            var leer = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler();
            var user = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(leer.ReadJwtToken(token).Claims, "test"));
            return !renovada ? user : new(new System.Security.Claims.ClaimsIdentity(leer.ReadJwtToken(JwtTokens.Renovar(user, clave).Token).Claims, "test"));
        }
        foreach (var renovada in new[] { false, true })
        {
            Assert.True(Roles.PuedeEntrarClinica(Sesion(Roles.AsistenteClinica, false, renovada)));
            Assert.True(Roles.PuedeEntrarClinica(Sesion(Roles.AsesorVentas, true, renovada)));
            Assert.False(Roles.PuedeEntrarClinica(Sesion(Roles.AsesorVentas, false, renovada)));
            Assert.True(Roles.PuedeEntrarClinica(Sesion(Roles.Admin, false, renovada)));
        }
    }

    [Fact]
    public async Task Usuario_LaCasillaDeClinicaSeGuardaYNoSePierdeSiNoLlega()
    {
        using var ctx = new ApiContext(new DbContextOptionsBuilder<ApiContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        ctx.Usuarios.Add(new Usuario { Id = 7, Codigo = "ELE", Contrasena = "x", TipoId = Roles.AsesorVentas, IdGeneral = 1, Persona = new Persona { Id = 7, NombreCompleto = "ELENA PRUEBA" } });
        await ctx.SaveChangesAsync();
        var mapa = new AutoMapper.MapperConfiguration(c => c.AddMaps(typeof(UserService).Assembly)).CreateMapper();
        var servicio = new UserService(ctx, mapa);
        async Task<Usuario> Guardar(bool? casilla) => (await servicio.Actualizar(7, new() { TipoId = Roles.AsesorVentas, SedeId = 1, IdGeneral = 1, AccesoClinica = casilla, Persona = new() { NombreCompleto = "ELENA PRUEBA" } }))!;

        Assert.True((await Guardar(true)).AccesoClinica);
        Assert.True((await Guardar(null)).AccesoClinica);
        var ultimo = await Guardar(false);
        Assert.False(ultimo.AccesoClinica);
        Assert.Equal(1, ultimo.IdGeneral);
    }

    [Fact]
    public void Esquema_TieneTodasLasColumnasDelModelo()
    {
        var sql = Proy_back_QBD.Data.DatabaseStartupMigrator.SentenciasSql(Proy_back_QBD.Data.DatabaseStartupMigrator.LeerSqlEmbebido("clinica.sql"));
        using var ctx = Postgres(new AppMedicoTests.SinFilas());
        var tipos = ctx.Model.GetEntityTypes().Where(t => t.ClrType.Namespace == "Proy_back_QBD.Models.Clinica").ToList();
        Assert.Equal(13, tipos.Count);
        foreach (var t in tipos)
        {
            var crear = sql.Single(s => s.StartsWith($"CREATE TABLE IF NOT EXISTS {t.GetTableName()} ("));
            var columnas = crear.Split('\n').Skip(1).Select(l => l.Trim().Split(' ')[0]).Where(c => c.Length > 0 && c != ")").ToHashSet();
            Assert.Equal(t.GetProperties().Select(p => p.GetColumnName()).OrderBy(c => c, StringComparer.Ordinal), columnas.OrderBy(c => c, StringComparer.Ordinal));
        }
    }
}
