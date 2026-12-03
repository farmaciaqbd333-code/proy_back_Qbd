using System.Linq;
using Proy_back_QBD.Models;
using Proy_back_QBD.Data;

namespace proy_back_Qbd.Services.Kardex
{
    /// <summary>
    /// Qué insumos son Producto Intermedio (PI). Un solo criterio para el maestro de PI, Stock PI, el kardex y los ajustes:
    ///  - Clasificacion "PI", o
    ///  - Tipo que empieza por "PI" (PI-F%, PI-FMG), como ya usaban el maestro de PI y el alta de insumos, o
    ///  - insumo que tiene elaboraciones (producto_intermedio con ese id_insumo).
    /// Antes Stock PI y el kardex usaban solo Clasificacion == "PI": un PI con Tipo "PI-F%" pero otra clasificación se
    /// podía elaborar y enviar por nota de salida, pero en la sede destino no aparecía en Stock PI ni sumaba lo recibido
    /// (p. ej. PI-QbD-0109 "B- SYNDET GEL LIMPIADOR FACIAL" recibido en Puno por NT446).
    /// </summary>
    public static class InsumosPi
    {
        public static IQueryable<Insumo> Query(ApiContext context) =>
            context.Insumos.Where(i =>
                i.Clasificacion == "PI" ||
                (i.Tipo != null && i.Tipo.StartsWith("PI")) ||
                context.ProductosIntermedios.Any(p => p.IdInsumo == i.Id));

        /// <summary>Lo contrario, para las listas de MP: insumos que no son PI.</summary>
        public static IQueryable<Insumo> NoPi(IQueryable<Insumo> insumos, ApiContext context) =>
            insumos.Where(i =>
                i.Clasificacion != "PI" &&
                !(i.Tipo != null && i.Tipo.StartsWith("PI")) &&
                !context.ProductosIntermedios.Any(p => p.IdInsumo == i.Id));

        /// <summary>
        /// Insumos de materia prima (MP): todos los que no son PI, sea cual sea su clasificación. Antes la lista de
        /// stock MP exigía Clasificacion "MP" o nula, pero el alta del maestro guardaba "FORMULA": esos insumos se
        /// compraban y su kardex mostraba el ingreso, pero la lista los traía en 0 (p. ej. 441 SAW PALMETTO, OC503).
        /// </summary>
        public static IQueryable<Insumo> Mp(ApiContext context) => NoPi(context.Insumos, context);
    }
}
