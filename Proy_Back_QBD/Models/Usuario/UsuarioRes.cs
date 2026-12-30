using System.ComponentModel.DataAnnotations.Schema;

namespace Proy_back_QBD.Dto.Response
{
    public class UsuarioLoginRes
    {
        public string? NombreCompleto { get; set; }
        public string? TipoUsuario { get; set; }
        public string? Sede { get; set; }
        public string? Usuario { get; set; }
    }
    public class AutorizadoEla
    {
        public int? Id { get; set; }
        public int? Rol { get; set; }
        public string? NombreCompleto { get; set; }
    }
    public class UsuarioLoginDataRes
    {
        public string? NombreCompleto { get; set; }
        public string? TipoUsuario { get; set; }
        public int? TipoId { get; set; }
        public string? Sede { get; set; }
        public string? Dni { get; set; }
        public int? SedeId { get; set; }
        public int? Id { get; set; }
        public int? IdGeneral { get; set; }
        public bool AccesoClinica { get; set; }
        public bool? Estado { get; set; }
        public TimeOnly? HorarioSalida { get; set; }
    }
    /// <summary>Lista para marcar por otra persona: sin contraseñas ni datos personales.</summary>
    public class UsuarioParaMarcarRes
    {
        public int Id { get; set; }
        public string? Codigo { get; set; }
        public string? NombreCompleto { get; set; }
    }
    /// <summary>Tipo de usuario para los formularios de Control de Usuarios.</summary>
    public class TipoUsuarioRes
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = "";
    }
    public class UsuarioListaRes
    {
        public int? Id { get; set; }
        public int? IdGeneral { get; set; }
        public bool AccesoClinica { get; set; }
        public string? Contrasena { get; set; }
        public TimeOnly? HorarioEntrada { get; set; }
        public TimeOnly? HorarioSalida { get; set; }
        public TimeOnly? HorarioAlmuerzo { get; set; }
        public TimeOnly? HorarioRegreso { get; set; }
        /// <summary>Horario rotativo (uno por día de la semana); vacío = horario fijo.</summary>
        public List<Proy_back_QBD.Dto.Request.HorarioDiaDto> HorariosDia { get; set; } = new();
        public string? CQFP { get; set; }
        public PersonaRes? PersonaRes { get; set; }
        public string? TipoUsuario { get; set; }
        public int? TipoUsuarioId { get; set; }
        public string? Codigo { get; set; }
        /// <summary>false = dado de baja a mano (no puede iniciar sesión).</summary>
        public bool? Estado { get; set; }
        /// <summary>ACTIVO / INACTIVO / BAJA, calculado en vivo con el horario y la asistencia del día.</summary>
        public string? EstadoTurno { get; set; }
        /// <summary>Si está INACTIVO: "sin horario cargado", "sin entrada hoy" o "fuera de horario".</summary>
        public string? MotivoTurno { get; set; }
        /// <summary>TRABAJANDO (marcó entrada y no salida), SALIO o SIN_MARCAR.</summary>
        public string? AsistenciaHoy { get; set; }
        /// <summary>Hora (HH:mm, Lima) de la entrada del turno en curso.</summary>
        public string? HoraEntradaHoy { get; set; }
        /// <summary>Hora (HH:mm, Lima) de la salida, si ya la marcó.</summary>
        public string? HoraSalidaHoy { get; set; }
    }
    public class UsuarioByIdRes
    {
        public int? Id { get; set; }
        public int? IdGeneral { get; set; }
        public bool AccesoClinica { get; set; }
        public string? Contrasena { get; set; }
        public TimeOnly? HorarioEntrada { get; set; }
        public TimeOnly? HorarioSalida { get; set; }
        public TimeOnly? HorarioAlmuerzo { get; set; }
        public TimeOnly? HorarioRegreso { get; set; }
        /// <summary>Horario rotativo (uno por día de la semana); vacío = horario fijo.</summary>
        public List<Proy_back_QBD.Dto.Request.HorarioDiaDto> HorariosDia { get; set; } = new();
        public string? CQFP { get; set; }
        public PersonaRes? PersonaRes { get; set; }
        public string? TipoUsuario { get; set; }
        public string? Codigo { get; set; }
        public bool? Estado { get; set; }
    }
}