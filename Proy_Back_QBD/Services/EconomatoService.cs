using Microsoft.EntityFrameworkCore;
using Proy_back_QBD.Data;
using Proy_back_QBD.Dto.Request;
using Proy_back_QBD.Dto.Response;
using proy_back_Qbd.Exceptions;
using proy_back_Qbd.Models;

namespace Proy_back_QBD.Services
{
    public class EconomatoService : IEconomatoService
    {
        private readonly ApiContext _context;

        public EconomatoService(ApiContext context)
        {
            _context = context;
        }

        public async Task<List<EconomatoRes>?> Obtener()
        {
            var response = await _context.Economatos
                .OrderBy(e => e.Descripcion)
                .Select(s => new EconomatoRes
                {
                    Id = s.Id,
                    Descripcion = s.Descripcion,
                    UnidadMedida = s.UnidadMedida
                })
                .ToListAsync();

            return response;
        }

        public async Task<EconomatoRes?> ObtenerById(int id)
        {
            var s = await _context.Economatos.FindAsync(id);
            if (s == null)
            {
                return null;
            }

            return new EconomatoRes
            {
                Id = s.Id,
                Descripcion = s.Descripcion,
                UnidadMedida = s.UnidadMedida
            };
        }

        public async Task<Economato?> Crear(EconomatoReq request)
        {
            var economato = new Economato
            {
                Descripcion = request.Descripcion,
                UnidadMedida = request.UnidadMedida,
                IdFamilia = await FamiliaEconomato()
            };

            await _context.Economatos.AddAsync(economato);
            await _context.SaveChangesAsync();

            return economato;
        }

        /// <summary>
        /// Familia de los economatos (id_familia es obligatorio y el formulario no la pide):
        /// la familia ECO / "Economato"; si no está con ese nombre, la que ya usan los demás economatos.
        /// </summary>
        private async Task<int> FamiliaEconomato()
        {
            var id = await _context.Familias
                .Where(f => f.Abreviatura.ToUpper().StartsWith("ECO") || f.Nombre.ToUpper().StartsWith("ECONOMATO"))
                .OrderBy(f => f.Id)
                .Select(f => (int?)f.Id)
                .FirstOrDefaultAsync()
                ?? await _context.Economatos
                    .Where(e => e.IdFamilia > 0)
                    .OrderByDescending(e => e.Id)
                    .Select(e => (int?)e.IdFamilia)
                    .FirstOrDefaultAsync();
            return id ?? throw new BadRequestException("No existe la familia Economato (ECO). Créala en Familias y vuelve a intentar.");
        }

        public async Task<Economato?> Actualizar(int id, EconomatoReq request)
        {
            var economato = await _context.Economatos.FindAsync(id);
            if (economato == null)
            {
                return null;
            }

            economato.Descripcion = request.Descripcion;
            economato.UnidadMedida = request.UnidadMedida;

            await _context.SaveChangesAsync();

            return economato;
        }

        public async Task<bool> Eliminar(int id)
        {
            var economato = await _context.Economatos.FindAsync(id);
            if (economato == null)
            {
                return false;
            }

            _context.Economatos.Remove(economato);
            await _context.SaveChangesAsync();

            return true;
        }
    }
}
