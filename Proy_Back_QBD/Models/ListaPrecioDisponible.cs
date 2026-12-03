using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Proy_back_QBD.Models
{
    /// <summary>
    /// Producto de la lista de precios enviado a una sede (tabla lista_precios_av_disponible).
    /// La sede CENTRAL ve todos los productos; las demás sedes ven solo los que tienen fila aquí.
    /// </summary>
    [Table("lista_precios_av_disponible")]
    public class ListaPrecioDisponible
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("lista_precio_id")]
        public int ListaPrecioId { get; set; }

        [Column("sede_id")]
        public int SedeId { get; set; }

        [Column("fecha_creacion")]
        public DateTime FechaCreacion { get; set; } = DateTime.Now;
    }
}
