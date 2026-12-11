using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Proy_back_QBD.Models
{
    /// <summary>
    /// Desviación estándar (control de calidad) de una fórmula magistral elaborada:
    /// pesos de cápsulas, tabletas (friabilidad, dureza, espesor) y llenado de frascos.
    /// Va aparte del procedimiento/observaciones. Los valores medidos se guardan como JSON en Datos.
    /// </summary>
    [Table("control_calidad_formula")]
    public class ControlCalidadFormula
    {
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [Column("id")]
        public int Id { get; set; }
        [Column("laboratorio_id")]
        public int LaboratorioId { get; set; }
        [Column("sede_id")]
        public int SedeId { get; set; }
        [Column("datos")]
        public string Datos { get; set; } = "{}";
        [Column("modificador_id")]
        public int ModificadorId { get; set; }
        [Column("fecha_modificacion")]
        public DateTime FechaModificacion { get; set; }
    }

    public class ControlCalidadFormulaReq
    {
        [Required]
        public string Datos { get; set; } = string.Empty;
    }

    public class ControlCalidadFormulaRes
    {
        public string Datos { get; set; } = "{}";
        public string? ModificadoPor { get; set; }
        public DateTime FechaModificacion { get; set; }
    }
}
