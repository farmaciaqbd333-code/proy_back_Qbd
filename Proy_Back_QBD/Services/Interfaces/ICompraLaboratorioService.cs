using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using proy_back_Qbd.Models;
using proy_back_Qbd.Models.DetalleCompraLab;

namespace proy_back_Qbd.Services.Interfaces
{
    public interface ICompraLaboratorioService
    {
        Task<ObtenerCompraLabRes> ModalPaquetes(int IdCompra);
        Task<List<LabListaRes>> Listar(string[] cadena, int idSede);
        Task<CompraLabDetIdRes> GetDetalleCompraLab(int IdCompra);
        Task UpdateDetalleLab(int idCompra, ActualizarDetCompraLabReq request);
        /// <summary>true si la orden de compra existe.</summary>
        Task<bool> ExisteCompra(int idCompra);
        /// <summary>Guarda el PDF de la orden; si ya tenía uno, lo reemplaza.</summary>
        Task<AnalisisRes> AgregarAnalisis(int idCompra, string nombre, string url, int idUsuario);
        /// <summary>Quita el PDF de la orden. false si no existe.</summary>
        Task<bool> QuitarAnalisis(int idCompra, int idAnalisis);
        Task<EtiquetaCompra> GetEtiquetaCompraInsumo(int IdCompra);
        Task<EtiquetaCompra> GetEtiquetaCompraEmpaque(int IdCompra);
    }
}