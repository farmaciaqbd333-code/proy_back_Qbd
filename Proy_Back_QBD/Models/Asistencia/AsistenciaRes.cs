using System.ComponentModel.DataAnnotations.Schema;

namespace Proy_back_QBD.Dto.Response
{
    public class AsistenciaCreateRes
    {
        public TimeOnly? HoraMarcada { get; set; }
        public TimeSpan? Diferencia { get; set; }
    }

     public class FechaConHoras
    {
        public string? Dia { get; set; }
        public string? HoraEntrada { get; set; }
        public string? HoraSalida { get; set; }
        public string? HoraAlmuerzo { get; set; }
        public string? HoraRegreso { get; set; }
    }
    public class CalculoPagoRes
    {
        public string Datos { get; set; } = "{}";
        public decimal? PagoFinal { get; set; }
        public string? ModificadoPor { get; set; }
        public DateTime FechaModificacion { get; set; }
    }
    public class AsistenciaByIdRes
    {
        public string? NombreCompleto { get; set; }
        public TimeOnly? Almuerzo { get; set; }
        public TimeOnly? Entrada { get; set; }
        public TimeOnly? Regreso { get; set; }
        public TimeOnly? Salida { get; set; }
        /// <summary>Horario rotativo (uno por día de la semana); vacío = horario fijo (Entrada, Salida...).</summary>
        public List<Proy_back_QBD.Dto.Request.HorarioDiaDto> HorariosDia { get; set; } = new();
        public List<FechaConHoras>? Asistencias { get; set; }
    }
}