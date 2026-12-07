using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Proy_back_QBD.Security;
using proy_back_Qbd.Models;
using proy_back_Qbd.Services.Interfaces;
using Swashbuckle.AspNetCore.Annotations;

namespace proy_back_Qbd.Controllers
{
        [Route("api/[controller]")]
        [ApiController]
        public class OrdenCompraController : ControllerBase
        {

                private readonly IOrdenCompraService _serviceOC;
                public OrdenCompraController(IOrdenCompraService service)
                {
                        _serviceOC = service;
                }
                /// <summary>
                /// Recalcula el costo de todos los maestros (MP, ME, PT) como el promedio de los costos
                /// unitarios de sus compras. Solo ADMIN.
                /// </summary>
                [HttpPost("recalcular-costos")]
                [Authorize(Roles = Roles.SoloAdmin)]
                public async Task<IActionResult> RecalcularCostos() => Ok(await _serviceOC.RecalcularCostos());

                /// <summary>
                /// Detalle del costo de un maestro: compras que entran en el promedio y cómo se convierte cada una.
                /// familia: MP, PI, ME o PT.
                /// </summary>
                [HttpGet("costo-detalle/{familia}/{id:int}")]
                public async Task<IActionResult> DetalleCosto(string familia, int id) => Ok(await _serviceOC.DetalleCosto(familia, id));

                /// <summary>
                /// Listar ordenes de compra
                /// </summary>
                [HttpGet]
                [SwaggerResponse(200, "Obtención exitosa", typeof(IEnumerable<OrdenesYComprasRes>))]
                public async Task<ActionResult<IEnumerable<OrdenesYComprasRes>>> ListarComprasYOrdenes(int idSede)
                {

                        IEnumerable<OrdenesYComprasRes> response = await _serviceOC.ListaOrdenesDeCompras(idSede);
                        return Ok(response);
                }

                /// <summary>
                /// Obtener detalle de orden de compra
                /// </summary>
                [HttpGet("detalle/{id}")]
                [SwaggerResponse(200, "Obtención de detalle exitosa", typeof(OrdenCompraGetRes))]
                public async Task<ActionResult<OrdenCompraGetRes>> ObtenerOrdenCompra(int id)
                {
                        OrdenCompraGetRes? response = await _serviceOC.ObtenerOrdenCompra(id);

                        if (response == null)
                                return NotFound("No se ha encontrado el detalle de la orden o compra");

                        return Ok(response);
                }

                /// <summary>
                /// Crear orden de compra
                /// </summary>
                [HttpPost]
                [SwaggerResponse(200, "Creación exitosa", typeof(OrdenesYComprasRes))]
                public async Task<ActionResult<OrdenesYComprasRes>> CrearOrdenesCompra(OrdenCreateReq request)
                {
                        int id = await _serviceOC.CrearOrdenDeCompra(request);

                        OrdenesYComprasRes? response = await _serviceOC.ObtenerOrdenOCompra(id);

                        return Created("Se ha creado la orden de compra", response);
                }
                /// <summary>
                /// Actualizar orden de compra
                /// </summary>
                [HttpPatch("{id}")]
                [SwaggerResponse(200, "Actualización exitosa", typeof(OrdenesYComprasRes))]
                public async Task<ActionResult<OrdenesYComprasRes>> ActualizarOrdenCompra(int id, [FromBody] OrdenUpdateReq request)
                {
                        OrdenesYComprasRes? response = await _serviceOC.ActualizarOrdenDeCompra(id, request);

                        if (response == null)
                                return NotFound("No se ha encontrado la orden de compra o compra");

                        return Ok(response);
                }

                /// <summary>
                /// Eliminar orden de compra
                /// </summary>
                [HttpDelete("{id}")]
                public async Task<IActionResult> DeleteOrdenCompra(int id)
                {
                        string? response = await _serviceOC.EliminarOrdenOCompraOCompra(id);
                        if (response == null)
                                return NotFound("Orden no encontrado");

                        return Ok(response);

                }




                /// <summary>
                /// Actualizar estado de compra
                /// </summary>
                [HttpPatch("estado/{idOrdenCompra}")]
                public async Task<IActionResult> CambiarEstadoCompra(int idOrdenCompra, CambiarEstadoReq request)
                {
                        bool response = await _serviceOC.ActualizarEstadoCompra(idOrdenCompra, request);
                        if (!response) return StatusCode(500, "No se actualizo");

                        return Ok(new { message = "Estado de compra actualizado" });
                }

                /// <summary>
                /// Actualizar estado de pago (Modalidad)
                /// </summary>
                [HttpPatch("estado-pago/{idOrdenCompra}")]
                public async Task<IActionResult> CambiarEstadoPago(int idOrdenCompra, CambiarEstadoReq request)
                {
                        bool response = await _serviceOC.ActualizarEstadoPago(idOrdenCompra, request);
                        if (!response) return StatusCode(500, "No se actualizó");

                        return Ok(new { message = "Estado de pago actualizado" });
                }

                /// <summary>
                /// Actualizar ruta de la factura
                /// </summary>
                [HttpPatch("ruta-factura/{id}")]
                public async Task<IActionResult> ActualizarRutaFactura(int id, UpdateRutaFacturaReq request)
                {
                        bool response = await _serviceOC.ActualizarRutaFactura(id, request);
                        if (!response) return NotFound(new { message = "Orden no encontrada" });

                        return Ok(new { message = "Ruta de factura actualizada" });
                }

                /// <summary>
                /// Actualizar la imagen del comprobante de pago (voucher)
                /// </summary>
                [HttpPatch("ruta-pago/{id}")]
                public async Task<IActionResult> ActualizarRutaPago(int id, UpdateRutaPagoReq request)
                {
                        bool response = await _serviceOC.ActualizarRutaPago(id, request);
                        if (!response) return NotFound(new { message = "Orden no encontrada" });

                        return Ok(new { message = "Voucher de pago actualizado" });
                }

                /// <summary>
                /// Jalar descripciones de los insumos segun el proveedor
                /// </summary>
                [HttpGet("descripciones/{proveedorId}")]
                public async Task<ActionResult<DescripcionFacturaRes>> DescripcionFactura(int proveedorId)
                {
                        DescripcionFacturaRes response = await _serviceOC.DescripcionFactura(proveedorId);
                        if (!response.DescripcionFactura.Any())
                                return NotFound(new { message = "No se encontro alguna descripcion" });

                        return Ok(response);
                }

                /// <summary>
                /// Listar facturas por familia (ej: MP, PT, etc.)
                /// </summary>
                [HttpGet("facturas-por-familia/{familia}")]
                [SwaggerResponse(200, "Obtención exitosa", typeof(IEnumerable<OrdenesYComprasRes>))]
                public async Task<ActionResult<IEnumerable<OrdenesYComprasRes>>> ListarFacturasPorFamilia(string familia, int idSede)
                {
                        if (string.IsNullOrWhiteSpace(familia))
                                return BadRequest(new { message = "Debe indicar una familia" });

                        IEnumerable<OrdenesYComprasRes> response = await _serviceOC.ListaFacturasPorFamilia(familia, idSede);

                        if (!response.Any())
                                return NotFound(new { message = $"No se encontraron facturas para la familia '{familia}'" });

                        return Ok(response);
                }

                /// <summary>
                /// Actualizar pdf de un detalle (insumo, empaque, economato, otros)
                /// </summary>
                [HttpPatch("detalle-pdf/{familia}/{id}")]
                public async Task<IActionResult> ActualizarDetallePdf(string familia, int id, [FromBody] UpdateDetallePdfReq request)
                {
                        bool response = await _serviceOC.ActualizarDetallePdf(familia, id, request.Pdf);
                        if (!response) return NotFound(new { message = "Detalle no encontrado" });

                        return Ok(new { message = "PDF de detalle actualizado" });
                }

        }

        public class UpdateDetallePdfReq
        {
                public string? Pdf { get; set; }
        }
}