using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace proy_back_Qbd.Models
{
    /// <summary>PDF de análisis (certificado) de un insumo MP comprado. Uno por insumo.</summary>
    [Table("compra_analisis")]
    public class CompraAnalisis
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [Column("id")] public int Id { get; set; }
        [Column("id_compra")] public int IdCompra { get; set; }
        /// <summary>null solo en las pruebas de cuando el PDF era por orden; ya no se muestran.</summary>
        [Column("id_compra_insumo")] public int? IdCompraInsumo { get; set; }
        [Column("nombre")] public required string Nombre { get; set; }
        [Column("url")] public required string Url { get; set; }
        [Column("id_creador")] public int? IdCreador { get; set; }
        [Column("fecha_creacion")] public DateTime FechaCreacion { get; set; }
    }
}
