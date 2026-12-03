using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Proy_back_QBD.Models
{
    /// <summary>
    /// Precio propio de una sede para un producto de la lista de precios (tabla lista_precios_av_sede).
    /// Si una sede no tiene fila para un producto, usa el precio general de lista_precios_av.
    /// Los datos del producto (nombre, códigos, IFAS...) son los mismos en todas las sedes; solo cambia el precio.
    /// </summary>
    [Table("lista_precios_av_sede")]
    public class ListaPrecioSede
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("lista_precio_id")]
        public int ListaPrecioId { get; set; }

        [Column("sede_id")]
        public int SedeId { get; set; }

        [Column("precio_s")]
        public decimal? PrecioS { get; set; }

        [Column("precio_a")]
        public decimal? PrecioA { get; set; }

        [Column("precio_b")]
        public decimal? PrecioB { get; set; }

        [Column("precio_c")]
        public decimal? PrecioC { get; set; }

        [Column("fecha_modificacion")]
        public DateTime FechaModificacion { get; set; } = DateTime.Now;
    }
}
