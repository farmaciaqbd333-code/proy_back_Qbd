using Microsoft.EntityFrameworkCore;
using proy_back_Qbd.Exceptions;
using Proy_back_QBD.Data;
using Proy_back_QBD.Dto.ListaPrecios;
using Proy_back_QBD.Models.AppMedico;
using Proy_back_QBD.Services.AppMedico;
using proy_back_Qbd.Services;

namespace Proy_back_QBD.Services
{
    /// <summary>
    /// Asignación de productos de la Lista de Precios a médicos (tabla medico_producto_asignado).
    /// El mismo producto puede tener varios médicos y el mismo médico varios productos.
    ///
    /// POR SEDE: la asignación es a una fila del directorio de médicos, y cada fila es de una sede. Con una sede
    /// que no es CENTRAL solo se ven y se asignan los médicos de esa sede; CENTRAL ve las de todas las sedes.
    /// La app del médico solo le muestra lo asignado en la sede donde pide.
    /// </summary>
    public interface IProductoMedicoService
    {
        /// <summary>Directorio de médicos para el selector: los de la sede (o todos desde CENTRAL / sin sede).</summary>
        Task<List<MedicoAsignableRes>> MedicosAsignables(int? sedeId = null);
        /// <summary>Asignaciones para la tabla de la Lista de Precios: las de la sede (o todas desde CENTRAL / sin sede).</summary>
        Task<List<ProductoMedicoRes>> Asignaciones(int? sedeId = null);
        Task<List<ProductoMedicoRes>> DelProducto(int productoId, int? sedeId = null);
        Task<List<ProductoMedicoRes>> Asignar(int productoId, IEnumerable<int> medicoIds, int usuarioId, int? sedeId = null);
        Task<List<ProductoMedicoRes>> Quitar(int productoId, int medicoId, int? sedeId = null);
    }

    public class ProductoMedicoService : IProductoMedicoService
    {
        private readonly ApiContext _context;

        public ProductoMedicoService(ApiContext context)
        {
            _context = context;
        }

        /// <summary>Sede por la que se filtra: null si no hay sede o es CENTRAL (ve todas).</summary>
        private async Task<int?> SedeFiltro(int? sedeId) =>
            await PreciosPorSede.SoloProductosEnviados(_context, sedeId) ? sedeId : null;

        public async Task<List<MedicoAsignableRes>> MedicosAsignables(int? sedeId = null)
        {
            var sede = await SedeFiltro(sedeId);
            var filas = await (
                from m in _context.Medicos.AsNoTracking()
                where sede == null || m.SedeId == sede
                join s in _context.Sedes.AsNoTracking() on m.SedeId equals s.Id into sedes
                from s in sedes.DefaultIfEmpty()
                select new MedicoAsignableRes
                {
                    Id = m.Id ?? 0,
                    Nombre = m.Persona != null ? (m.Persona.NombreCompleto ?? "") : "",
                    Cmp = m.Cmp,
                    SedeId = m.SedeId ?? 0, // 0 = médico sin sede
                    Sede = s != null ? s.Nombre : null,
                    Especialidad = m.Especialidad != null ? m.Especialidad.Nombre : null,
                }).ToListAsync();

            foreach (var f in filas) f.Nombre = f.Nombre.Trim();
            return filas.Where(f => f.Id > 0).OrderBy(f => f.Nombre).ThenBy(f => f.Id).ToList();
        }

        public async Task<List<ProductoMedicoRes>> Asignaciones(int? sedeId = null) => await Consultar(null, await SedeFiltro(sedeId));

        public async Task<List<ProductoMedicoRes>> DelProducto(int productoId, int? sedeId = null)
        {
            await ProductoActivo(productoId);
            return await Consultar(productoId, await SedeFiltro(sedeId));
        }

        public async Task<List<ProductoMedicoRes>> Asignar(int productoId, IEnumerable<int> medicoIds, int usuarioId, int? sedeId = null)
        {
            await ProductoActivo(productoId);
            var sede = await SedeFiltro(sedeId);
            var ids = (medicoIds ?? Enumerable.Empty<int>()).Where(i => i > 0).Distinct().ToList();
            if (ids.Count == 0) throw new BadRequestException("Elige al menos un médico.");

            var medicos = await _context.Medicos.AsNoTracking()
                .Where(m => m.Id != null && ids.Contains(m.Id.Value))
                .Select(m => new { Id = m.Id!.Value, m.Cmp, SedeId = m.SedeId ?? 0 })
                .ToListAsync();
            var faltan = ids.Except(medicos.Select(m => m.Id)).ToList();
            if (faltan.Count > 0)
                throw new NotFoundException($"No existe el médico #{string.Join(", #", faltan)}.");
            // Desde una sede solo se asignan médicos de esa sede
            var deOtraSede = medicos.Where(m => sede != null && m.SedeId != sede).Select(m => m.Id).ToList();
            if (deOtraSede.Count > 0)
                throw new BadRequestException($"El médico #{string.Join(", #", deOtraSede)} no es de esta sede.");

            var set = _context.Set<MedicoProductoAsignado>();
            var actuales = await set.Where(a => a.ListaPrecioId == productoId).ToListAsync();
            // Sede de cada asignación actual (la de la fila del médico): el mismo CMP se puede asignar en otra sede
            var idsActuales = actuales.Select(a => (int?)a.MedicoId).ToList();
            var sedeDeFila = await _context.Medicos.AsNoTracking()
                .Where(m => idsActuales.Contains(m.Id))
                .Select(m => new { Id = m.Id!.Value, SedeId = m.SedeId ?? 0 })
                .ToDictionaryAsync(m => m.Id, m => m.SedeId);
            var cmpsActuales = actuales.Where(a => !string.IsNullOrEmpty(a.Cmp))
                .Select(a => (a.Cmp!, sedeDeFila.TryGetValue(a.MedicoId, out var s) ? s : 0)).ToHashSet();
            var ahora = EstadoTurno.AhoraLima();

            foreach (var m in medicos)
            {
                var cmp = AppMedicoReglas.NormalizarCmp(m.Cmp);
                // Ya asignado: la misma fila, o el mismo médico (mismo CMP) con otra fila en la MISMA sede.
                if (actuales.Any(a => a.MedicoId == m.Id)) continue;
                if (cmp.Length > 0 && cmpsActuales.Contains((cmp, m.SedeId))) continue;

                var nueva = new MedicoProductoAsignado
                {
                    ListaPrecioId = productoId,
                    MedicoId = m.Id,
                    Cmp = cmp.Length > 0 ? cmp : null,
                    FechaCreacion = ahora,
                    CreadorId = usuarioId > 0 ? usuarioId : null,
                };
                set.Add(nueva);
                actuales.Add(nueva);
                if (cmp.Length > 0) cmpsActuales.Add((cmp, m.SedeId));
            }

            // Si la sede del médico no tiene el producto en su lista, se le agrega: si no, el médico no lo vería
            // en la app (en una sede que no es CENTRAL solo cuenta lo que la sede tiene en su lista).
            foreach (var sedeMedico in medicos.Select(m => m.SedeId).Where(id => id > 0).Distinct())
            {
                if (!await PreciosPorSede.SoloProductosEnviados(_context, sedeMedico)) continue;
                bool yaEsta = await _context.ListaPreciosDisponible.AnyAsync(d => d.ListaPrecioId == productoId && d.SedeId == sedeMedico)
                    || _context.ListaPreciosDisponible.Local.Any(d => d.ListaPrecioId == productoId && d.SedeId == sedeMedico);
                if (!yaEsta)
                    _context.ListaPreciosDisponible.Add(new Proy_back_QBD.Models.ListaPrecioDisponible { ListaPrecioId = productoId, SedeId = sedeMedico, FechaCreacion = ahora });
            }

            await _context.SaveChangesAsync();
            return await Consultar(productoId, sede);
        }

        public async Task<List<ProductoMedicoRes>> Quitar(int productoId, int medicoId, int? sedeId = null)
        {
            var sede = await SedeFiltro(sedeId);
            if (sede != null && !await _context.Medicos.AnyAsync(m => m.Id == medicoId && m.SedeId == sede))
                throw new BadRequestException("Ese médico no es de esta sede.");
            var set = _context.Set<MedicoProductoAsignado>();
            var fila = await set.FirstOrDefaultAsync(a => a.ListaPrecioId == productoId && a.MedicoId == medicoId)
                ?? throw new NotFoundException("Ese médico no está asignado a este producto.");
            set.Remove(fila);
            await _context.SaveChangesAsync();
            return await Consultar(productoId, sede);
        }

        private async Task ProductoActivo(int productoId)
        {
            if (!await _context.ListaPrecios.AnyAsync(p => p.Id == productoId && p.Activo))
                throw new NotFoundException("El producto no existe o ya no está en la lista.");
        }

        /// <summary>Asignaciones con el nombre y sede del médico (las de médicos borrados del directorio no salen).</summary>
        private async Task<List<ProductoMedicoRes>> Consultar(int? productoId, int? sede = null)
        {
            var asignaciones = _context.Set<MedicoProductoAsignado>().AsNoTracking();
            if (productoId.HasValue) asignaciones = asignaciones.Where(a => a.ListaPrecioId == productoId.Value);

            var filas = await (
                from a in asignaciones
                join m in _context.Medicos.AsNoTracking() on (int?)a.MedicoId equals m.Id
                where sede == null || m.SedeId == sede
                join s in _context.Sedes.AsNoTracking() on m.SedeId equals s.Id into sedes
                from s in sedes.DefaultIfEmpty()
                select new ProductoMedicoRes
                {
                    ProductoId = a.ListaPrecioId,
                    MedicoId = a.MedicoId,
                    Nombre = m.Persona != null ? (m.Persona.NombreCompleto ?? "") : "",
                    Cmp = m.Cmp,
                    Sede = s != null ? s.Nombre : null,
                    FechaCreacion = a.FechaCreacion,
                }).ToListAsync();

            foreach (var f in filas) f.Nombre = f.Nombre.Trim();
            return filas.OrderBy(f => f.ProductoId).ThenBy(f => f.Nombre).ToList();
        }
    }
}
