using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using proy_back_Qbd.Models;
using proy_back_Qbd.Models.DetalleCompraLab;
using proy_back_Qbd.Services.Interfaces;
using Proy_back_QBD.Integraciones;
using Proy_back_QBD.Security;

namespace proy_back_Qbd.Controllers
{
    [Route("api/[controller]")]
    public class CompraLabController : Controller
    {
        private const long MaxBytesAnalisis = 15 * 1024 * 1024; // 15 MB

        private readonly ICompraLaboratorioService _serviceCompraLab;
        private readonly IAlmacenamientoArchivos _almacenamiento;

        public CompraLabController(ICompraLaboratorioService serviceCompraLab, IAlmacenamientoArchivos almacenamiento)
        {
            _serviceCompraLab = serviceCompraLab;
            _almacenamiento = almacenamiento;
        }

        /// <summary>
        /// Listar para tabla laboratorio
        /// </summary>
        [HttpGet]
        public async Task<ActionResult<List<LabListaRes>>> ListarOrdenesLaboratorio(int idSede)
        {
            List<LabListaRes> response = await _serviceCompraLab.Listar(["LABORATORIO"], idSede);
            return Ok(response);
        }

        /// <summary>
        /// Obtener datos para actualizar datos de laboratorio
        /// </summary>
        [HttpGet("modal/{idCompra}")]
        public async Task<ActionResult<ObtenerCompraLabRes>> CompraLaboratorioModal(int idCompra)
        {
            ObtenerCompraLabRes response = await _serviceCompraLab.ModalPaquetes(idCompra);
            return Ok(response);
        }

        /// <summary>
        /// Obtener detalle de compra laboratorio
        /// </summary>
        [HttpGet("detalle/{idCompra}")]
        public async Task<ActionResult<CompraLabDetIdRes>> DetalleCompraLaboratorio(int idCompra)
        {
            CompraLabDetIdRes response = await _serviceCompraLab.GetDetalleCompraLab(idCompra);
            return Ok(response);
        }

        /// <summary>
        /// Actualizar detalle de laboratorio
        /// </summary>
        [HttpPatch("{idCompra}")]
        public async Task<IActionResult> UpdateDetalleLab(int idCompra, [FromBody] ActualizarDetCompraLabReq request)
        {
            await _serviceCompraLab.UpdateDetalleLab(idCompra, request);
            return Ok("Actualización correcta");
        }

        /// <summary>
        /// Sube el PDF de análisis de un insumo MP de la compra; si ya tenía uno, lo reemplaza
        /// </summary>
        [HttpPost("insumo/{idCompraInsumo:int}/analisis")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(20 * 1024 * 1024)]
        public async Task<IActionResult> SubirAnalisis(int idCompraInsumo, IFormFile? archivo, CancellationToken ct)
        {
            if (archivo == null || archivo.Length == 0)
                return BadRequest(new { message = "Debe enviar un archivo PDF." });
            if (archivo.Length > MaxBytesAnalisis)
                return BadRequest(new { message = "El PDF supera el tamaño máximo de 15 MB." });
            if (!await EsPdf(archivo, ct))
                return BadRequest(new { message = "El archivo no es un PDF." });
            if (!await _serviceCompraLab.EsInsumoMp(idCompraInsumo))
                return BadRequest(new { message = "El análisis solo se sube en insumos MP." });
            if (!_almacenamiento.EstaConfigurado)
                return StatusCode(503, new { message = "El almacenamiento de archivos no está configurado en el servidor." });

            await using var contenido = archivo.OpenReadStream();
            var subido = await _almacenamiento.SubirAsync(contenido, $"analisis/{idCompraInsumo}-{Guid.NewGuid():N}.pdf", "application/pdf", ct);

            var nombre = Path.GetFileName(archivo.FileName);
            if (nombre.Length > 200) nombre = nombre[..200];
            return Ok(await _serviceCompraLab.GuardarAnalisis(idCompraInsumo, nombre, subido.Url, JwtTokens.UsuarioId(User)));
        }

        /// <summary>
        /// Quita el PDF de análisis de un insumo
        /// </summary>
        [HttpDelete("insumo/{idCompraInsumo:int}/analisis")]
        public async Task<IActionResult> QuitarAnalisis(int idCompraInsumo)
        {
            return await _serviceCompraLab.QuitarAnalisis(idCompraInsumo)
                ? NoContent()
                : NotFound(new { message = "No se encontró el PDF de análisis." });
        }

        /// <summary>Todo PDF tiene la marca %PDF- al inicio (se admiten unos bytes antes).</summary>
        private static async Task<bool> EsPdf(IFormFile archivo, CancellationToken ct)
        {
            var inicio = new byte[1024];
            await using var stream = archivo.OpenReadStream();
            int leidos = await stream.ReadAtLeastAsync(inicio, inicio.Length, throwOnEndOfStream: false, ct);
            return inicio.AsSpan(0, leidos).IndexOf("%PDF-"u8) >= 0;
        }

        /// <summary>
        /// Obtener datos para etiqueta insumo
        /// </summary>
        [HttpGet("etiqueta/insumo/{idCompra}")]
        public async Task<ActionResult<EtiquetaCompra>> EtiquetaCompraInsumo(int idCompra)
        {
            EtiquetaCompra response = await _serviceCompraLab.GetEtiquetaCompraInsumo(idCompra);
            return Ok(response);
        }

        /// <summary>
        /// Obtener datos para etiqueta Empaque
        /// </summary>
        [HttpGet("etiqueta/empaque/{idCompra}")]
        public async Task<ActionResult<EtiquetaCompra>> EtiquetaCompraEmpaque(int idCompra)
        {
            EtiquetaCompra response = await _serviceCompraLab.GetEtiquetaCompraEmpaque(idCompra);
            return Ok(response);
        }
    }
}
