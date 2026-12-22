using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace proy_back_Qbd.Models
{
    /// <summary>PDF de análisis (certificado) de una orden de compra. Cada orden usa uno solo: el último subido.</summary>
    [Table("compra_analisis")]
    public class CompraAnalisis
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [Column("id")] public int Id { get; set; }
        [Column("id_compra")] public int IdCompra { get; set; }
        [Column("nombre")] public required string Nombre { get; set; }
        [Column("url")] public required string Url { get; set; }
        [Column("id_creador")] public int? IdCreador { get; set; }
        [Column("fecha_creacion")] public DateTime FechaCreacion { get; set; }
    }
}
