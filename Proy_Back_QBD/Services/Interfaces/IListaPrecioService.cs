using proy_back_Qbd.Models;
using Proy_back_QBD.Dto.ListaPrecios;
using Proy_back_QBD.Models;

namespace proy_back_Qbd.Services.Interfaces
{
    /// <summary>Lista de precios (Excel PREC. AV).</summary>
    public interface IListaPrecioService
    {
        Task<List<ListaPrecio>> Listar(string? search, string? especialidad, int? take, string? categoria, int? sedeId = null);
        Task<List<EspecialidadConteoRes>> Especialidades();
        Task<ListaPrecio> Crear(ListaPrecioReq request, int? sedeId = null);
        Task<ListaPrecio> Actualizar(int id, ListaPrecioReq request, int? sedeId = null, bool todasLasSedes = false);
        Task Eliminar(int id);
        Task<ListaPrecioImportRes> Importar(ListaPrecioImportReq request);
        Task<List<SedeProductoRes>> SedesDelProducto(int id);
        Task<List<SedeProductoRes>> GuardarSedesDelProducto(int id, List<int> sedeIds);
    }
}
