using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Proy_back_QBD.Models;

namespace Proy_back_QBD.Dto.Insumo
{
    public class InsumoCreateReq
    {
        public required string Descripcion { get; set; }
        public required string UnidadMedida { get; set; }
        public required string FactorCorreccion { get; set; }
        public required string Dilucion { get; set; }
        public decimal Costo { get; set; }
        public int FamiliaId { get; set; }
        public string FormaFarmaceutica { get; set; } = "";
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
        public int CreadorId { get; set; }
        public decimal? Densidad { get; set; }
        public string? CodigoUbicacion { get; set; }
        public string? Clasificacion { get; set; }
        public string? Tipo { get; set; }
        /// <summary>Solo PI. Si viene null no se toca lo guardado.</summary>
        public EspecificacionesPi? Especificaciones { get; set; }
    }
    public class InsumoUpdateReq
    {
        public required string Descripcion { get; set; }
        public required string UnidadMedida { get; set; }
        public required string FactorCorreccion { get; set; }
        public required string Dilucion { get; set; }
        public decimal Costo { get; set; }
        public int FamiliaId { get; set; }
        public string FormaFarmaceutica { get; set; } = "";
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
        public int ModificadorId { get; set; }
        public decimal? Densidad { get; set; }
        public string? CodigoUbicacion { get; set; }
        public string? Clasificacion { get; set; }
        public string? Tipo { get; set; }
        /// <summary>Solo PI. Si viene null no se toca lo guardado.</summary>
        public EspecificacionesPi? Especificaciones { get; set; }
    }

    /// <summary>Especificaciones del PI tal como salen en la guía de fabricación (p. ej. encapsulado).</summary>
    public class EspecificacionesPi
    {
        public string? Descripcion { get; set; }
        /// <summary>Unidad de los pesos, p. ej. "mg/Cáp.".</summary>
        public string? Unidad { get; set; }
        public decimal? PesoPromedio { get; set; }
        /// <summary>Tolerancia en % del peso promedio (da el rango mínimo - máximo).</summary>
        public decimal? Tolerancia { get; set; }
        public decimal? PesoCapsulaVacia { get; set; }
        public string? Desintegracion { get; set; }
    }
}
