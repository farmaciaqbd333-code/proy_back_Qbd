using Microsoft.EntityFrameworkCore;
using proy_back_Qbd.Dto.NotaSalida;
using proy_back_Qbd.Models;
using proy_back_Qbd.Util.Familias;
using Proy_back_QBD.Models;

namespace Proy_back_QBD.Services.NotaSalidaService
{
    /// <summary>
    /// Cabeceras de Nota de Salida para las listas (Notas de Salida, Recepción NS) y el detalle.
    /// La familia sale de las líneas que tiene la nota: MP (insumos con compra), PI (líneas de insumo sin compra =
    /// producto intermedio), ME, PT y ECO, unidas con ", " si hay varias (p. ej. "MP, PI").
    /// Antes toda nota con líneas de insumo se mostraba como "MP", también las de PI, y en Recepción NS no se podían
    /// filtrar las notas de PI.
    /// </summary>
    public partial class NotaSalidaService
    {
        private async Task<List<NotaSalidaListaRes>> ListarCabeceras(IQueryable<NotaSalida> notas)
        {
            var filas = await notas
                .AsNoTracking()
                .OrderByDescending(n => n.FechaCreacion)
                .Select(n => new
                {
                    n.Id,
                    n.FechaCreacion,
                    Destino = n.SedeDestino != null ? n.SedeDestino.Nombre ?? string.Empty : string.Empty,
                    Origen = n.SedeOrigen != null ? n.SedeOrigen.Nombre ?? string.Empty : string.Empty,
                    n.IdSedeOrigen,
                    n.IdSedeDestino,
                    Responsable = n.Creador != null ? n.Creador!.Persona!.NombreCompleto! : "",
                    n.Observacion,
                    Recibida = n.Estado == "RECIBIDO" || n.Estado == "RECEPCIONADO" ||
                               n.NotaSalidaInsumos.Any(x => x.CantidadRecibida != null && x.CantidadRecibida > 0) ||
                               n.NotaSalidaEmpaques.Any(x => x.CantidadRecibida > 0) ||
                               n.NotaSalidaEconomatos.Any(x => x.CantidadRecibida > 0) ||
                               n.NotaSalidaProductos.Any(x => x.CantidadRecibida > 0),
                    TieneMp = n.NotaSalidaInsumos.Any(x => x.IdCompraInsumo != null),
                    TienePi = n.NotaSalidaInsumos.Any(x => x.IdCompraInsumo == null),
                    TieneMe = n.NotaSalidaEmpaques.Any(),
                    TienePt = n.NotaSalidaProductos.Any(),
                    TieneEco = n.NotaSalidaEconomatos.Any()
                })
                .ToListAsync();

            return filas.Select(n => new NotaSalidaListaRes
            {
                IdNotaSalida = n.Id,
                Codigo = UtilFamilia.CodigoNotaSalida(n.Id),
                FechaCreacion = n.FechaCreacion,
                Destino = n.Destino,
                Origen = n.Origen,
                IdSedeOrigen = n.IdSedeOrigen,
                IdSedeDestino = n.IdSedeDestino,
                Responsable = n.Responsable,
                Observacion = n.Observacion,
                Estado = n.Recibida ? "RECIBIDO" : "PROCESANDO",
                Familia = FamiliaNota(n.TieneMp, n.TienePi, n.TieneMe, n.TienePt, n.TieneEco)
            }).ToList();
        }

        /// <summary>Familias de una nota según sus líneas ("MP", "PI", "MP, PI", ...). Sin líneas: "MP", como antes.</summary>
        public static string FamiliaNota(bool mp, bool pi, bool me, bool pt, bool eco)
        {
            var familias = new List<string>();
            if (mp) familias.Add("MP");
            if (pi) familias.Add("PI");
            if (me) familias.Add("ME");
            if (pt) familias.Add("PT");
            if (eco) familias.Add("ECO");
            return familias.Count > 0 ? string.Join(", ", familias) : "MP";
        }
    }
}
