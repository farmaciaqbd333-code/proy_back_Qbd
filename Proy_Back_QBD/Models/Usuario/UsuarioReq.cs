namespace Proy_back_QBD.Dto.Request
{
    public class UsuarioLoginReq
    {
        public string? Codigo { get; set; }
        public string? Contrasena { get; set; }
    }
    public class UsuarioCreateReq
    {
        public int? TipoId { get; set; }
        public string? Contrasena { get; set; }
        public int SedeId { get; set; }
        public int? IdGeneral { get; set; }
        /// <summary>Acceso al módulo Clínica. null = no se toca.</summary>
        public bool? AccesoClinica { get; set; }
        public TimeOnly? HorarioEntrada { get; set; }
        public TimeOnly? HorarioSalida { get; set; }
        public PersonaCreateReq? Persona { get; set; }
        public string? CQFP { get; set; }
        public int? CreadorId { get; set; }
        public TimeOnly? HorarioAlmuerzo { get; set; }
        public TimeOnly? HorarioRegreso { get; set; }
        /// <summary>Horario rotativo. null = no se toca; vacío = horario fijo; con días = uno por día de la semana.</summary>
        public List<HorarioDiaDto>? HorariosDia { get; set; }
    }
    public class UsuarioUpdateReq
    {
        public string? Contrasena { get; set; }
        public int? TipoId { get; set; }
        public int SedeId { get; set; }
        public int? IdGeneral { get; set; }
        /// <summary>Acceso al módulo Clínica. null = no se toca.</summary>
        public bool? AccesoClinica { get; set; }
        public TimeOnly? HorarioEntrada { get; set; }
        public TimeOnly? HorarioSalida { get; set; }
        public PersonaUpdateReq? Persona { get; set; }
        public string? CQFP { get; set; }
        public int? ModificadorId { get; set; }
        public TimeOnly? HorarioAlmuerzo { get; set; }
        public TimeOnly? HorarioRegreso { get; set; }
        /// <summary>Horario rotativo. null = no se toca; vacío = horario fijo; con días = uno por día de la semana.</summary>
        public List<HorarioDiaDto>? HorariosDia { get; set; }
    }
}
namespace Proy_back_QBD.Dto.Request
{
    /// <summary>
    /// Horario de un día de la semana (horario rotativo). Se usa al guardar y al devolver el usuario.
    /// DiaSemana: 0 = domingo … 6 = sábado. Libre = ese día no trabaja.
    /// </summary>
    public class HorarioDiaDto
    {
        public int DiaSemana { get; set; }
        public bool Libre { get; set; }
        public TimeOnly? HorarioEntrada { get; set; }
        public TimeOnly? HorarioSalida { get; set; }
        public TimeOnly? HorarioAlmuerzo { get; set; }
        public TimeOnly? HorarioRegreso { get; set; }
    }
}
