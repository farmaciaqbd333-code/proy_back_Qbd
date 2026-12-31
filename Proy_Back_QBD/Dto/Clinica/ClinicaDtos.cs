namespace Proy_back_QBD.Dto.Clinica
{
    // ---------- Cuentas ----------
    public class ClinicaLoginReq { public string? Documento { get; set; } public string? Contrasena { get; set; } }
    public class ClinicaClaveReq { public string? Actual { get; set; } public string? Nueva { get; set; } }

    public class RecuperarReq { public string? Documento { get; set; } }
    public class NuevaClaveReq { public string? Token { get; set; } public string? Contrasena { get; set; } }

    public class PacienteRegistroReq
    {
        public string? Documento { get; set; }
        public string? Nombre { get; set; }
        public DateOnly? FechaNacimiento { get; set; }
        public string? Telefono { get; set; }
        public string? Correo { get; set; }
        public string? Contrasena { get; set; }
        /// <summary>El que llegó al correo. Sin él, si hay correo, solo se envía el código.</summary>
        public string? Codigo { get; set; }
        /// <summary>Acepta el tratamiento de sus datos personales y de salud.</summary>
        public bool Acepta { get; set; }
    }

    public class PacienteEditarReq { public string? Telefono { get; set; } public string? Correo { get; set; } public string? Codigo { get; set; } }

    public class ClinicaSesionRes
    {
        public string Token { get; set; } = "";
        public DateTime Expira { get; set; }
        public PacientePerfilRes? Paciente { get; set; }
        public AsistentePerfilRes? Asistente { get; set; }
    }

    public class PacientePerfilRes
    {
        public int Id { get; set; }
        public string Documento { get; set; } = "";
        public string Nombre { get; set; } = "";
        public DateOnly? FechaNacimiento { get; set; }
        public string? Telefono { get; set; }
        public string? Correo { get; set; }
        /// <summary>false: aún no ve su historia clínica.</summary>
        public bool Verificado { get; set; }
        public bool DebeCambiarContrasena { get; set; }
    }

    public class AsistentePerfilRes
    {
        public int Id { get; set; }
        public string Documento { get; set; } = "";
        public string Nombre { get; set; } = "";
        public string? Telefono { get; set; }
        public bool DebeCambiarContrasena { get; set; }
        public bool Activo { get; set; }
        public DateTime? UltimoIngreso { get; set; }
        public string Cmp { get; set; } = "";
        public string Medico { get; set; } = "";
    }

    public class AsistenteCrearReq { public string? Documento { get; set; } public string? Nombre { get; set; } public string? Telefono { get; set; } }

    /// <summary>La contraseña temporal se muestra una sola vez.</summary>
    public class ClaveTemporalRes { public int Id { get; set; } public string ContrasenaTemporal { get; set; } = ""; }

    // ---------- Agenda ----------
    public class HorarioTramoDto { public int DiaSemana { get; set; } public TimeOnly Desde { get; set; } public TimeOnly Hasta { get; set; } public int? SedeId { get; set; } }

    public class AgendaDto
    {
        public bool Activa { get; set; }
        public int DuracionMin { get; set; } = 30;
        public List<HorarioTramoDto> Horario { get; set; } = new();
        /// <summary>Días que no atiende (de hoy en adelante).</summary>
        public List<DateOnly> Bloqueos { get; set; } = new();
        /// <summary>Solo de lectura: se guardan aparte (PUT agenda/tipos).</summary>
        public List<TipoCitaDto>? Tipos { get; set; }
        /// <summary>Solo de lectura. true: el médico aún no guarda su horario y se le muestra el inicial.</summary>
        public bool PorDefecto { get; set; }
    }

    public class TipoCitaDto
    {
        public string? Nombre { get; set; }
        public decimal? Valor { get; set; }
        public int Periodos { get; set; } = 1;
        public string? Color { get; set; }
    }

    public class MedicoClinicaRes
    {
        public string Cmp { get; set; } = "";
        public string Nombre { get; set; } = "";
        public string? Especialidad { get; set; }
        public string? FotoUrl { get; set; }
        public string? Presentacion { get; set; }
        public string? Consultorio { get; set; }
        public List<int?> Sedes { get; set; } = new();
        // Solo para el personal
        /// <summary>Tiene acceso activo al portal.</summary>
        public bool Acceso { get; set; }
        public bool Activa { get; set; }
        public int Tramos { get; set; }
        public int Asistentes { get; set; }
    }

    public class HoraLibreRes { public TimeOnly Hora { get; set; } public int? SedeId { get; set; } public string Lugar { get; set; } = ""; }
    public class DiaLibreRes { public DateOnly Fecha { get; set; } public List<HoraLibreRes> Horas { get; set; } = new(); }

    // ---------- Citas ----------
    public class CitaCrearReq
    {
        /// <summary>null = consulta general: se asigna un médico libre a esa hora.</summary>
        public string? Cmp { get; set; }
        public DateOnly Fecha { get; set; }
        public TimeOnly Hora { get; set; }
        public int? SedeId { get; set; }
        public string? Motivo { get; set; }
    }

    /// <summary>Cita que registra el consultorio o QBD para un paciente.</summary>
    public class CitaPacienteReq : CitaCrearReq
    {
        public string? Documento { get; set; }
        public string? Nombre { get; set; }
        public string? Telefono { get; set; }
    }

    /// <summary>Cita registrada desde la agenda del consultorio: elige el tipo, el precio y, si quiere, una hora fuera de su horario.</summary>
    public class CitaAgendaReq : CitaPacienteReq
    {
        /// <summary>Solo se guarda si el paciente es nuevo.</summary>
        public DateOnly? FechaNacimiento { get; set; }
        public string? Tipo { get; set; }
        public decimal? Valor { get; set; }
        /// <summary>null = la duración de la agenda.</summary>
        public int? DuracionMin { get; set; }
        /// <summary>Permite una hora fuera del horario o en un día bloqueado.</summary>
        public bool HoraEspecial { get; set; }
        /// <summary>Queda «por confirmar» en vez de confirmada.</summary>
        public bool PorConfirmar { get; set; }
        /// <summary>Solo se guarda si el paciente es nuevo.</summary>
        public string? Correo { get; set; }
        /// <summary>Solo se guarda si el consultorio aún no tiene ficha del paciente.</summary>
        public FichaDatos? Ficha { get; set; }
        /// <summary>Paciente elegido de los de la sede: el servidor toma de ahí el documento, el nombre y el teléfono.</summary>
        public int? PacienteSedeId { get; set; }
    }

    /// <summary>Paciente de la sede ya elegido para la cita, con el documento completo para comprobar que es él.</summary>
    public sealed record PacienteElegidoRes(string Documento, string Nombre, string? Telefono);

    public class TextoBuscarReq { public string? Texto { get; set; } }

    /// <summary>Cambios a una cita. Fecha y hora null = no se mueve.</summary>
    public class CitaEditarReq
    {
        public string? Tipo { get; set; }
        public decimal? Valor { get; set; }
        public string? Motivo { get; set; }
        public int? DuracionMin { get; set; }
        public DateOnly? Fecha { get; set; }
        public TimeOnly? Hora { get; set; }
        public int? SedeId { get; set; }
        public bool HoraEspecial { get; set; }
    }

    /// <summary>Datos que el consultorio anota del paciente.</summary>
    public class FichaDatos
    {
        public string? Telefono2 { get; set; }
        public string? Sexo { get; set; }
        public string? EstadoCivil { get; set; }
        public string? Profesion { get; set; }
        public string? Seguro { get; set; }
        public string? Credencial { get; set; }
        public string? Responsable { get; set; }
        public string? ResponsableDocumento { get; set; }
        public string? Procedencia { get; set; }
        public decimal? Peso { get; set; }
        public int? Altura { get; set; }
        public string? Direccion { get; set; }
        public string? Referencia { get; set; }
        public string? Distrito { get; set; }
        public string? Ciudad { get; set; }
        public string? Zona { get; set; }
        public string? Aviso { get; set; }
        public string? Info { get; set; }
        public string? Foto { get; set; }
    }

    /// <summary>Nombre, celular, correo y nacimiento solo se cambian si <see cref="FichaRes.DatosEditables"/>.</summary>
    public class FichaReq
    {
        public string? Nombre { get; set; }
        public string? Telefono { get; set; }
        public string? Correo { get; set; }
        public DateOnly? FechaNacimiento { get; set; }
        public FichaDatos Ficha { get; set; } = new();
    }

    public class FichaRes
    {
        public PacienteClinicaRes Paciente { get; set; } = new();
        /// <summary>false: el paciente tiene cuenta web (los cambia él) o también se atiende con otro médico.</summary>
        public bool DatosEditables { get; set; }
        public FichaDatos Ficha { get; set; } = new();
    }

    public class FechaHoraDto { public DateOnly Fecha { get; set; } public TimeOnly Hora { get; set; } }
    public class RepetirReq { public List<FechaHoraDto>? Fechas { get; set; } public bool HoraEspecial { get; set; } }
    public class OmitidaRes : FechaHoraDto { public string Motivo { get; set; } = ""; }
    public class RepetirRes { public List<CitaRes> Creadas { get; set; } = new(); public List<OmitidaRes> Omitidas { get; set; } = new(); }

    public class MotivoReq { public string? Motivo { get; set; } }
    public class CancelarDiaReq : MotivoReq { public DateOnly Fecha { get; set; } public bool Bloquear { get; set; } }
    public class NotaDiaDto { public DateOnly Fecha { get; set; } public string? Texto { get; set; } }

    public class BloqueoReq { public DateOnly Fecha { get; set; } public bool Bloquear { get; set; } }

    /// <summary>Reserva por la web sin cuenta.</summary>
    public class CitaSinCuentaReq : CitaPacienteReq { public bool Acepta { get; set; } }

    /// <summary>Lo único que se devuelve a quien reserva sin cuenta: nada del paciente registrado.</summary>
    public class CitaSinCuentaRes
    {
        public DateOnly Fecha { get; set; }
        public TimeOnly Hora { get; set; }
        public string Medico { get; set; } = "";
        public string Lugar { get; set; } = "";
    }

    public class CitaEstadoReq { public string? Estado { get; set; } public string? Respuesta { get; set; } }

    public class CitaRes
    {
        public int Id { get; set; }
        public DateOnly Fecha { get; set; }
        public TimeOnly Hora { get; set; }
        public int DuracionMin { get; set; }
        public string Estado { get; set; } = "";
        public bool EsGeneral { get; set; }
        public string Origen { get; set; } = "";
        public string? Motivo { get; set; }
        public string? Tipo { get; set; }
        /// <summary>null también cuando lo pide el paciente.</summary>
        public decimal? Valor { get; set; }
        public string? Respuesta { get; set; }
        public int? SedeId { get; set; }
        public string Lugar { get; set; } = "";
        public string Cmp { get; set; } = "";
        public string Medico { get; set; } = "";
        public string? Especialidad { get; set; }
        public int PacienteId { get; set; }
        public string Paciente { get; set; } = "";
        public string Documento { get; set; } = "";
        public string? Telefono { get; set; }
        public bool PacienteVerificado { get; set; }
        // Cobro de QBD
        public bool CobroQbd { get; set; }
        public decimal Pagado { get; set; }
        public DateTime? Ingreso { get; set; }
        public string? Usuario { get; set; }
    }

    // ---------- Módulo Clínica del sistema: pacientes por sede, cobros y caja ----------
    public sealed record PacienteSedeRes(int Id, string Nombre, string? Documento, string? Telefono);
    public sealed record PacientesSedeRes(int Total, List<PacienteSedeRes> Pacientes);

    /// <summary>Nueva fecha y hora de una cita. Duración null = la misma.</summary>
    public class MoverCitaReq
    {
        public DateOnly Fecha { get; set; }
        public TimeOnly Hora { get; set; }
        public int? DuracionMin { get; set; }
        public int? SedeId { get; set; }
        /// <summary>Permite una hora fuera del horario o en un día bloqueado.</summary>
        public bool HoraEspecial { get; set; }
    }

    public class ImporteReq { public decimal? Valor { get; set; } }
    public class PagoReq { public decimal Importe { get; set; } public string? Modalidad { get; set; } public string? Operacion { get; set; } }

    public class PagoRes
    {
        public int Id { get; set; }
        public DateTime Fecha { get; set; }
        public string Modalidad { get; set; } = "";
        public string? Operacion { get; set; }
        public decimal Importe { get; set; }
        public string? Usuario { get; set; }
        public bool Anulado { get; set; }
        public string? MotivoAnulacion { get; set; }
    }

    public class CobroRes { public CitaRes Cita { get; set; } = new(); public List<PagoRes> Pagos { get; set; } = new(); }

    public class MovimientoCajaRes : PagoRes
    {
        public int CitaId { get; set; }
        public DateOnly FechaCita { get; set; }
        public TimeOnly HoraCita { get; set; }
        public string? TipoCita { get; set; }
        public string Documento { get; set; } = "";
        public string Paciente { get; set; } = "";
        public string Medico { get; set; } = "";
    }

    // ---------- Pacientes e historia ----------
    public class PacienteClinicaRes
    {
        public int Id { get; set; }
        public string Documento { get; set; } = "";
        public string Nombre { get; set; } = "";
        public string? Telefono { get; set; }
        public string? Correo { get; set; }
        public DateOnly? FechaNacimiento { get; set; }
        public bool Verificado { get; set; }
        public bool TieneCuenta { get; set; }
        public bool Activo { get; set; }
        public DateOnly? UltimaCita { get; set; }
    }

    public class AntecedentesReq { public string? Alergias { get; set; } public string? Antecedentes { get; set; } }

    public class AtencionReq
    {
        public int PacienteId { get; set; }
        public int? CitaId { get; set; }
        public string? Motivo { get; set; }
        public string? Examen { get; set; }
        public string? Diagnostico { get; set; }
        public string? Indicaciones { get; set; }
        public string? NotasPrivadas { get; set; }
    }

    public class AtencionRes
    {
        public int Id { get; set; }
        public DateTime Fecha { get; set; }
        public string Medico { get; set; } = "";
        public string? Especialidad { get; set; }
        public string Motivo { get; set; } = "";
        public string? Examen { get; set; }
        public string Diagnostico { get; set; } = "";
        public string? Indicaciones { get; set; }
        /// <summary>Solo para el médico; al paciente nunca se le envía.</summary>
        public string? NotasPrivadas { get; set; }
        public bool Editable { get; set; }
    }

    public class RecetaItemDto
    {
        /// <summary>Producto de la lista del médico; null = fórmula escrita a mano.</summary>
        public int? ProductoId { get; set; }
        public string? Descripcion { get; set; }
        public int Cantidad { get; set; } = 1;
        public string? FormaFarmaceutica { get; set; }
        public decimal? Contenido { get; set; }
        public string? Um { get; set; }
        public string? Diagnostico { get; set; }
        public string? ZonaAplicacion { get; set; }
        public string? Indicaciones { get; set; }
    }

    public class RecetaReq
    {
        public int PacienteId { get; set; }
        public int? AtencionId { get; set; }
        public string? Indicaciones { get; set; }
        public List<RecetaItemDto>? Items { get; set; }
    }

    public class RecetaRes
    {
        public int Id { get; set; }
        public DateTime Fecha { get; set; }
        public string Cmp { get; set; } = "";
        public string Medico { get; set; } = "";
        public string? Especialidad { get; set; }
        public string Paciente { get; set; } = "";
        public string Documento { get; set; } = "";
        public string? Indicaciones { get; set; }
        public bool Anulada { get; set; }
        public int? PedidoMedicoId { get; set; }
        /// <summary>Estado del pedido enviado a QBD.</summary>
        public string? PedidoEstado { get; set; }
        public List<RecetaItemDto> Items { get; set; } = new();
    }

    public class HistoriaRes
    {
        public PacienteClinicaRes Paciente { get; set; } = new();
        public string? Alergias { get; set; }
        public string? Antecedentes { get; set; }
        public List<CitaRes> Citas { get; set; } = new();
        public List<AtencionRes> Atenciones { get; set; } = new();
        public List<RecetaRes> Recetas { get; set; } = new();
    }
}
