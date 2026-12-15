using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace Proy_back_QBD.Models
{
    [Table("medicos")]
    public class Medico
    {
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [Column("id")]
        public int? Id { get; set; }  // Puede ser nulo
        [Column("especialidad_id")]
        public int? EspecialidadId { get; set; }  // Puede ser nulo     
        [JsonIgnore]
        public Especialidad? Especialidad { get; set; }
        [Column("numero_especialidad")]
        public string? NumeroEspecialidad { get; set; }
        [Column("persona_id")]
        public int? PersonaId { get; set; }  // Puede ser nulo
        [JsonIgnore]
        public Persona? Persona { get; set; }  // Puede ser nulo
        [Column("fecha_creacion")]
        [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
        public DateTime FechaCreacion { get; set; }  // Puede ser nulo
        [Column("fecha_modificacion")]
        [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
        public DateTime FechaModificacion { get; set; }  // Puede ser nulo
        [Column("creador_id")]
        public int CreadorId { get; set; }
        [JsonIgnore]
        public Usuario? Creador { get; set; }
        [Column("modificador_id")]
        public int ModificadorId { get; set; }
        [Column("sede_id")]
        public int? SedeId { get; set; }  // NULL en algunos médicos de producción
        [NotMapped]
        public Sede? Sede { get; set; }
        [JsonIgnore]
        public Usuario? Modificador { get; set; }
        [Column("cmp")]
        public string? Cmp { get; set; }
        /// <summary>MEDICO o CLINICA. En una clínica, <see cref="Cmp"/> es su código de QBD (CL0001...).</summary>
        [Column("tipo")]
        public string Tipo { get; set; } = TiposMedico.Medico;
        [JsonIgnore]
        public List<Pedido>? Pedidos { get; set; }

    }

    public static class TiposMedico
    {
        public const string Medico = "MEDICO";
        public const string Clinica = "CLINICA";
        /// <summary>Prefijo de los códigos de clínica. Ningún CMP empieza así.</summary>
        public const string PrefijoCodigo = "CL";

        public static string Normalizar(string? tipo) =>
            string.Equals(tipo?.Trim(), Clinica, StringComparison.OrdinalIgnoreCase) ? Clinica : Medico;

        public static bool EsCodigoClinica(string? codigo) =>
            codigo != null && codigo.Trim().StartsWith(PrefijoCodigo, StringComparison.OrdinalIgnoreCase);
    }
}
