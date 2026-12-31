using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using proy_back_Qbd.Exceptions;
using Proy_back_QBD.Dto.Clinica;
using Proy_back_QBD.Integraciones;
using Proy_back_QBD.Models.Clinica;
using Proy_back_QBD.Security;
using Proy_back_QBD.Services.AppMedico;
using Proy_back_QBD.Services.Clinica;

namespace Proy_back_QBD.Controllers
{
    /// <summary>Lo que se puede hacer sin sesión: ver médicos y horas, registrarse e ingresar.</summary>
    [ApiController, Route("api/clinica"), AllowAnonymous]
    public class ClinicaPublicoController : ControllerBase
    {
        private readonly ClinicaCuentas _cuentas;
        private readonly ClinicaCitas _citas;
        private readonly ILimiteConsultas _limite;

        public ClinicaPublicoController(ClinicaCuentas cuentas, ClinicaCitas citas, ILimiteConsultas limite) => (_cuentas, _citas, _limite) = (cuentas, citas, limite);

        // Detrás del proxy la IP es compartida: el ingreso se limita por documento
        private void Limitar(string accion, string? clave = null)
        {
            if (!_limite.Permitir($"clinica-{accion}:{clave ?? HttpContext.Connection.RemoteIpAddress?.ToString()}"))
                throw new BadRequestException("Hay muchos intentos en este momento. Espera un minuto.");
        }

        [HttpGet("medicos")]
        public async Task<IActionResult> Medicos() => Ok(await _citas.MedicosPublicos());

        /// <summary>Horas libres. Sin cmp: consulta general (todas las de los médicos disponibles).</summary>
        [HttpGet("horas")]
        public async Task<IActionResult> Horas([FromQuery] string? cmp, [FromQuery] int? sedeId, [FromQuery] DateOnly? desde, [FromQuery] int dias = 14) =>
            Ok(await _citas.Horas(cmp, sedeId, desde, dias, soloPublicos: true));

        /// <summary>Reserva sin cuenta: documento, nombre y celular.</summary>
        [HttpPost("citas")]
        public async Task<IActionResult> Reservar([FromBody] CitaSinCuentaReq req) { Limitar("cita"); return Ok(await _citas.ReservarSinCuenta(req)); }

        [HttpPost("paciente/registro")]
        public async Task<IActionResult> Registro([FromBody] PacienteRegistroReq req) { Limitar("registro"); return await _cuentas.Registrar(req) is { } s ? Ok(s) : Accepted(new { confirmarCorreo = true }); }

        [HttpPost("paciente/login")]
        public async Task<IActionResult> LoginPaciente([FromBody] ClinicaLoginReq req) { Limitar("login", req.Documento); return Ok(await _cuentas.LoginPaciente(req)); }

        /// <summary>«Olvidé mi contraseña»: responde lo mismo exista o no la cuenta.</summary>
        [HttpPost("paciente/recuperar")]
        public async Task<IActionResult> Recuperar([FromBody] RecuperarReq req) { Limitar("recuperar"); await _cuentas.PedirEnlace(req); return NoContent(); }

        [HttpPost("paciente/nueva-clave")]
        public async Task<IActionResult> NuevaClave([FromBody] NuevaClaveReq req) { Limitar("nueva-clave"); await _cuentas.NuevaClave(req); return NoContent(); }

        [HttpPost("asistente/login")]
        public async Task<IActionResult> LoginAsistente([FromBody] ClinicaLoginReq req) { Limitar("login", req.Documento); return Ok(await _cuentas.LoginAsistente(req)); }
    }

    /// <summary>Paciente con sesión: sus citas y su historia.</summary>
    [ApiController, Route("api/clinica/paciente"), Authorize(Policy = ClinicaTokens.PoliticaPaciente)]
    public class ClinicaPacienteController : ControllerBase
    {
        private readonly ClinicaCuentas _cuentas;
        private readonly ClinicaCitas _citas;
        private readonly ClinicaHistorias _historias;

        public ClinicaPacienteController(ClinicaCuentas cuentas, ClinicaCitas citas, ClinicaHistorias historias) => (_cuentas, _citas, _historias) = (cuentas, citas, historias);

        private Task<ClinicaPaciente> Yo() => _cuentas.SesionPaciente(ClinicaTokens.Id(User, ClinicaTokens.TipoPaciente), AppMedicoTokens.Version(User));

        [HttpGet("perfil")]
        public async Task<IActionResult> Perfil() => Ok(ClinicaCuentas.Perfil(await Yo()));

        [HttpPut("perfil")]
        public async Task<IActionResult> Editar([FromBody] PacienteEditarReq req) =>
            await _cuentas.EditarPaciente(await Yo(), req) is { } p ? Ok(p) : Accepted(new { confirmarCorreo = true });

        [HttpPost("contrasena")]
        public async Task<IActionResult> Contrasena([FromBody] ClinicaClaveReq req) => Ok(await _cuentas.CambiarClavePaciente(await Yo(), req));

        [HttpGet("citas")]
        public async Task<IActionResult> Citas() => Ok(await _citas.CitasDe(await Yo()));

        [HttpPost("citas")]
        public async Task<IActionResult> Reservar([FromBody] CitaCrearReq req) => Ok(await _citas.Reservar(await Yo(), req));

        [HttpPost("citas/{id:int}/cancelar")]
        public async Task<IActionResult> Cancelar(int id) => Ok(await _citas.CancelarPropia(await Yo(), id));

        [HttpGet("historia")]
        public async Task<IActionResult> Historia() => Ok(await _historias.HistoriaPropia(await Yo()));

        /// <summary>Pide a QBD que prepare una receta suya.</summary>
        [HttpPost("recetas/{id:int}/pedir")]
        public async Task<IActionResult> Pedir(int id, [FromQuery] int sedeId) => Ok(await _historias.PedirPropia(await Yo(), id, sedeId));
    }

    /// <summary>Médico (con su token del portal) y asistente. Lo clínico lo exige el servicio: solo el médico.</summary>
    [ApiController, Route("api/clinica/profesional"), Authorize(Policy = ClinicaTokens.PoliticaProfesional)]
    public class ClinicaProfesionalController : ControllerBase, IAsyncActionFilter
    {
        private readonly ClinicaCuentas _cuentas;
        private readonly ClinicaCitas _citas;
        private readonly ClinicaHistorias _historias;
        private readonly ILimiteConsultas _limite;
        private Profesional _yo = null!;

        public ClinicaProfesionalController(ClinicaCuentas cuentas, ClinicaCitas citas, ClinicaHistorias historias, ILimiteConsultas limite) =>
            (_cuentas, _citas, _historias, _limite) = (cuentas, citas, historias, limite);

        private int AsistenteId => ClinicaTokens.Id(User, ClinicaTokens.TipoAsistente);
        private SesionMedico Sesion => new(AppMedicoTokens.AccesoId(User), AppMedicoTokens.Version(User));

        /// <summary>Resuelve quién es antes de cada acción (y corta si la sesión ya no vale).</summary>
        [NonAction]
        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            if (AsistenteId > 0)
            {
                var a = await _cuentas.SesionAsistente(AsistenteId, AppMedicoTokens.Version(User));
                _yo = new Profesional(a.Cmp, true, a.Id);
            }
            else _yo = await _cuentas.SesionMedico(Sesion.AccesoId, Sesion.Version);
            await next();
        }

        private string MiCmpComoMedico()
        {
            if (_yo.EsAsistente) throw new BadRequestException("Solo el médico administra a sus asistentes.");
            return _yo.Cmp;
        }

        // ----- Asistente -----
        private Task<ClinicaAsistente> Asistente() => _cuentas.SesionAsistente(AsistenteId, AppMedicoTokens.Version(User));

        [HttpGet("asistente")]
        public async Task<IActionResult> PerfilAsistente() => Ok(await _cuentas.Perfil(await Asistente()));

        [HttpPost("asistente/contrasena")]
        public async Task<IActionResult> ContrasenaAsistente([FromBody] ClinicaClaveReq req) => Ok(await _cuentas.CambiarClaveAsistente(await Asistente(), req));

        // ----- Agenda y citas -----
        [HttpGet("agenda")]
        public async Task<IActionResult> Agenda() => Ok(await _citas.Agenda(_yo.Cmp, conInicial: true));

        [HttpPut("agenda/tipos")]
        public async Task<IActionResult> GuardarTipos([FromBody] List<TipoCitaDto> req) => Ok(await _citas.GuardarTipos(_yo.Cmp, req));

        [HttpPut("agenda")]
        public async Task<IActionResult> GuardarAgenda([FromBody] AgendaDto req) => Ok(await _citas.GuardarAgenda(_yo.Cmp, req));

        [HttpGet("horas")]
        public async Task<IActionResult> Horas([FromQuery] DateOnly? desde, [FromQuery] int dias = 14) =>
            Ok(await _citas.Horas(_yo.Cmp, null, desde, dias, soloPublicos: false, conInicial: true));

        [HttpGet("citas")]
        public async Task<IActionResult> Citas([FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta) => Ok(await _citas.Citas(_yo.Cmp, desde, hasta));

        [HttpPost("citas")]
        public async Task<IActionResult> Reservar([FromBody] CitaAgendaReq req) => Ok(await _citas.Registrar(_yo.Cmp, req));

        /// <summary>Datos de la cita, y fecha y hora si se mueve.</summary>
        [HttpPut("citas/{id:int}")]
        public async Task<IActionResult> EditarCita(int id, [FromBody] CitaEditarReq req) => Ok(await _citas.Editar(_yo.Cmp, id, req));

        [HttpPost("agenda/bloqueo")]
        public async Task<IActionResult> Bloquear([FromBody] BloqueoReq req) => Ok(await _citas.Bloquear(_yo.Cmp, req));

        [HttpPatch("citas/{id:int}")]
        public async Task<IActionResult> Estado(int id, [FromBody] CitaEstadoReq req) => Ok(await _citas.CambiarEstado(id, _yo.Cmp, req));

        [HttpPost("citas/{id:int}/repetir")]
        public async Task<IActionResult> Repetir(int id, [FromBody] RepetirReq req) => Ok(await _citas.Repetir(_yo.Cmp, id, req));

        [HttpPost("citas/{id:int}/cancelar-futuras")]
        public async Task<IActionResult> CancelarFuturas(int id, [FromBody] MotivoReq req) => Ok(await _citas.CancelarFuturas(_yo.Cmp, id, req));

        [HttpPost("agenda/cancelar-dia")]
        public async Task<IActionResult> CancelarDia([FromBody] CancelarDiaReq req) => Ok(await _citas.CancelarDia(_yo.Cmp, req));

        [HttpGet("agenda/notas")]
        public async Task<IActionResult> Notas([FromQuery] DateOnly desde, [FromQuery] DateOnly hasta) => Ok(await _citas.Notas(_yo.Cmp, desde, hasta));

        [HttpPut("agenda/nota")]
        public async Task<IActionResult> GuardarNota([FromBody] NotaDiaDto req) => Ok(await _citas.GuardarNota(_yo.Cmp, req));

        // ----- Ficha del paciente -----
        [HttpGet("pacientes/{id:int}/ficha")]
        public async Task<IActionResult> Ficha(int id) => Ok(await _citas.Ficha(_yo.Cmp, id));

        [HttpPut("pacientes/{id:int}/ficha")]
        public async Task<IActionResult> GuardarFicha(int id, [FromBody] FichaReq req) => Ok(await _citas.GuardarFicha(_yo.Cmp, id, req));

        // ----- Pacientes -----
        [HttpGet("pacientes")]
        public async Task<IActionResult> Pacientes([FromQuery] string? texto) => Ok(await _cuentas.Pacientes(texto, _yo.Cmp));

        /// <summary>Pacientes de Gestión de Pedidos en las sedes del médico, para darles una cita. Por POST: el texto no queda en la URL.</summary>
        [HttpPost("pacientes/sede")]
        public async Task<IActionResult> PacientesDeSede([FromBody] TextoBuscarReq req)
        {
            if (!_limite.Permitir($"clinica-sede:{_yo.EsAsistente}:{_yo.CuentaId}")) throw new BadRequestException("Demasiadas búsquedas. Espera un minuto.");
            return Ok(await _citas.PacientesDeSede(_yo.Cmp, req.Texto));
        }

        /// <summary>Documento y teléfono del paciente de la sede que se eligió en la búsqueda.</summary>
        [HttpGet("pacientes/sede/{id:int}")]
        public async Task<IActionResult> PacienteElegido(int id)
        {
            if (!_limite.Permitir($"clinica-elegido:{_yo.EsAsistente}:{_yo.CuentaId}")) throw new BadRequestException("Demasiadas consultas. Espera un minuto.");
            return Ok(await _citas.PacienteDeSede(_yo.Cmp, id));
        }

        [HttpPost("pacientes/documento")]
        public async Task<IActionResult> PorDocumento([FromBody] ClinicaLoginReq req)
        {
            if (!_limite.Permitir($"clinica-doc:{_yo.EsAsistente}:{_yo.CuentaId}")) throw new BadRequestException("Demasiadas búsquedas. Espera un minuto.");
            return Ok(new { nombre = await _citas.NombrePorDocumento(req.Documento) });
        }

        [HttpPost("pacientes/{id:int}/verificar")]
        public async Task<IActionResult> Verificar(int id) => Ok(await _cuentas.Verificar(id, _yo.Cmp));

        // ----- Historia y recetas (solo médico) -----
        [HttpGet("pacientes/{id:int}/historia")]
        public async Task<IActionResult> Historia(int id) => Ok(await _historias.Historia(_yo, id));

        [HttpPut("pacientes/{id:int}/antecedentes")]
        public async Task<IActionResult> Antecedentes(int id, [FromBody] AntecedentesReq req) { await _historias.GuardarAntecedentes(_yo, id, req); return Ok(await _historias.Historia(_yo, id)); }

        [HttpPost("atenciones")]
        public async Task<IActionResult> Atender([FromBody] AtencionReq req) => Ok(new { id = await _historias.Atender(_yo, req) });

        [HttpPut("atenciones/{id:int}")]
        public async Task<IActionResult> EditarAtencion(int id, [FromBody] AtencionReq req) { await _historias.EditarAtencion(_yo, id, req); return Ok(new { id }); }

        [HttpPost("recetas")]
        public async Task<IActionResult> Recetar([FromBody] RecetaReq req) => Ok(await _historias.Recetar(_yo, Sesion, req));

        [HttpPost("recetas/{id:int}/enviar")]
        public async Task<IActionResult> Enviar(int id, [FromQuery] int sedeId) => Ok(await _historias.Enviar(_yo, Sesion, id, sedeId));

        [HttpPost("recetas/{id:int}/anular")]
        public async Task<IActionResult> AnularReceta(int id) => Ok(await _historias.Anular(_yo, id));

        // ----- Asistentes (solo médico) -----
        [HttpGet("asistentes")]
        public async Task<IActionResult> Asistentes() => Ok(await _cuentas.Asistentes(MiCmpComoMedico()));

        [HttpPost("asistentes")]
        public async Task<IActionResult> CrearAsistente([FromBody] AsistenteCrearReq req) => Ok(await _cuentas.CrearAsistente(MiCmpComoMedico(), req));

        [HttpPost("asistentes/{id:int}/contrasena")]
        public async Task<IActionResult> RestablecerAsistente(int id) => Ok(await _cuentas.RestablecerAsistente(MiCmpComoMedico(), id));

        [HttpPatch("asistentes/{id:int}/activo")]
        public async Task<IActionResult> ActivarAsistente(int id, [FromQuery] bool valor) => Ok(await _cuentas.ActivarAsistente(MiCmpComoMedico(), id, valor));
    }

    /// <summary>Equipo QBD (token del sistema). Módulo Clínica del sistema: citas, cobros, caja, horarios y cuentas. NO ve historias clínicas ni recetas.</summary>
    [ApiController, Route("api/clinica/admin"), Authorize(Policy = Roles.PoliticaClinica)]
    public class ClinicaAdminController : ControllerBase
    {
        private readonly ClinicaCuentas _cuentas;
        private readonly ClinicaCitas _citas;

        public ClinicaAdminController(ClinicaCuentas cuentas, ClinicaCitas citas) => (_cuentas, _citas) = (cuentas, citas);

        private static string Cmp(string cmp) => AppMedicoReglas.NormalizarCmp(cmp);
        private UsuarioQbd Yo => new(JwtTokens.UsuarioId(User), User.FindFirst("nombre")?.Value);

        [HttpGet("citas")]
        public async Task<IActionResult> Citas([FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, [FromQuery] int? sedeId, [FromQuery] string? cmp, [FromQuery] string? estado) =>
            Ok(await _citas.Citas(string.IsNullOrWhiteSpace(cmp) ? null : Cmp(cmp), desde, hasta, sedeId, estado));

        [HttpPost("citas")]
        public async Task<IActionResult> Registrar([FromBody] CitaAgendaReq req) => Ok(await _citas.RegistrarQbd(req, Yo));

        /// <summary>Cambia la fecha, la hora o el lugar; lo pagado se mantiene.</summary>
        [HttpPut("citas/{id:int}/hora")]
        public async Task<IActionResult> Mover(int id, [FromBody] MoverCitaReq req) => Ok(await _citas.Mover(id, req));

        [HttpGet("tipos")]
        public async Task<IActionResult> Tipos([FromQuery] string? cmp) => Ok(await _citas.TiposQbd(cmp));

        // ----- Cobro: adelanto → saldo → ingreso a la consulta -----
        [HttpGet("citas/{id:int}/cobro")]
        public async Task<IActionResult> Cobro(int id) => Ok(await _citas.Cobro(id));

        [HttpPut("citas/{id:int}/importe")]
        public async Task<IActionResult> Importe(int id, [FromBody] ImporteReq req) => Ok(await _citas.CambiarImporte(id, req));

        [HttpPost("citas/{id:int}/pagos")]
        public async Task<IActionResult> Pagar(int id, [FromBody] PagoReq req) => Ok(await _citas.Pagar(id, req, Yo));

        [HttpPost("pagos/{id:int}/anular")]
        public async Task<IActionResult> AnularPago(int id, [FromBody] MotivoReq req) => Ok(await _citas.AnularPago(id, req, Yo));

        [HttpPost("citas/{id:int}/ingreso")]
        public async Task<IActionResult> Ingresar(int id) => Ok(await _citas.Ingresar(id));

        [HttpGet("caja")]
        public async Task<IActionResult> Caja([FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta) => Ok(await _citas.Caja(desde, hasta));

        [HttpPatch("citas/{id:int}")]
        public async Task<IActionResult> Estado(int id, [FromBody] CitaEstadoReq req) => Ok(await _citas.CambiarEstado(id, null, req));

        /// <summary>Todos los del directorio, tengan o no acceso al portal.</summary>
        [HttpGet("medicos")]
        public async Task<IActionResult> Medicos() => Ok(await _citas.DirectorioMedicos());

        /// <summary>Pacientes del directorio de una sede, por páginas.</summary>
        [HttpGet("sedes/{sedeId:int}/pacientes")]
        public async Task<IActionResult> PacientesDeSede(int sedeId, [FromQuery] string? texto, [FromQuery] int pagina = 1) => Ok(await _citas.PacientesDeSedeQbd(sedeId, texto, pagina));

        [HttpGet("medicos/{cmp}/agenda")]
        public async Task<IActionResult> Agenda(string cmp) => Ok(await _citas.Agenda(Cmp(cmp)));

        [HttpPut("medicos/{cmp}/agenda")]
        public async Task<IActionResult> GuardarAgenda(string cmp, [FromBody] AgendaDto req) => Ok(await _citas.GuardarAgenda(Cmp(cmp), req, personal: true));

        [HttpGet("medicos/{cmp}/asistentes")]
        public async Task<IActionResult> Asistentes(string cmp) => Ok(await _cuentas.Asistentes(Cmp(cmp)));

        [HttpPost("medicos/{cmp}/asistentes")]
        public async Task<IActionResult> CrearAsistente(string cmp, [FromBody] AsistenteCrearReq req) => Ok(await _cuentas.CrearAsistente(Cmp(cmp), req));

        [HttpPost("medicos/{cmp}/asistentes/{id:int}/contrasena")]
        public async Task<IActionResult> RestablecerAsistente(string cmp, int id) => Ok(await _cuentas.RestablecerAsistente(Cmp(cmp), id));

        [HttpPatch("medicos/{cmp}/asistentes/{id:int}/activo")]
        public async Task<IActionResult> ActivarAsistente(string cmp, int id, [FromQuery] bool valor) => Ok(await _cuentas.ActivarAsistente(Cmp(cmp), id, valor));

        [HttpGet("pacientes")]
        public async Task<IActionResult> Pacientes([FromQuery] string? texto) => Ok(await _cuentas.Pacientes(texto, null));

        [HttpPost("pacientes/{id:int}/verificar")]
        public async Task<IActionResult> Verificar(int id) => Ok(await _cuentas.Verificar(id, null));

        [HttpPost("pacientes/{id:int}/contrasena")]
        public async Task<IActionResult> RestablecerPaciente(int id) => Ok(await _cuentas.RestablecerPaciente(id));

        [HttpPatch("pacientes/{id:int}/activo")]
        public async Task<IActionResult> ActivarPaciente(int id, [FromQuery] bool valor) => Ok(await _cuentas.ActivarPaciente(id, valor));
    }
}
