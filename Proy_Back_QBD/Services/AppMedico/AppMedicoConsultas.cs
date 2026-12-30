using Microsoft.EntityFrameworkCore;
using Proy_back_QBD.Data;
using Proy_back_QBD.Models;

namespace Proy_back_QBD.Services.AppMedico
{
    /// <summary>Fila del directorio de médicos (una por sede).</summary>
    public sealed record FilaMedicoCmp(int Id, string? Cmp, int SedeId, string? Nombre, string? Especialidad, string Tipo = TiposMedico.Medico);

    /// <summary>Paciente de una sede.</summary>
    public sealed record FilaPaciente(int Id, string Nombre, string? Dni, string? Telefono);

    /// <summary>
    /// Consultas de la app de médicos separadas del servicio para poder revisar en pruebas
    /// que EF las traduce a SQL de PostgreSQL (ToQueryString).
    /// </summary>
    public static class AppMedicoConsultas
    {
        /// <summary>
        /// Candidatos por CMP. Filtra con EndsWith (el CMP puede tener ceros a la izquierda);
        /// la comparación exacta normalizada se hace después en memoria.
        /// </summary>
        public static IQueryable<FilaMedicoCmp> FilasDelCmp(ApiContext ctx, string cmpNormal) =>
            ctx.Medicos.AsNoTracking()
                .Where(m => m.Cmp != null && m.Cmp.EndsWith(cmpNormal))
                .Select(m => new FilaMedicoCmp(m.Id ?? 0, m.Cmp, m.SedeId ?? 0, // 0 = médico sin sede
                    m.Persona != null ? m.Persona.NombreCompleto : null,
                    m.Especialidad != null ? m.Especialidad.Nombre : null, m.Tipo));

        /// <summary>Todo el directorio, o solo esa fila.</summary>
        public static IQueryable<FilaMedicoCmp> Directorio(ApiContext ctx, int? id = null) =>
            ctx.Medicos.AsNoTracking().Where(m => id == null || m.Id == id)
                .Select(m => new FilaMedicoCmp(m.Id ?? 0, m.Cmp, m.SedeId ?? 0,
                    m.Persona != null ? m.Persona.NombreCompleto : null,
                    m.Especialidad != null ? m.Especialidad.Nombre : null, m.Tipo));

        /// <summary>Personas del directorio (con seguimiento, para leer o cambiar el teléfono) de esas filas de médicos.</summary>
        public static IQueryable<Persona> PersonasDeMedicos(ApiContext ctx, IReadOnlyCollection<int> medicoIds)
        {
            var ids = medicoIds.ToList();
            return ctx.Personas
                .Where(p => ctx.Medicos.Any(m => m.PersonaId == p.Id && ids.Contains(m.Id ?? 0)))
                .OrderBy(p => p.Id);
        }

        /// <summary>
        /// Pacientes de la sede por documento exacto o por partes del nombre (todas deben estar, en cualquier orden).
        /// <paramref name="empieza"/>: el documento puede estar incompleto. <paramref name="palabras"/> va en mayúsculas y sin tildes (<see cref="AppMedicoReglas.SinTildes"/>).
        /// </summary>
        public static IQueryable<FilaPaciente> Pacientes(ApiContext ctx, int sedeId, string? documento, IEnumerable<string> palabras, int? id = null, bool empieza = false)
        {
            var query = ctx.Pacientes.AsNoTracking()
                .Where(p => p.SedeId == sedeId && p.Persona != null && p.Persona.NombreCompleto != null && p.Persona.NombreCompleto != "");
            if (id != null) query = query.Where(p => p.Id == id);
            if (documento != null)
                query = empieza ? query.Where(p => p.Persona!.Dni != null && p.Persona.Dni.StartsWith(documento)) : query.Where(p => p.Persona!.Dni == documento);
            foreach (var palabra in palabras)
                query = query.Where(p => p.Persona!.NombreCompleto!.ToUpper()
                    .Replace("Á", "A").Replace("É", "E").Replace("Í", "I").Replace("Ó", "O").Replace("Ú", "U").Replace("Ü", "U").Replace("Ñ", "N")
                    .Contains(palabra));
            return query.OrderBy(p => p.Persona!.NombreCompleto).ThenBy(p => p.Id)
                .Select(p => new FilaPaciente(p.Id ?? 0, p.Persona!.NombreCompleto!, p.Persona.Dni, p.Persona.Telefono));
        }

        /// <summary>Catálogo activo con los filtros de la app. <paramref name="soloIds"/> limita a esos productos (favoritos).</summary>
        public static IQueryable<ListaPrecio> Catalogo(ApiContext ctx, string? search, string? especialidad, string? categoria,
            IReadOnlyCollection<int>? soloIds)
        {
            var query = ctx.ListaPrecios.AsNoTracking().Where(p => p.Activo);

            if (!string.IsNullOrWhiteSpace(categoria))
            {
                var cat = categoria.Trim().ToUpper();
                query = query.Where(p => p.Categoria == cat);
            }
            if (!string.IsNullOrWhiteSpace(especialidad))
            {
                var esp = especialidad.Trim().ToUpper();
                query = query.Where(p => p.Especialidad1 == esp || p.Especialidad2 == esp || p.Especialidad3 == esp);
            }
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToUpper();
                query = query.Where(p =>
                    p.Producto.ToUpper().Contains(term) ||
                    (p.Ifas != null && p.Ifas.ToUpper().Contains(term)) ||
                    (p.Indicaciones != null && p.Indicaciones.ToUpper().Contains(term)) ||
                    (p.FormaFarmaceutica != null && p.FormaFarmaceutica.ToUpper().Contains(term)) ||
                    (p.Enfermedades != null && p.Enfermedades.ToUpper().Contains(term)) ||
                    (p.CodigoA != null && p.CodigoA.ToUpper().Contains(term)));
            }
            if (soloIds != null)
            {
                var ids = soloIds.ToList();
                query = query.Where(p => ids.Contains(p.Id));
            }
            return query;
        }
    }
}
