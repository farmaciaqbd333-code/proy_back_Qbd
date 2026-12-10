using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Proy_back_QBD.Dto.Insumo
{
    public class InsumoLabRes
    {
        public int? Id { get; set; }
        public required string Descripcion { get; set; }
        public required string FactorCorreccion { get; set; }
        public required string Dilucion { get; set; }
        public required string UnidadMedida { get; set; }
    }
    public class InsumoFindAllRes
    {
        public int Id { get; set; }
        public required string Descripcion { get; set; }
        public required string FactorCorreccion { get; set; }
        public required string Dilucion { get; set; }
        public required string UnidadMedida { get; set; }
        public required string Familia { get; set; }
        public required decimal Costo { get; set; }
        public required string FormaFarmaceutica { get; set; }
        public string? NumeroCas { get; set; }
        public decimal? Base { get; set; }
        public decimal? UsoMin { get; set; }
        public decimal? Sal { get; set; }
        public decimal? UsoMax { get; set; }
        public decimal? FactorE { get; set; }
        public decimal? PrecioCosto { get; set; }
        public decimal? PrecioVenta { get; set; }
        public bool? Higroscopico { get; set; }
        public bool? Fotosensible { get; set; }
        public bool? Refrigerado { get; set; }
        public string? Pdf { get; set; }
        public decimal? Densidad { get; set; }
        /// <summary>Especificaciones del PI (null si no tiene o no es PI).</summary>
        public EspecificacionesPi? Especificaciones { get; set; }
        public string? CodigoUbicacion { get; set; }
        public string? Clasificacion { get; set; }
        public string? Tipo { get; set; }
    }
    public class InsumoFindIdRes
    {
        public int? Id { get; set; }
        public required string Descripcion { get; set; }
        public required string UnidadMedida { get; set; }
        public required string FactorCorreccion { get; set; }
        public required string Dilucion { get; set; }
        public required string Familia { get; set; }
        public required decimal Costo { get; set; }
        public required string FormaFarmaceutica { get; set; }
        public string? NumeroCas { get; set; }
        public decimal? Base { get; set; }
        public decimal? UsoMin { get; set; }
        public decimal? Sal { get; set; }
        public decimal? UsoMax { get; set; }
        public decimal? FactorE { get; set; }
        public decimal? PrecioCosto { get; set; }
        public decimal? PrecioVenta { get; set; }
        public bool? Higroscopico { get; set; }
        public bool? Fotosensible { get; set; }
        public bool? Refrigerado { get; set; }
        public string? Pdf { get; set; }
        public decimal? Densidad { get; set; }
        /// <summary>Especificaciones del PI (null si no tiene o no es PI).</summary>
        public EspecificacionesPi? Especificaciones { get; set; }
    }
    public class InsumoFormR
    {
        public int? Id { get; set; }
        public string? Codigo { get; set; }
        public decimal? Porcentaje { get; set; }
        public decimal? Cantidad { get; set; }
        public required string Descripcion { get; set; }
        public required string UnidadMedida { get; set; }
        public required string FactorCorreccion { get; set; }
        public required string Dilucion { get; set; }
    }
}