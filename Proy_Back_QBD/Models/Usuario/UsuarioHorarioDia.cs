using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace Proy_back_QBD.Models
{
    /// <summary>
    /// Horario de un día de la semana para un usuario con horario rotativo.
    /// Si el usuario no tiene filas aquí, su horario es fijo (columnas horario_* de usuarios, todos los días).
    /// Si tiene filas, cada día usa la suya; un día sin fila usa el horario fijo.
    /// </summary>
    [Table("usuario_horarios_dia")]
    public class UsuarioHorarioDia
    {
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [Column("id")]
        public int Id { get; set; }
        [Column("usuario_id")]
        public int UsuarioId { get; set; }
        [JsonIgnore]
        public Usuario? Usuario { get; set; }
        /// <summary>0 = domingo … 6 = sábado (igual que DayOfWeek de .NET y Date.getDay() de JS).</summary>
        [Column("dia_semana")]
        public int DiaSemana { get; set; }
        /// <summary>Día libre: ese día no tiene turno.</summary>
        [Column("libre")]
        public bool Libre { get; set; }
        [Column("horario_entrada")]
        public TimeOnly? HorarioEntrada { get; set; }
        [Column("horario_salida")]
        public TimeOnly? HorarioSalida { get; set; }
        [Column("horario_almuerzo")]
        public TimeOnly? HorarioAlmuerzo { get; set; }
        [Column("horario_regreso")]
        public TimeOnly? HorarioRegreso { get; set; }
    }
}
