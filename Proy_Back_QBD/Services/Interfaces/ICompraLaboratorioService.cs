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
        /// <summary>true si el detalle existe y su insumo es de familia MP (los únicos con PDF de análisis).</summary>
        Task<bool> EsInsumoMp(int idCompraInsumo);
        /// <summary>Guarda el PDF de análisis del insumo; si ya tenía uno, lo reemplaza.</summary>
        Task<AnalisisRes> GuardarAnalisis(int idCompraInsumo, string nombre, string url, int idUsuario);
        /// <summary>Quita el PDF de análisis del insumo. false si no tenía.</summary>
        Task<bool> QuitarAnalisis(int idCompraInsumo);
        Task<EtiquetaCompra> GetEtiquetaCompraInsumo(int IdCompra);
        Task<EtiquetaCompra> GetEtiquetaCompraEmpaque(int IdCompra);
    }
}